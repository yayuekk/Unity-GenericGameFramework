using System;
using GameFramework.Time;
using GameFramework.Timer;

namespace GameFramework.Runtime.Time
{
    /// <summary>
    /// 时间模块门面，位于 Runtime。把 Core 的 <see cref="TimeSystem"/> 与
    /// <see cref="TimerSystem"/> 组合成一个入口：整分、整点、整天监听由前者负责，按秒、分、小时的
    /// 循环计时器由后者负责，宿主每个主拍只调用一次 <see cref="Tick()"/>。
    /// <para>
    /// 层：Runtime 只做组装，不复制 Core 的边界判断或计时算法；两个原语仍然可以单独使用。
    /// 所有成员只在主拍调用，没有锁。
    /// </para>
    /// <para>
    /// 寿命：由 Runtime 组合根 <see cref="GameRuntime"/> 在启动期创建并持有，对上层只暴露
    /// <see cref="ITimeService"/>。内部的时间系统、计时器系统和固定容量槽位都是一次性启动期分配，
    /// 之后 Tick 的热路径不分配；只有订阅、创建计时器和回调抛异常才走冷路径。
    /// </para>
    /// </summary>
    public sealed class TimeModule : ITimeService
    {
        /// <summary>时间与边界原语。由本模块创建并持有，不对外暴露。</summary>
        private readonly TimeSystem _time;

        /// <summary>计时器原语。由本模块创建并持有，不对外暴露。</summary>
        private readonly TimerSystem _timers;

        /// <summary>是否正在 <see cref="Tick()"/> 中。嵌套调用直接返回，避免同一拍重复推进计时器。</summary>
        private bool _isTicking;

        /// <summary>
        /// 创建时间模块并按容量预分配边界监听器和计时器槽位。属于启动期分配。
        /// </summary>
        /// <param name="source">宿主时钟，不得为 null。由宿主创建并持有，本模块不释放。</param>
        /// <param name="boundaryListenerCapacity">整分、整点、整天监听器上限，必须大于 0。</param>
        /// <param name="timerCapacity">同时存在的计时器上限，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0。</exception>
        public TimeModule(ITimeSource source, int boundaryListenerCapacity = 8, int timerCapacity = 16)
        {
            _time = new TimeSystem(source, boundaryListenerCapacity);
            _timers = new TimerSystem(timerCapacity);
        }

        /// <summary>最近一次 Tick 读取到的 UTC 时间，用于整分、整点、整天和业务展示。</summary>
        public DateTime UtcNow
        {
            get { return _time.UtcNow; }
        }

        /// <summary>最近一次 Tick 读取到的时间增量，单位为秒；非法值已经夹成 0。</summary>
        public double DeltaSeconds
        {
            get { return _time.DeltaSeconds; }
        }

        /// <summary>从创建开始累计的有效增量秒数。</summary>
        public double TotalSeconds
        {
            get { return _time.TotalSeconds; }
        }

        /// <summary>已经完成的 Tick 次数，从 0 开始。</summary>
        public long FrameCount
        {
            get { return _time.FrameCount; }
        }

        /// <summary>尚未取消的计时器数量，包含暂停中的计时器。</summary>
        public int ActiveTimerCount
        {
            get { return _timers.ActiveCount; }
        }

        /// <summary>可同时存在的计时器上限。</summary>
        public int TimerCapacity
        {
            get { return _timers.Capacity; }
        }

        /// <summary>
        /// 推进一拍。先更新时钟并派发整分、整点、整天边界，再按本拍增量推进计时器。
        /// 边界回调里创建的计时器会从本拍的计时器阶段开始累计；计时器回调里创建的计时器从下一拍开始累计。
        /// 回调异常由两个原语分别隔离，本方法继续执行。热路径，正常路径零分配。
        /// 嵌套调用直接返回，避免同一拍重复推进计时器。
        /// </summary>
        public void Tick()
        {
            Advance(0d, false);
        }

        /// <summary>
        /// 用调用方给出的增量推进一拍，UTC 仍读自宿主时钟。给帧时间不由 <see cref="ITimeSource"/>
        /// 暴露的宿主使用，例如 Unity 层把 <c>Time.deltaTime</c> 直接传进来，暂停时传 0。
        /// <para>
        /// 热路径。非法增量按 0 处理；嵌套调用直接返回。
        /// </para>
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数。负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            Advance(deltaSeconds, true);
        }

        /// <summary>
        /// 两个 Tick 重载共用的推进逻辑。重入标记覆盖两个原语，保证边界回调里再次调用 Tick 时整拍只走一次，
        /// 计时器不会在同一拍被推进两遍。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量；<paramref name="useSourceDelta"/> 为 false 时忽略。</param>
        /// <param name="useSourceDelta">true 表示用调用方给的增量，false 表示用宿主时钟的增量。</param>
        private void Advance(double deltaSeconds, bool useSourceDelta)
        {
            if (_isTicking)
            {
                return;
            }

            _isTicking = true;
            try
            {
                if (useSourceDelta)
                {
                    _time.Tick(deltaSeconds);
                }
                else
                {
                    _time.Tick();
                }

                _timers.Tick(_time.DeltaSeconds);
            }
            finally
            {
                _isTicking = false;
            }
        }

        /// <summary>
        /// 订阅整分、整点或整天边界。冷路径，不分配；容量满时返回
        /// <see cref="TimeSubscription.Invalid"/> 并写 Warning 日志。
        /// </summary>
        /// <param name="kinds">要订阅的边界组合，不得为空。</param>
        /// <param name="listener">监听器，不得为 null。取消订阅后可由调用方释放。</param>
        /// <returns>取消凭证。</returns>
        public TimeSubscription Subscribe(TimeBoundaryKind kinds, ITimeBoundaryListener listener)
        {
            return _time.Subscribe(kinds, listener);
        }

        /// <summary>
        /// 创建按秒、分或小时循环的计时器。冷路径，不分配；容量满时返回
        /// <see cref="TimerId.Invalid"/> 并写 Warning 日志。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，-1 表示无限循环，其他值必须大于 0。</param>
        /// <param name="listener">到期回调，不得为 null。取消后可由调用方释放。</param>
        /// <returns>计时器句柄，可用于暂停、恢复或取消。</returns>
        public TimerId Schedule(TimerType type, int repeatCount, ITimerListener listener)
        {
            return _timers.Schedule(type, repeatCount, listener);
        }

        /// <summary>
        /// 创建按秒、分或小时循环的计时器，用带句柄和类型的委托接收到期回调。冷路径；
        /// 委托本身由调用方创建，反复注册请把委托缓存到字段。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，-1 表示无限循环，其他值必须大于 0。</param>
        /// <param name="handler">到期回调，不得为 null。取消后可由调用方释放。</param>
        /// <returns>计时器句柄，可用于暂停、恢复或取消。</returns>
        public TimerId Schedule(TimerType type, int repeatCount, Action<TimerId, TimerType> handler)
        {
            return _timers.Schedule(type, repeatCount, handler);
        }

        /// <summary>
        /// 创建按秒、分或小时循环的计时器，用无参委托接收到期回调。冷路径；
        /// 委托本身由调用方创建，反复注册请把委托缓存到字段。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，-1 表示无限循环，其他值必须大于 0。</param>
        /// <param name="action">到期回调，不得为 null。取消后可由调用方释放。</param>
        /// <returns>计时器句柄，可用于暂停、恢复或取消。</returns>
        public TimerId Schedule(TimerType type, int repeatCount, Action action)
        {
            return _timers.Schedule(type, repeatCount, action);
        }

        /// <summary>暂停计时器，已累计的时间保留。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        public bool Pause(TimerId id)
        {
            return _timers.Pause(id);
        }

        /// <summary>恢复暂停中的计时器，从下一拍继续累计。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        public bool Resume(TimerId id)
        {
            return _timers.Resume(id);
        }

        /// <summary>取消计时器并释放槽位，旧句柄随后失效。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>真正取消了一个计时器时返回 true；过期或已取消的句柄返回 false。</returns>
        public bool Cancel(TimerId id)
        {
            return _timers.Cancel(id);
        }

        /// <summary>查询计时器是否正在运行，暂停中的计时器返回 false。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器未暂停时返回 true。</returns>
        public bool IsTimerActive(TimerId id)
        {
            return _timers.IsActive(id);
        }

        /// <summary>查询计时器是否处于暂停状态。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器已暂停时返回 true。</returns>
        public bool IsTimerPaused(TimerId id)
        {
            return _timers.IsPaused(id);
        }

        /// <summary>查询计时器是否仍然存在，运行或暂停都算存在。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且没有被取消或完成时返回 true。</returns>
        public bool IsTimerAlive(TimerId id)
        {
            return _timers.IsAlive(id);
        }

        /// <summary>
        /// 取消全部计时器。用于场景切换或模块关闭；在 Tick 或计时器回调里调用返回 false，不改变状态。
        /// </summary>
        /// <returns>清空成功时返回 true；正在 Tick 中时返回 false。</returns>
        public bool ClearTimers()
        {
            return _timers.Clear();
        }
    }
}
