using System;
using GameFramework.Logging;

namespace GameFramework.Time
{
    /// <summary>
    /// 主拍时间系统，位于 Core。每个主拍由 Runtime 或宿主调用一次 <see cref="Tick()"/>，读取
    /// <see cref="ITimeSource"/> 提供的增量与 UTC，维护帧数、累计时间，并在跨过整分、整点、整天时
    /// 通知已订阅的 <see cref="ITimeBoundaryListener"/>。
    /// <para>
    /// 寿命：由宿主在启动期创建并持有。定时器不在这里，见 <c>GameFramework.Timer.TimerSystem</c>；
    /// 本类型只负责时钟与墙上时间边界，不负责「过 N 秒回调」。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。IO 线程需要时间边界时先切回主拍。
    /// Tick 的热路径只做数值比较和数组顺序扫描，正常路径零分配；只有订阅、退订和回调抛异常才走冷路径。
    /// </para>
    /// </summary>
    public sealed class TimeSystem
    {
        /// <summary>槽位首次创建时的版本号。0 留给默认凭证，表示无效。</summary>
        private const int InitialVersion = 1;

        /// <summary>宿主时钟。由宿主创建并持有，本类型只读取，不释放。</summary>
        private readonly ITimeSource _source;

        /// <summary>边界监听器槽位。构造时按容量一次分配，之后不扩容。</summary>
        private readonly ListenerSlot[] _listeners;

        /// <summary>空闲槽位索引栈。构造时一次分配，订阅和退订只移动栈顶。</summary>
        private readonly int[] _freeSlots;

        /// <summary>空闲槽位数量，即 <see cref="_freeSlots"/> 的有效长度。</summary>
        private int _freeCount;

        /// <summary>上一次已处理的 UTC 分钟序号，用于判断是否跨过整分。时钟回拨时直接跟随。</summary>
        private long _lastMinuteIndex;

        /// <summary>上一次已处理的 UTC 小时序号，用于判断是否跨过整点。时钟回拨时直接跟随。</summary>
        private long _lastHourIndex;

        /// <summary>上一次已处理的 UTC 天数序号，用于判断是否跨过整天。时钟回拨时直接跟随。</summary>
        private long _lastDayIndex;

        /// <summary>最近一次 Tick 读取到的 UTC 时间。</summary>
        private DateTime _utcNow;

        /// <summary>最近一次 Tick 读取到的时间增量，非法值已经夹成 0。</summary>
        private double _deltaSeconds;

        /// <summary>从构造开始累计的有效增量秒数。</summary>
        private double _totalSeconds;

        /// <summary>已经完成的 Tick 次数，从 0 开始递增。订阅在本次 Tick 内创建时用它跳过本次派发。</summary>
        private long _frameCount;

        /// <summary>是否正在 <see cref="Tick()"/> 中。嵌套调用直接返回，避免回调再次推进时钟。</summary>
        private bool _isTicking;

        /// <summary>
        /// 创建时间系统，读取一次宿主时钟作为边界基线。构造属于启动期分配，之后 Tick 不再分配。
        /// </summary>
        /// <param name="source">宿主时钟，不得为 null。由宿主创建并持有，本类型不释放。</param>
        /// <param name="listenerCapacity">边界监听器最大数量，必须大于 0。创建后不再扩容。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="listenerCapacity"/> 小于等于 0。</exception>
        public TimeSystem(ITimeSource source, int listenerCapacity = 8)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            if (listenerCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(listenerCapacity), "监听器容量必须大于 0。");
            }

            _listeners = new ListenerSlot[listenerCapacity];
            _freeSlots = new int[listenerCapacity];
            for (int i = 0; i < listenerCapacity; i++)
            {
                _listeners[i].Version = InitialVersion;
                _freeSlots[i] = listenerCapacity - 1 - i;
            }

            _freeCount = listenerCapacity;

            _utcNow = source.UtcNow;
            _lastMinuteIndex = GetMinuteIndex(_utcNow);
            _lastHourIndex = GetHourIndex(_utcNow);
            _lastDayIndex = GetDayIndex(_utcNow);
        }

        /// <summary>最近一次 Tick 读取到的 UTC 时间。构造后到第一次 Tick 之前是构造时的时间。</summary>
        public DateTime UtcNow
        {
            get { return _utcNow; }
        }

        /// <summary>最近一次 Tick 读取到的时间增量，单位为秒；负数、NaN 或无穷大已经夹成 0。</summary>
        public double DeltaSeconds
        {
            get { return _deltaSeconds; }
        }

        /// <summary>从构造开始累计的有效增量秒数，跳过非法增量。</summary>
        public double TotalSeconds
        {
            get { return _totalSeconds; }
        }

        /// <summary>已经完成的 Tick 次数，从 0 开始。</summary>
        public long FrameCount
        {
            get { return _frameCount; }
        }

        /// <summary>
        /// 推进一拍：读取宿主时钟，更新帧数、增量、累计时间和 UTC，然后派发本拍跨过的整分、整点、
        /// 整天边界。回调抛出的异常被捕获并写 Error 日志，本方法继续执行。
        /// <para>
        /// 热路径。嵌套调用直接返回，不做额外处理。边界按整天、整点、整分的顺序派发。
        /// </para>
        /// </summary>
        public void Tick()
        {
            if (_isTicking)
            {
                return;
            }

            Advance(_source.DeltaSeconds, _source.UtcNow);
        }

        /// <summary>
        /// 用调用方给出的增量推进一拍，UTC 仍然读自宿主时钟。给帧时间不由 <see cref="ITimeSource"/>
        /// 暴露的宿主使用，例如 Unity 层把 <c>Time.deltaTime</c>、暂停时传 0 直接交给框架。
        /// <para>
        /// 热路径。非法增量按 0 处理，帧数照常推进；嵌套调用直接返回。
        /// </para>
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数。负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            if (_isTicking)
            {
                return;
            }

            Advance(deltaSeconds, _source.UtcNow);
        }

        /// <summary>
        /// 两个 Tick 重载共用的推进逻辑。负责夹紧增量、累加时间、更新 UTC 并派发边界。
        /// 调用方已经排除嵌套调用。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量，可以是非法值，这里负责夹成 0。</param>
        /// <param name="utcNow">本拍的 UTC 时间，由调用方从宿主时钟读取。</param>
        private void Advance(double deltaSeconds, DateTime utcNow)
        {
            _isTicking = true;
            try
            {
                _frameCount++;

                double delta = deltaSeconds;
                if (!(delta > 0d) || double.IsInfinity(delta))
                {
                    delta = 0d;
                }

                _deltaSeconds = delta;
                _totalSeconds += delta;
                _utcNow = utcNow;

                DispatchBoundaries(utcNow);
            }
            finally
            {
                _isTicking = false;
            }
        }

        /// <summary>
        /// 订阅一种或多种时间边界。属于冷路径，写入一个空槽位，不分配。
        /// 新订阅从下一次 Tick 开始收到通知，不会收到本次 Tick 已经派发过的边界。
        /// </summary>
        /// <param name="kinds">要订阅的边界组合，不得是 <see cref="TimeBoundaryKind.None"/>，也不得包含未定义位。</param>
        /// <param name="listener">监听器，不得为 null。时间系统不持有它的所有权，取消订阅后可由调用方释放。</param>
        /// <returns>取消凭证；槽位已满时返回 <see cref="TimeSubscription.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kinds"/> 为 None 或包含未定义位。</exception>
        public TimeSubscription Subscribe(TimeBoundaryKind kinds, ITimeBoundaryListener listener)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            if (kinds == TimeBoundaryKind.None || (kinds & ~TimeBoundaryKind.All) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(kinds), "边界组合不能为空，也不能包含未定义的位。");
            }

            if (_freeCount == 0)
            {
                this.Warning("时间边界监听器容量已满，新的订阅被忽略。");
                return TimeSubscription.Invalid;
            }

            int index = _freeSlots[--_freeCount];
            ref ListenerSlot slot = ref _listeners[index];
            slot.Listener = listener;
            slot.Kinds = kinds;
            slot.StartFrame = _frameCount;
            slot.Active = true;

            return new TimeSubscription(this, index, slot.Version);
        }

        /// <summary>
        /// 释放一个订阅槽位。只由 <see cref="TimeSubscription.Cancel"/> 调用。
        /// 属于冷路径；凭证过期、已取消或槽位版本不匹配时返回 false，不改变任何状态。
        /// </summary>
        /// <param name="subscription">要取消的订阅凭证。</param>
        /// <returns>真正移除了订阅时返回 true。</returns>
        internal bool Unsubscribe(TimeSubscription subscription)
        {
            int index = subscription.Index;
            if ((uint)index >= (uint)_listeners.Length)
            {
                return false;
            }

            ref ListenerSlot slot = ref _listeners[index];
            if (!slot.Active || slot.Version != subscription.Version)
            {
                return false;
            }

            slot.Listener = null;
            slot.Kinds = TimeBoundaryKind.None;
            slot.Active = false;
            slot.Version++;
            _freeSlots[_freeCount++] = index;
            return true;
        }

        /// <summary>
        /// 比较本次 UTC 与上一次的分钟、小时、天数序号，按整天、整点、整分的顺序派发边界。
        /// 同类边界跨过多条时只派发最近一条，避免长时间卡顿后一次 Tick 触发大量回调。
        /// 时钟回拨时不派发，只把序号跟随到当前值。
        /// </summary>
        /// <param name="utcNow">本拍读取到的 UTC 时间。</param>
        private void DispatchBoundaries(DateTime utcNow)
        {
            long minuteIndex = GetMinuteIndex(utcNow);
            long hourIndex = GetHourIndex(utcNow);
            long dayIndex = GetDayIndex(utcNow);

            bool dayCrossed = dayIndex > _lastDayIndex;
            bool hourCrossed = hourIndex > _lastHourIndex;
            bool minuteCrossed = minuteIndex > _lastMinuteIndex;

            _lastDayIndex = dayIndex;
            _lastHourIndex = hourIndex;
            _lastMinuteIndex = minuteIndex;

            if (dayCrossed)
            {
                Dispatch(TimeBoundaryKind.Day, new DateTime(dayIndex * TimeSpan.TicksPerDay, DateTimeKind.Utc));
            }

            if (hourCrossed)
            {
                Dispatch(TimeBoundaryKind.Hour, new DateTime(hourIndex * TimeSpan.TicksPerHour, DateTimeKind.Utc));
            }

            if (minuteCrossed)
            {
                Dispatch(TimeBoundaryKind.Minute, new DateTime(minuteIndex * TimeSpan.TicksPerMinute, DateTimeKind.Utc));
            }
        }

        /// <summary>
        /// 把一种边界通知给所有订阅了它的监听器。逐个调用并隔离异常，回调里退订或新增订阅都不会破坏扫描。
        /// 本次 Tick 内新增的订阅由 <see cref="ListenerSlot.StartFrame"/> 跳过。
        /// </summary>
        /// <param name="kind">本次边界种类。</param>
        /// <param name="boundaryTime">最近一条该种类边界的 UTC 时间。</param>
        private void Dispatch(TimeBoundaryKind kind, DateTime boundaryTime)
        {
            for (int i = 0; i < _listeners.Length; i++)
            {
                ref ListenerSlot slot = ref _listeners[i];
                if (!slot.Active || (slot.Kinds & kind) == 0)
                {
                    continue;
                }

                if (slot.StartFrame >= _frameCount)
                {
                    continue;
                }

                ITimeBoundaryListener listener = slot.Listener!;
                try
                {
                    listener.OnTimeBoundary(kind, boundaryTime);
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }
            }
        }

        /// <summary>把 UTC 时间换算成从公元 1 年开始的整分序号。</summary>
        /// <param name="utcNow">UTC 时间。</param>
        /// <returns>整分序号，严格递增的整数。</returns>
        private static long GetMinuteIndex(DateTime utcNow)
        {
            return utcNow.Ticks / TimeSpan.TicksPerMinute;
        }

        /// <summary>把 UTC 时间换算成从公元 1 年开始的整点序号。</summary>
        /// <param name="utcNow">UTC 时间。</param>
        /// <returns>整点序号，严格递增的整数。</returns>
        private static long GetHourIndex(DateTime utcNow)
        {
            return utcNow.Ticks / TimeSpan.TicksPerHour;
        }

        /// <summary>把 UTC 时间换算成从公元 1 年开始的整天序号。</summary>
        /// <param name="utcNow">UTC 时间。</param>
        /// <returns>整天序号，严格递增的整数。</returns>
        private static long GetDayIndex(DateTime utcNow)
        {
            return utcNow.Ticks / TimeSpan.TicksPerDay;
        }

        /// <summary>
        /// 一个边界监听器槽位。构造时一次分配整个数组，槽位释放后由空闲栈复用，不单独分配对象。
        /// </summary>
        private struct ListenerSlot
        {
            /// <summary>监听器引用。空闲时为 null，由空闲栈标记槽位可复用。</summary>
            public ITimeBoundaryListener? Listener;

            /// <summary>该监听器订阅的边界组合。</summary>
            public TimeBoundaryKind Kinds;

            /// <summary>订阅创建时的帧号。派发时要求它严格早于当前帧，避免在本次 Tick 内新订阅就收到通知。</summary>
            public long StartFrame;

            /// <summary>槽位版本号。每次释放时自增，用来让旧凭证失效。</summary>
            public int Version;

            /// <summary>槽位是否已占用。false 表示可从空闲栈取出复用。</summary>
            public bool Active;
        }
    }
}
