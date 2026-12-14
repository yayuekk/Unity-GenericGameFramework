namespace GameFramework.Threading
{
    /// <summary>
    /// 任务图上的可执行体，位于 Core。由 <see cref="TaskGraphSystem"/> 在节点的前驱全部完成、
    /// 计数归零后调用 <see cref="Execute"/>。
    /// <para>
    /// 用接口而不是 <c>Action</c>：同一类工作反复提交时实现可以复用，热路径不产生委托和闭包。
    /// 实现把状态放在字段里，从池取出、填好再提交；<see cref="Execute"/> 返回后图不再持有该对象，
    /// 实现可以立刻归还池。
    /// </para>
    /// <para>
    /// 线程：执行线程由提交时的 <see cref="TaskThread"/> 决定。
    /// <see cref="TaskThread.AnyWorker"/> 上不得碰 Unity、Lua 和主拍状态；
    /// <see cref="TaskThread.MainThread"/> 上可以。抛出的异常由图捕获、计入失败数并写 Error 日志，
    /// 节点仍会完成并解锁后继，避免一张图卡死。
    /// </para>
    /// </summary>
    public interface IGraphTask
    {
        /// <summary>
        /// 执行本节点的工作。只调用一次。抛出的异常由图捕获，不会终止工作线程，也不会阻止后继派发。
        /// 实现不得在工作线程上阻塞等待主拍。
        /// </summary>
        void Execute();
    }
}
