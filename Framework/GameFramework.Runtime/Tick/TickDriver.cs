using System;
using GameFramework.Logging;
using GameFramework.Runtime.Time;
using GameFramework.Time;

namespace GameFramework.Runtime.Tick
{
    /// <summary>
    /// 上层 tick 工具，位于 Runtime。给宿主和业务一个统一入口：注册 <see cref="ITickable"/>，
    /// 每拍调用一次 <see cref="Tick()"/> 或 <see cref="Tick(double)"/>，驱动器先推进时间模块
    /// （整分、整点、整天事件与计时器），再按注册顺序驱动所有接收者。
    /// <para>
    /// 层：Runtime 只做分发，不读取引擎时钟、不实现计时算法。帧时间来自 <see cref="ITimeSource"/>，
    /// 或由调用方通过 <see cref="Tick(double)"/> 显式给出（Unity 层传 <c>Time.deltaTime</c>）。
    /// </para>
    /// <para>
    /// 寿命：由 Runtime 组合根或入口在启动期创建并持有。接收者表和内部数组一次分配，之后不扩容；
    /// 注册、取消属于冷路径，不分配。<see cref="Tick()"/> 的热路径只有数组顺序遍历和接口调用，零分配。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。IO 线程要驱动 tick 时先切回主拍。
    /// 回调里可以注册、取消任意接收者：新注册的从下一拍开始，取消立即生效，顺序保持不变。
    /// </para>
    /// </summary>
    public sealed class TickDriver
    {
        /// <summary>时间模块，负责时钟、整分/整点/整天事件和计时器。所有权见构造重载说明。</summary>
        private readonly TimeModule _time;

        /// <summary>接收者表，按注册顺序保存。取消时置 null 留空洞，下一次整理时压缩。</summary>
        private readonly ITickable?[] _tickables;

        /// <summary><see cref="_tickables"/> 的有效长度，包含取消后留下的空洞。</summary>
        private int _count;

        /// <summary>真实接收者数量，不含空洞。对应公开属性 <see cref="TickableCount"/>。</summary>
        private int _aliveCount;

        /// <summary>是否正在 <see cref="Tick()"/> 中。嵌套调用直接返回，避免同一拍重复驱动。</summary>
        private bool _isTicking;

        /// <summary>
        /// 创建 tick 驱动器，同时创建内部时间模块。构造属于启动期分配。
        /// 组合根已经有时间模块时改用 <see cref="TickDriver(TimeModule, int)"/>，避免出现两份时钟。
        /// </summary>
        /// <param name="source">宿主时钟，不得为 null。由宿主创建并持有，本驱动器不释放。</param>
        /// <param name="tickableCapacity">每拍接收者上限，必须大于 0。创建后不扩容。</param>
        /// <param name="boundaryListenerCapacity">整分、整点、整天监听器上限，必须大于 0。</param>
        /// <param name="timerCapacity">同时存在的计时器上限，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0。</exception>
        public TickDriver(
            ITimeSource source,
            int tickableCapacity = 32,
            int boundaryListenerCapacity = 8,
            int timerCapacity = 16)
            : this(new TimeModule(source, boundaryListenerCapacity, timerCapacity), tickableCapacity)
        {
        }

        /// <summary>
        /// 用组合根已经创建的时间模块驱动 tick，构造属于启动期分配。
        /// 由 Runtime 组合根使用：时间模块归组合根所有，本驱动器只引用、不释放；
        /// 时间模块被外部释放后再驱动会有未定义结果。
        /// </summary>
        /// <param name="time">时间模块，不得为 null。调用方保留所有权，本驱动器不释放。</param>
        /// <param name="tickableCapacity">每拍接收者上限，必须大于 0。创建后不扩容。</param>
        /// <exception cref="ArgumentNullException"><paramref name="time"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="tickableCapacity"/> 小于等于 0。</exception>
        public TickDriver(TimeModule time, int tickableCapacity = 32)
        {
            if (time == null)
            {
                throw new ArgumentNullException(nameof(time));
            }

            if (tickableCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tickableCapacity), "接收者容量必须大于 0。");
            }

            _time = time;
            _tickables = new ITickable[tickableCapacity];
        }

        /// <summary>时间服务：整分、整点、整天订阅与计时器都从这里取，不要另外创建第二份时钟。</summary>
        public ITimeService Time
        {
            get { return _time; }
        }

        /// <summary>当前已注册的接收者数量，不含已取消的。</summary>
        public int TickableCount
        {
            get { return _aliveCount; }
        }

        /// <summary>每拍接收者上限，构造时确定。</summary>
        public int TickableCapacity
        {
            get { return _tickables.Length; }
        }

        /// <summary>
        /// 注册一个每拍接收者，追加到注册顺序末尾。属于冷路径，不分配。
        /// </summary>
        /// <param name="tickable">接收者，不得为 null。驱动器不持有它的所有权，取消注册后可由调用方释放。</param>
        /// <returns>注册成功返回 true；重复注册同一个实例或容量已满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="tickable"/> 为 null。</exception>
        public bool Register(ITickable tickable)
        {
            if (tickable == null)
            {
                throw new ArgumentNullException(nameof(tickable));
            }

            for (int i = 0; i < _count; i++)
            {
                if (ReferenceEquals(_tickables[i], tickable))
                {
                    return false;
                }
            }

            if (_count == _tickables.Length)
            {
                // 回调里注册时不能整理，否则会打乱当前这一拍的遍历位置。
                if (_isTicking)
                {
                    this.Warning("tick 接收者容量已满，Tick 回调里新增的注册被忽略。");
                    return false;
                }

                Compact();
                if (_count == _tickables.Length)
                {
                    this.Warning("tick 接收者容量已满，新的注册被忽略。");
                    return false;
                }
            }

            _tickables[_count++] = tickable;
            _aliveCount++;
            return true;
        }

        /// <summary>
        /// 取消注册。属于冷路径，按引用线性查找；取消后当前拍不再回调它。
        /// </summary>
        /// <param name="tickable">要取消的接收者，不得为 null。</param>
        /// <returns>找到并取消时返回 true；未注册或已取消返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="tickable"/> 为 null。</exception>
        public bool Unregister(ITickable tickable)
        {
            if (tickable == null)
            {
                throw new ArgumentNullException(nameof(tickable));
            }

            for (int i = 0; i < _count; i++)
            {
                if (!ReferenceEquals(_tickables[i], tickable))
                {
                    continue;
                }

                _tickables[i] = null;
                _aliveCount--;

                // 回调里取消时不整理，避免改变当前这一拍的遍历位置；整理留到本拍结束。
                if (!_isTicking)
                {
                    Compact();
                }

                return true;
            }

            return false;
        }

        /// <summary>查询接收者是否已注册。</summary>
        /// <param name="tickable">要查询的接收者，不得为 null。</param>
        /// <returns>已注册且未取消时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="tickable"/> 为 null。</exception>
        public bool IsRegistered(ITickable tickable)
        {
            if (tickable == null)
            {
                throw new ArgumentNullException(nameof(tickable));
            }

            for (int i = 0; i < _count; i++)
            {
                if (ReferenceEquals(_tickables[i], tickable))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 推进一拍：先用宿主时钟的增量推进时间模块，再按注册顺序驱动所有接收者。
        /// 热路径，零分配；嵌套调用直接返回。
        /// </summary>
        public void Tick()
        {
            Advance(0d, false);
        }

        /// <summary>
        /// 用调用方给出的增量推进一拍，UTC 仍读自宿主时钟。Unity 层每帧传 <c>Time.deltaTime</c>，
        /// 暂停时传 0。
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数。负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            Advance(deltaSeconds, true);
        }

        /// <summary>
        /// 两个 Tick 重载共用的推进逻辑。先推进时间模块，再遍历接收者；遍历长度在本拍开始时固定，
        /// 回调里新增的接收者从下一拍开始，取消的接收者立即跳过。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量；<paramref name="useExplicitDelta"/> 为 false 时忽略。</param>
        /// <param name="useExplicitDelta">true 表示用调用方给的增量，false 表示用宿主时钟的增量。</param>
        private void Advance(double deltaSeconds, bool useExplicitDelta)
        {
            if (_isTicking)
            {
                return;
            }

            _isTicking = true;
            try
            {
                if (useExplicitDelta)
                {
                    _time.Tick(deltaSeconds);
                }
                else
                {
                    _time.Tick();
                }

                double frameDelta = _time.DeltaSeconds;
                int count = _count;
                for (int i = 0; i < count; i++)
                {
                    ITickable? tickable = _tickables[i];
                    if (tickable == null)
                    {
                        continue;
                    }

                    try
                    {
                        tickable.OnTick(frameDelta);
                    }
                    catch (Exception exception)
                    {
                        this.Error(exception);
                    }
                }
            }
            finally
            {
                _isTicking = false;
                if (_count != _aliveCount)
                {
                    Compact();
                }
            }
        }

        /// <summary>
        /// 去掉取消留下的空洞，保持剩余接收者的注册顺序。只在没有遍历接收者表时调用。
        /// 属于冷路径，不分配。
        /// </summary>
        private void Compact()
        {
            int write = 0;
            for (int read = 0; read < _count; read++)
            {
                ITickable? tickable = _tickables[read];
                if (tickable == null)
                {
                    continue;
                }

                if (write != read)
                {
                    _tickables[write] = tickable;
                }

                write++;
            }

            for (int i = write; i < _count; i++)
            {
                _tickables[i] = null;
            }

            _count = write;
            _aliveCount = write;
        }
    }
}
