namespace GameFramework.Timer
{
    /// <summary>
    /// 计时器回调接口，位于 Core。由业务实现，通过 <see cref="TimerSystem.Schedule(TimerType, int, ITimerListener)"/>
    /// 注册，每到一个间隔在 <see cref="TimerSystem.Tick(double)"/> 的主拍里调用一次。
    /// <para>
    /// 需要回调带状态或复用同一个实例时实现本接口；只想传方法组、lambda 或事件委托时改用
    /// <see cref="TimerSystem.Schedule(TimerType, int, System.Action{TimerId, TimerType})"/>，
    /// 两者在计时、暂停、取消上的行为完全一致。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用。回调里可以暂停、恢复、取消自己或其他计时器，也可以创建新计时器；
    /// 不要递归调用 <see cref="TimerSystem.Tick(double)"/>，不要阻塞主线程。
    /// </para>
    /// <para>
    /// 回调抛出的异常由 <see cref="TimerSystem"/> 捕获并写 Error 日志，其他计时器继续运行。
    /// </para>
    /// </summary>
    public interface ITimerListener
    {
        /// <summary>
        /// 计时器到点时调用。一次 Tick 内同一个计时器最多回调一次，跨过的多余间隔会被合并。
        /// </summary>
        /// <param name="id">触发本次回调的计时器句柄。回调期间仍然有效，回调返回后可能被取消或完成。</param>
        /// <param name="type">该计时器的固定间隔类型。</param>
        void OnTimerElapsed(TimerId id, TimerType type);
    }
}
