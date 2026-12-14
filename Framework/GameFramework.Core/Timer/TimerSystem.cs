using System;
using GameFramework.Logging;

namespace GameFramework.Timer
{
    /// <summary>
    /// 固定容量计时器系统，位于 Core。每个主拍由 Runtime 或宿主调用一次 <see cref="Tick(double)"/>，推进所有未暂停的
    /// 计时器；到期时在主拍调用登记的回调。回调有三种注册方式，签名完全相同、暂停恢复取消行为一致：
    /// <see cref="ITimerListener"/> 接口、带句柄和类型的委托、无参委托。返回的 <see cref="TimerId"/>
    /// 可以暂停、恢复或取消计时器。
    /// <para>
    /// 计时器槽位、扫描索引表和到期缓冲都在构造时一次分配，取消后槽位进入空闲栈复用，单个计时器不产生堆对象；
    /// 委托回调直接存在槽位里，不再包一层适配对象。用委托注册时，委托本身由调用方创建，反复注册请缓存到字段。
    /// 每拍只遍历活跃计时器，代价与活跃数量成正比，与容量无关；暂停和已取消的计时器不参与扫描。
    /// </para>
    /// <para>
    /// 一拍分两阶段：先扫描并累计时间，把到期计时器写进到期缓冲；再统一回调。回调阶段允许创建、暂停、恢复、
    /// 取消任意计时器，不会破坏本次扫描，也不会把本次 Tick 新建的计时器算进本次到期。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。IO 线程要操作计时器时先切回主拍。
    /// Tick 的热路径只做字段读写、数值比较和数组顺序遍历，正常路径零分配；只有容量满和回调抛异常才写日志。
    /// </para>
    /// </summary>
    public sealed class TimerSystem
    {
        /// <summary>槽位首次创建时的版本号。0 留给默认句柄，表示无效。</summary>
        private const int InitialVersion = 1;

        /// <summary>计时器槽位。构造时按容量一次分配，之后不扩容。</summary>
        private readonly Slot[] _slots;

        /// <summary>空闲槽位索引栈。构造时一次分配，取消和创建只移动栈顶。</summary>
        private readonly int[] _freeSlots;

        /// <summary>活跃扫描表，只含运行中且未取消的计时器槽位索引。每拍按顺序遍历这张表。</summary>
        private readonly int[] _scanIndices;

        /// <summary>到期缓冲，收集本拍到期的计时器句柄，扫描结束后统一回调。构造时一次分配。</summary>
        private readonly TimerId[] _due;

        /// <summary>空闲槽位数量，即 <see cref="_freeSlots"/> 的有效长度。</summary>
        private int _freeCount;

        /// <summary>尚未取消的计时器数量，包含暂停中的计时器。对应公开属性 <see cref="ActiveCount"/>。</summary>
        private int _aliveCount;

        /// <summary><see cref="_scanIndices"/> 的有效长度，等于运行中的计时器数量，不含暂停中的。</summary>
        private int _scanCount;

        /// <summary><see cref="_due"/> 的有效长度，只在 <see cref="Tick(double)"/> 内部使用。</summary>
        private int _dueCount;

        /// <summary>已经开始的 Tick 次数，从 0 开始递增。用来保证本次 Tick 内新建或恢复的计时器不会在同一次扫描里到期。</summary>
        private long _tickCount;

        /// <summary>是否正在 <see cref="Tick(double)"/> 中。嵌套调用直接返回，避免回调再次推进计时器。</summary>
        private bool _isTicking;

        /// <summary>
        /// 创建计时器系统并按容量预分配槽位、扫描表和到期缓冲。构造属于启动期分配，之后 Tick 不再分配。
        /// </summary>
        /// <param name="timerCapacity">同时存在的计时器上限，必须大于 0。创建后不再扩容。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timerCapacity"/> 小于等于 0。</exception>
        public TimerSystem(int timerCapacity = 16)
        {
            if (timerCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timerCapacity), "计时器容量必须大于 0。");
            }

            _slots = new Slot[timerCapacity];
            _freeSlots = new int[timerCapacity];
            _scanIndices = new int[timerCapacity];
            _due = new TimerId[timerCapacity];
            for (int i = 0; i < timerCapacity; i++)
            {
                _slots[i].Version = InitialVersion;
                _slots[i].State = SlotState.Free;
                _slots[i].ScanIndex = -1;
                _freeSlots[i] = timerCapacity - 1 - i;
            }

            _freeCount = timerCapacity;
        }

        /// <summary>可同时存在的计时器上限，构造时确定。</summary>
        public int Capacity
        {
            get { return _slots.Length; }
        }

        /// <summary>尚未取消的计时器数量，包含暂停中的计时器。取消或完成后减少。</summary>
        public int ActiveCount
        {
            get { return _aliveCount; }
        }

        /// <summary>
        /// 创建计时器，用接口接收到期回调。属于冷路径，写入一个空闲槽位并挂到扫描表末尾，不分配。
        /// 第一次回调发生在创建之后累计够一个完整间隔；在 <see cref="Tick(double)"/> 的回调里创建的计时器
        /// 最早下一拍才参与扫描。
        /// </summary>
        /// <param name="type">固定间隔类型，必须是已定义的 <see cref="TimerType"/>。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="listener">到期回调，不得为 null。计时器系统不持有它的所有权，取消后可由调用方释放。</param>
        /// <returns>计时器句柄；槽位已满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        public TimerId Schedule(TimerType type, int repeatCount, ITimerListener listener)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            int index = AllocateSlot(type, repeatCount);
            if (index < 0)
            {
                return TimerId.Invalid;
            }

            _slots[index].Listener = listener;
            return new TimerId(index, _slots[index].Version);
        }

        /// <summary>
        /// 创建计时器，用带句柄和类型的委托接收到期回调。属于冷路径：槽位复用，本方法不分配，
        /// 但调用方传入的方法组或 lambda 在 C# 9 里会各自分配一个委托对象，反复注册时请把委托缓存到字段。
        /// <para>
        /// 委托在创建时按值保存。多播委托（包括把 <c>event</c> 的调用列表整体取出）会按注册顺序依次调用；
        /// 之后再对原委托 <c>+=</c> 不会影响已经创建的计时器。某个目标抛异常时，同一次回调里它后面的目标不再执行，
        /// 异常由计时器系统捕获并写 Error 日志。
        /// </para>
        /// </summary>
        /// <param name="type">固定间隔类型，必须是已定义的 <see cref="TimerType"/>。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="handler">到期回调，不得为 null。计时器系统只保存引用，取消后可由调用方释放。</param>
        /// <returns>计时器句柄；槽位已满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        public TimerId Schedule(TimerType type, int repeatCount, Action<TimerId, TimerType> handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            int index = AllocateSlot(type, repeatCount);
            if (index < 0)
            {
                return TimerId.Invalid;
            }

            _slots[index].Handler = handler;
            return new TimerId(index, _slots[index].Version);
        }

        /// <summary>
        /// 创建计时器，用无参委托接收到期回调。属于冷路径：槽位复用，本方法不分配，
        /// 但调用方传入的方法组或 lambda 在 C# 9 里会各自分配一个委托对象，反复注册时请把委托缓存到字段。
        /// <para>
        /// 只想写 <c>() =&gt; ...</c> 时用这个重载；需要知道是哪个计时器、哪种间隔时用
        /// <see cref="Schedule(TimerType, int, Action{TimerId, TimerType})"/>。多播和异常的规则与它相同。
        /// </para>
        /// </summary>
        /// <param name="type">固定间隔类型，必须是已定义的 <see cref="TimerType"/>。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="action">到期回调，不得为 null。计时器系统只保存引用，取消后可由调用方释放。</param>
        /// <returns>计时器句柄；槽位已满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        public TimerId Schedule(TimerType type, int repeatCount, Action action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            int index = AllocateSlot(type, repeatCount);
            if (index < 0)
            {
                return TimerId.Invalid;
            }

            _slots[index].SimpleAction = action;
            return new TimerId(index, _slots[index].Version);
        }

        /// <summary>
        /// 暂停计时器，暂停期间不再累计时间，已经累计的部分保留，并立即从扫描表移除。
        /// 句柄有效且计时器已经在暂停时返回 true，重复暂停是空操作。
        /// </summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        public bool Pause(TimerId id)
        {
            if (!TryGetIndex(id, out int index))
            {
                return false;
            }

            ref Slot slot = ref _slots[index];
            if (slot.State == SlotState.Active)
            {
                slot.State = SlotState.Paused;
                RemoveFromScan(index);
            }

            return true;
        }

        /// <summary>
        /// 恢复暂停中的计时器，重新挂到扫描表末尾，从下一拍开始继续累计时间。
        /// 句柄有效且计时器已经在运行时返回 true。
        /// </summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        public bool Resume(TimerId id)
        {
            if (!TryGetIndex(id, out int index))
            {
                return false;
            }

            ref Slot slot = ref _slots[index];
            if (slot.State == SlotState.Paused)
            {
                slot.State = SlotState.Active;
                slot.StartTick = _tickCount;
                AddToScan(index);
            }

            return true;
        }

        /// <summary>
        /// 取消计时器并释放槽位，槽位可以立即被下一次 <see cref="Schedule(TimerType, int, ITimerListener)"/> 复用。
        /// 取消后旧句柄失效，不会误操作复用同一个槽位的新计时器。
        /// </summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>本次调用真正取消了一个未结束的计时器时返回 true；过期或已取消的句柄返回 false。</returns>
        public bool Cancel(TimerId id)
        {
            if (!TryGetIndex(id, out int index))
            {
                return false;
            }

            FreeSlot(index);
            return true;
        }

        /// <summary>查询计时器是否处于运行状态，暂停中的计时器返回 false。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器未暂停时返回 true。</returns>
        public bool IsActive(TimerId id)
        {
            return TryGetIndex(id, out int index) && _slots[index].State == SlotState.Active;
        }

        /// <summary>查询计时器是否处于暂停状态。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器已暂停时返回 true。</returns>
        public bool IsPaused(TimerId id)
        {
            return TryGetIndex(id, out int index) && _slots[index].State == SlotState.Paused;
        }

        /// <summary>查询计时器是否仍然存在，运行或暂停都算存在。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且没有被取消或完成时返回 true。</returns>
        public bool IsAlive(TimerId id)
        {
            return TryGetIndex(id, out _);
        }

        /// <summary>
        /// 推进一拍，只遍历运行中的计时器，代价与活跃数量成正比、与容量无关。
        /// <para>
        /// 第一阶段不执行任何用户代码：给每个运行中的计时器累加增量，把到期的写进到期缓冲，
        /// 同一个计时器在一次 Tick 里最多到期一次，跨过的多余间隔合并并保留相位。
        /// 第二阶段按缓冲顺序回调；回调里取消、暂停、恢复或创建计时器都是安全的，被取消的到期项会被跳过，
        /// 新建或恢复的计时器最早下一拍到期。
        /// </para>
        /// <para>
        /// 热路径。增量不是有限正数时只推进 Tick 计数，不累计时间；嵌套调用直接返回。
        /// 回调抛出的异常被捕获并写 Error 日志，其他到期项继续回调。
        /// </para>
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的游戏时间增量，单位为秒。宿主暂停时传 0。</param>
        public void Tick(double deltaSeconds)
        {
            if (_isTicking)
            {
                return;
            }

            _isTicking = true;
            try
            {
                _tickCount++;

                if (!(deltaSeconds > 0d) || double.IsInfinity(deltaSeconds))
                {
                    return;
                }

                CollectDue(deltaSeconds);
                DispatchDue();
            }
            finally
            {
                _dueCount = 0;
                _isTicking = false;
            }
        }

        /// <summary>
        /// 取消全部计时器并重新初始化空闲栈。用于场景切换或模块关闭，属于冷路径。
        /// 在 <see cref="Tick(double)"/> 或计时器回调里调用会返回 false，不改变任何状态。
        /// </summary>
        /// <returns>清空成功时返回 true；正在 Tick 中时返回 false。</returns>
        public bool Clear()
        {
            if (_isTicking)
            {
                return false;
            }

            for (int i = 0; i < _slots.Length; i++)
            {
                ref Slot slot = ref _slots[i];
                slot.Listener = null;
                slot.Handler = null;
                slot.SimpleAction = null;
                slot.State = SlotState.Free;
                slot.ScanIndex = -1;
                slot.Version++;
                _freeSlots[i] = _slots.Length - 1 - i;
            }

            _freeCount = _slots.Length;
            _scanCount = 0;
            _dueCount = 0;
            _aliveCount = 0;
            return true;
        }

        /// <summary>
        /// 第一阶段的扫描：遍历活跃扫描表，累计增量并收集到期项。此方法内不执行任何用户代码，
        /// 因此扫描期间扫描表不会变化。
        /// </summary>
        /// <param name="deltaSeconds">本拍的有效增量，调用方已经排除非有限值和负数。</param>
        private void CollectDue(double deltaSeconds)
        {
            _dueCount = 0;
            for (int i = 0; i < _scanCount; i++)
            {
                int index = _scanIndices[i];
                ref Slot slot = ref _slots[index];
                if (slot.StartTick >= _tickCount)
                {
                    continue;
                }

                slot.Elapsed += deltaSeconds;
                if (double.IsInfinity(slot.Elapsed))
                {
                    slot.Elapsed = slot.Interval;
                }

                if (slot.Elapsed < slot.Interval)
                {
                    continue;
                }

                slot.Elapsed -= slot.Interval;
                if (slot.Elapsed >= slot.Interval)
                {
                    slot.Elapsed %= slot.Interval;
                }

                if (slot.Remaining > 0)
                {
                    slot.Remaining--;
                }

                _due[_dueCount++] = new TimerId(index, slot.Version);
            }
        }

        /// <summary>
        /// 第二阶段的回调：按到期缓冲顺序调用接口、两参委托或无参委托。回调可能改变槽位状态，
        /// 所以每次调用前都重新校验句柄；次数用尽、回调取消自己、回调里被取消的槽位都在这里统一收尾，不重复归还。
        /// </summary>
        private void DispatchDue()
        {
            for (int i = 0; i < _dueCount; i++)
            {
                TimerId id = _due[i];
                if (!TryGetIndex(id, out int index))
                {
                    // 前一个回调取消了这个计时器。
                    continue;
                }

                ref Slot slot = ref _slots[index];

                // 前一个回调可能暂停、恢复或取消了这个计时器。暂停或刚恢复的计时器本拍不再回调，
                // 但已经用尽次数的仍然要归还槽位，避免留下跑不动又占着槽位的僵尸。
                if (slot.State == SlotState.Active && slot.StartTick < _tickCount)
                {
                    try
                    {
                        InvokeCallback(ref slot, id);
                    }
                    catch (Exception exception)
                    {
                        this.Error(exception);
                    }
                }

                if (TryGetIndex(id, out int after) && _slots[after].Remaining == 0)
                {
                    FreeSlot(after);
                }
            }
        }

        /// <summary>
        /// 调用槽位上登记的回调。一个活跃槽位只会设置其中一种：接口、两参委托或无参委托，
        /// 因此按固定顺序检查即可，热路径没有循环和分配。多播委托的目标顺序由委托自身决定。
        /// </summary>
        /// <param name="slot">计时器槽位，调用方已经确认它仍在运行。</param>
        /// <param name="id">触发本次回调的计时器句柄。</param>
        private void InvokeCallback(ref Slot slot, TimerId id)
        {
            ITimerListener? listener = slot.Listener;
            if (listener != null)
            {
                listener.OnTimerElapsed(id, slot.Type);
                return;
            }

            Action<TimerId, TimerType>? handler = slot.Handler;
            if (handler != null)
            {
                handler(id, slot.Type);
                return;
            }

            Action? action = slot.SimpleAction;
            if (action != null)
            {
                action();
            }
        }

        /// <summary>
        /// 把槽位挂到扫描表末尾。句柄仍然有效时调用；槽位表容量与扫描表容量相同，
        /// 非空闲槽位最多 <see cref="Capacity"/> 个，因此不需要扩容。
        /// </summary>
        /// <param name="index">槽位索引，必须处于空闲或暂停状态。</param>
        private void AddToScan(int index)
        {
            ref Slot slot = ref _slots[index];
            slot.ScanIndex = _scanCount;
            _scanIndices[_scanCount++] = index;
        }

        /// <summary>
        /// 把槽位从扫描表移除，并把表尾元素换到空出的位置，保持 0.._scanCount-1 连续且无空洞。
        /// 只在没有遍历扫描表时调用（暂停、取消、次数用尽都发生在扫描阶段之外）。
        /// </summary>
        /// <param name="index">槽位索引，必须仍在扫描表中。</param>
        private void RemoveFromScan(int index)
        {
            ref Slot slot = ref _slots[index];
            int position = slot.ScanIndex;
            if (position < 0)
            {
                return;
            }

            int last = --_scanCount;
            if (position != last)
            {
                int moved = _scanIndices[last];
                _scanIndices[position] = moved;
                _slots[moved].ScanIndex = position;
            }

            slot.ScanIndex = -1;
        }

        /// <summary>
        /// 校验句柄并把槽位索引带出。版本、状态或索引不匹配时返回 false，不改变任何状态。
        /// </summary>
        /// <param name="id">计时器句柄。</param>
        /// <param name="index">有效时写入槽位索引，否则为 -1。</param>
        /// <returns>句柄指向一个当前存在的计时器时返回 true。</returns>
        private bool TryGetIndex(TimerId id, out int index)
        {
            index = -1;
            if (!id.IsValid)
            {
                return false;
            }

            int candidate = id.Index;
            if ((uint)candidate >= (uint)_slots.Length)
            {
                return false;
            }

            if (_slots[candidate].State == SlotState.Free || _slots[candidate].Version != id.Version)
            {
                return false;
            }

            index = candidate;
            return true;
        }

        /// <summary>
        /// 归还一个槽位。先从扫描表移除，再让版本自增使旧句柄失效，最后把槽位索引入空闲栈等待复用。
        /// 只对非空闲槽位调用；调用方已经确认它存在。
        /// </summary>
        /// <param name="index">要归还的槽位索引。</param>
        private void FreeSlot(int index)
        {
            ref Slot slot = ref _slots[index];
            RemoveFromScan(index);
            slot.Listener = null;
            slot.Handler = null;
            slot.SimpleAction = null;
            slot.State = SlotState.Free;
            slot.ScanIndex = -1;
            slot.Version++;
            _freeSlots[_freeCount++] = index;
            _aliveCount--;
        }

        /// <summary>
        /// 三个 <c>Schedule</c> 重载共用的槽位分配：先校验类型和次数，再从空闲栈取槽位并初始化成运行状态，
        /// 回调字段保持 null 由调用方填入。槽位已满时写 Warning 日志并返回 -1。
        /// </summary>
        /// <param name="type">固定间隔类型，必须是已定义的 <see cref="TimerType"/>。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0。</param>
        /// <returns>已挂到扫描表末尾的槽位索引；容量满时返回 -1。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        private int AllocateSlot(TimerType type, int repeatCount)
        {
            double interval = GetInterval(type);
            if (repeatCount == 0 || repeatCount < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(repeatCount), "计时次数必须是 -1 或大于 0。");
            }

            if (_freeCount == 0)
            {
                this.Warning("计时器容量已满，新的计时器被忽略。");
                return -1;
            }

            int index = _freeSlots[--_freeCount];
            ref Slot slot = ref _slots[index];
            slot.Listener = null;
            slot.Handler = null;
            slot.SimpleAction = null;
            slot.Type = type;
            slot.Interval = interval;
            slot.Elapsed = 0d;
            slot.Remaining = repeatCount;
            slot.StartTick = _tickCount;
            slot.State = SlotState.Active;
            _aliveCount++;
            AddToScan(index);

            return index;
        }

        /// <summary>把计时器类型换算成固定间隔秒数。未知枚举值抛出参数越界异常。</summary>
        /// <param name="type">计时器类型。</param>
        /// <returns>该类型对应的固定间隔秒数。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义。</exception>
        private static double GetInterval(TimerType type)
        {
            switch (type)
            {
                case TimerType.Second:
                    return 1d;
                case TimerType.Minute:
                    return 60d;
                case TimerType.Hour:
                    return 3600d;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, "未知的计时器类型。");
            }
        }

        /// <summary>计时器槽位的运行状态。</summary>
        private enum SlotState
        {
            /// <summary>槽位空闲，可以被下一次 Schedule 取出复用。</summary>
            Free = 0,

            /// <summary>计时器正在累计时间，Tick 会推进它。</summary>
            Active = 1,

            /// <summary>计时器已暂停，保留已经累计的时间，Tick 不推进它。</summary>
            Paused = 2,
        }

        /// <summary>
        /// 一个计时器槽位。整个数组在构造时一次分配，槽位复用时只重置字段，不为单个计时器分配对象。
        /// 三种回调字段互斥：一个活跃槽位只会设置其中一个，由 <see cref="Schedule(TimerType, int, ITimerListener)"/>
        /// 等重载之一写入。
        /// </summary>
        private struct Slot
        {
            /// <summary>接口回调。空闲时为 null；用委托创建计时器时也是 null。</summary>
            public ITimerListener? Listener;

            /// <summary>带句柄和类型的委托回调。空闲、接口回调或无参委托时为 null。</summary>
            public Action<TimerId, TimerType>? Handler;

            /// <summary>无参委托回调。空闲、接口回调或两参委托时为 null。</summary>
            public Action? SimpleAction;

            /// <summary>该计时器的固定间隔类型，回调时原样传回。</summary>
            public TimerType Type;

            /// <summary>固定间隔秒数，由 <see cref="TimerType"/> 换算，创建后不变。</summary>
            public double Interval;

            /// <summary>上一次回调之后累计的秒数，暂停时保留。</summary>
            public double Elapsed;

            /// <summary>剩余回调次数。-1 表示无限循环，0 表示本次 Tick 回调后完成。</summary>
            public int Remaining;

            /// <summary>创建或恢复时的 Tick 序号。当前 Tick 序号不大于它时跳过，避免同一次扫描里到期。</summary>
            public long StartTick;

            /// <summary>槽位版本号。每次释放时自增，用来让旧句柄失效。</summary>
            public int Version;

            /// <summary>槽位在活跃扫描表中的位置；不参与扫描时为 -1。用于 O(1) 移除。</summary>
            public int ScanIndex;

            /// <summary>槽位当前状态。</summary>
            public SlotState State;
        }
    }
}
