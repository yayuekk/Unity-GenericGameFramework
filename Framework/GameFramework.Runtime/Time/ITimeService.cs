using System;
using GameFramework.Time;
using GameFramework.Timer;

namespace GameFramework.Runtime.Time
{
    /// <summary>
    /// 对上层暴露的时间服务，位于 Runtime。Unity、XLua、Lua 和服务器通过静态类
    /// <see cref="TimeService"/> 取到本接口，不直接创建 <see cref="TimeModule"/>、<see cref="TimeSystem"/>
    /// 或 <see cref="TimerSystem"/>，也不各自持有一份时钟。
    /// <para>
    /// 实现由 Runtime 组合根在启动期创建并持有；本接口不暴露 <c>Tick</c>，整拍推进由宿主持有
    /// <see cref="IRuntime"/> 或 <see cref="Tick.TickDriver"/> 调用。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。IO 线程要用时间服务时先切回主拍。
    /// 提交类成员（<see cref="Subscribe"/>、<see cref="Schedule(TimerType, int, ITimerListener)"/>）是冷路径，不分配；读取属性是一次字段读取。
    /// </para>
    /// </summary>
    public interface ITimeService
    {
        /// <summary>最近一次 Tick 读取到的 UTC 时间。Tick 之前是构造时读到的值。</summary>
        DateTime UtcNow { get; }

        /// <summary>最近一次 Tick 的有效增量秒数；非法值已经被夹成 0，暂停时为 0。</summary>
        double DeltaSeconds { get; }

        /// <summary>从组合根创建开始累计的有效增量秒数。</summary>
        double TotalSeconds { get; }

        /// <summary>已经完成的 Tick 次数，从 0 开始。用于判断这一拍是否已经推进过。</summary>
        long FrameCount { get; }

        /// <summary>尚未取消的计时器数量，包含暂停中的计时器。</summary>
        int ActiveTimerCount { get; }

        /// <summary>可同时存在的计时器上限，由组合根在启动期确定，不扩容。</summary>
        int TimerCapacity { get; }

        /// <summary>
        /// 订阅整分、整点或整天边界。冷路径，不分配；新订阅从下一次 Tick 开始收到通知。
        /// </summary>
        /// <param name="kinds">要订阅的边界组合，不得为 <see cref="TimeBoundaryKind.None"/>，也不得包含未定义位。</param>
        /// <param name="listener">边界监听器，不得为 null。时间服务不持有它的所有权，取消订阅后由调用方释放。</param>
        /// <returns>取消凭证；容量满时返回 <see cref="TimeSubscription.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kinds"/> 为空或包含未定义位。</exception>
        TimeSubscription Subscribe(TimeBoundaryKind kinds, ITimeBoundaryListener listener);

        /// <summary>
        /// 创建按秒、按分或按小时的固定间隔计时器。冷路径，不分配；第一次回调在累计够一个完整间隔后。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="listener">到期回调，不得为 null。时间服务不持有它的所有权，取消后由调用方释放。</param>
        /// <returns>计时器句柄；容量满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        TimerId Schedule(TimerType type, int repeatCount, ITimerListener listener);

        /// <summary>
        /// 创建按秒、按分或按小时的固定间隔计时器，用带句柄和类型的委托接收到期回调。
        /// 冷路径；委托本身由调用方创建，反复注册请把委托缓存到字段。
        /// <para>
        /// 委托在创建时按值保存，多播委托按注册顺序依次调用，之后再对原委托 <c>+=</c> 不影响已创建的计时器。
        /// 计时、暂停、恢复和取消的行为与接口重载完全一致。
        /// </para>
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="handler">到期回调，不得为 null。时间服务只保存引用，取消后由调用方释放。</param>
        /// <returns>计时器句柄；容量满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        TimerId Schedule(TimerType type, int repeatCount, Action<TimerId, TimerType> handler);

        /// <summary>
        /// 创建按秒、按分或按小时的固定间隔计时器，用无参委托接收到期回调。
        /// 冷路径；委托本身由调用方创建，反复注册请把委托缓存到字段。
        /// </summary>
        /// <param name="type">固定间隔类型。</param>
        /// <param name="repeatCount">总回调次数，必须是 -1 或大于 0；-1 表示无限循环。</param>
        /// <param name="action">到期回调，不得为 null。时间服务只保存引用，取消后由调用方释放。</param>
        /// <returns>计时器句柄；容量满时返回 <see cref="TimerId.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> 未定义，或 <paramref name="repeatCount"/> 为 0 或小于 -1。</exception>
        TimerId Schedule(TimerType type, int repeatCount, Action action);

        /// <summary>暂停计时器，已累计的时间保留，恢复后从下一拍继续累计。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        bool Pause(TimerId id);

        /// <summary>恢复暂停中的计时器。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效时返回 true；过期、已取消或已完成的句柄返回 false。</returns>
        bool Resume(TimerId id);

        /// <summary>取消计时器并释放槽位，旧句柄随后失效。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>真正取消了一个计时器时返回 true；过期或已取消的句柄返回 false。</returns>
        bool Cancel(TimerId id);

        /// <summary>查询计时器是否正在运行，暂停中的计时器返回 false。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器未暂停时返回 true。</returns>
        bool IsTimerActive(TimerId id);

        /// <summary>查询计时器是否处于暂停状态。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且计时器已暂停时返回 true。</returns>
        bool IsTimerPaused(TimerId id);

        /// <summary>查询计时器是否仍然存在，运行或暂停都算存在。</summary>
        /// <param name="id">计时器句柄。</param>
        /// <returns>句柄有效且没有被取消或完成时返回 true。</returns>
        bool IsTimerAlive(TimerId id);

        /// <summary>取消全部计时器。用于场景切换或退出；在 Tick 或计时器回调里调用返回 false，不改变状态。</summary>
        /// <returns>清空成功时返回 true；正在 Tick 中时返回 false。</returns>
        bool ClearTimers();
    }
}
