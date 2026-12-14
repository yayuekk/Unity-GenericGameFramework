namespace GameFramework.Threading
{
    /// <summary>
    /// 带就绪时刻的工作项，位于 Core。线程池在投递时写下时刻，执行前用它算等待时间。
    /// 不实现这个接口的工作项只计入执行分布，不计入等待分布。
    /// <para>实现者是可复用的任务节点。时刻由投递方写入，执行方读完清掉。</para>
    /// </summary>
    internal interface IScheduledWork
    {
        /// <summary>
        /// 写下就绪时刻。0 表示没有时刻。其它线程可能马上读取，写入必须对其可见。
        /// </summary>
        /// <param name="ticks"><see cref="System.Diagnostics.Stopwatch.GetTimestamp"/> 的返回值。0 表示清除。</param>
        void MarkReady(long ticks);

        /// <summary>读取就绪时刻。0 表示还没写下或已经清掉。</summary>
        /// <returns>就绪时刻；没有时刻时为 0。</returns>
        long ReadReadyTicks();
    }
}
