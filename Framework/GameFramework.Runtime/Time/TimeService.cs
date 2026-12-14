using System;
using GameFramework.Time;
using GameFramework.Timer;

namespace GameFramework.Runtime.Time
{
    /// <summary>
    /// 时间模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器都通过本类型订阅边界、
    /// 创建和操作计时器，不持有 <see cref="TimeModule"/>，也不自己创建 <see cref="TimeSystem"/>
    /// 或 <see cref="TimerSystem"/>。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入；
    /// 每拍由组合根调用模块的 <c>Tick</c>，本类型不驱动时间，也不暴露 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，
    /// 不释放模块。所有成员只做一次转发，热路径零分配。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class TimeService
    {
        /// <summary>已装入的时间服务。为 null 表示组合根还没初始化。</summary>
        private static ITimeService? _service;

        /// <summary>是否已装入时间服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>最近一次 Tick 读取到的 UTC 时间。Tick 之前是构造时读到的值。</summary>
        public static DateTime UtcNow
        {
            get { return CurrentOrThrow.UtcNow; }
        }

        /// <summary>最近一次 Tick 的有效增量秒数；非法值已经被夹成 0，暂停时为 0。</summary>
        public static double DeltaSeconds
        {
            get { return CurrentOrThrow.DeltaSeconds; }
        }

        /// <summary>从组合根创建开始累计的有效增量秒数。</summary>
        public static double TotalSeconds
        {
            get { return CurrentOrThrow.TotalSeconds; }
        }

        /// <summary>已经完成的 Tick 次数，从 0 开始。</summary>
        public static long FrameCount
        {
            get { return CurrentOrThrow.FrameCount; }
        }

        /// <summary>尚未取消的计时器数量，包含暂停中的计时器。</summary>
        public static int ActiveTimerCount
        {
            get { return CurrentOrThrow.ActiveTimerCount; }
        }

        /// <summary>可同时存在的计时器上限，由组合根在启动期确定，不扩容。</summary>
        public static int TimerCapacity
        {
            get { return CurrentOrThrow.TimerCapacity; }
        }

        /// <summary>
        /// 订阅整分、整点或整天边界。冷路径，不分配；新订阅从下一次 Tick 开始收到通知。
        /// </summary>
        /// <param name="kinds">要订阅的边界组合，不得为 <see cref="TimeBoundaryKind.None"/>，也不得包含未定义位。</param>
        /// <param name="listener">边界监听器，不得为 null。本类型不持有它的所有权，取消订阅后由调用方释放。</param>
        /// <returns>取消凭证；容量满时返回 <see cref="TimeSubscription.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kinds"/> 为空或包含未定义位。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static TimeSubscription Subscribe(TimeBoundaryKind kinds, ITimeBoundaryListener listener)
        {
            return CurrentOrThrow.Subscribe(kinds, listener);
        }

        /// <summary>
        /// 创建按秒、按分或按小时的固定间隔计时器。冷路径，不分配；第一次回调在累计够一个完整间隔后。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="listener">到期回调，不得为 null。本类型不持有它的所有权，取消后由调用方释放。</param>
        /// <returns>计时器句柄；容量满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static TimerId Schedule(TimerType type, int repeatCount, ITimerListener listener)
        {
            return CurrentOrThrow.Schedule(type, repeatCount, listener);
        }

        /// <summary>
        /// 创建按秒、按分或按小时的固定间隔计时器，用带句柄和类型的委托接收到期回调。
        /// 冷路径；委托本身由调用方创建，反复注册请把委托缓存到字段。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="handler">到期回调，不得为 null。本类型只保存引用，取消后由调用方释放。</param>
        /// <returns>计时器句柄；容量满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static TimerId Schedule(TimerType type, int repeatCount, Action<TimerId, TimerType> handler)
        {
            return CurrentOrThrow.Schedule(type, repeatCount, handler);
        }

        /// <summary>
        /// 创建按秒、按分或按小时的固定间隔计时器，用无参委托接收到期回调。
        /// 冷路径；委托本身由调用方创建，反复注册请把委托缓存到字段。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="action">到期回调，不得为 null。本类型只保存引用，取消后由调用方释放。</param>
        /// <returns>计时器句柄；容量满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static TimerId Schedule(TimerType type, int repeatCount, Action action)
        {
            return CurrentOrThrow.Schedule(type, repeatCount, action);
        }

        /// <summary>暂停计时器，已累计的时间保留，恢复后从下一拍继续累计。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Pause(TimerId id)
        {
            return CurrentOrThrow.Pause(id);
        }

        /// <summary>恢复暂停中的计时器。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Resume(TimerId id)
        {
            return CurrentOrThrow.Resume(id);
        }

        /// <summary>取消计时器并释放槽位，旧句柄随后失效。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>真正取消了一个计时器时返回 true；过期或已取消的句柄返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Cancel(TimerId id)
        {
            return CurrentOrThrow.Cancel(id);
        }

        /// <summary>查询计时器是否正在运行，暂停中的计时器返回 false。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器未暂停时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsTimerActive(TimerId id)
        {
            return CurrentOrThrow.IsTimerActive(id);
        }

        /// <summary>查询计时器是否处于暂停状态。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器已暂停时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsTimerPaused(TimerId id)
        {
            return CurrentOrThrow.IsTimerPaused(id);
        }

        /// <summary>查询计时器是否仍然存在，运行或暂停都算存在。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且没有被取消或完成时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsTimerAlive(TimerId id)
        {
            return CurrentOrThrow.IsTimerAlive(id);
        }

        /// <summary>取消全部计时器。用于场景切换或退出；在 Tick 或计时器回调里调用返回 false，不改变状态。</summary>
        /// <returns>清空成功时返回 true；正在 Tick 中时返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool ClearTimers()
        {
            return CurrentOrThrow.ClearTimers();
        }

        /// <summary>
        /// 装入时间服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">时间服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(ITimeService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("时间服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下时间服务。只由组合根在停止 Tick、取消计时器之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检，
        /// 避免一个模块装上、另一个模块冲突时留下半装状态。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(ITimeService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static ITimeService CurrentOrThrow
        {
            get
            {
                ITimeService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "时间服务未初始化：Runtime 组合根先调用 TimeService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
