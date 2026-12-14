namespace GameFramework.Threading
{
    /// <summary>
    /// 任务图节点的执行线程，位于 Core。由 <see cref="TaskGraphSystem.Submit(IGraphTask, TaskThread)"/> 在提交时选定，
    /// 前驱全部完成、计数归零后，节点只会被投到对应的队列。
    /// </summary>
    public enum TaskThread : byte
    {
        /// <summary>
        /// 任意工作线程。由 <see cref="WorkerPool"/> 取出执行，顺序不确定。
        /// 执行期间不得访问 Unity、Lua 或只在主拍读写的状态。
        /// </summary>
        AnyWorker = 0,

        /// <summary>
        /// 主拍。节点作为 <see cref="IMainThreadCommand"/> 投进邮筒，由
        /// <see cref="TaskGraphSystem.Drain"/> 在固定阶段取出执行。可以安全改主拍状态。
        /// </summary>
        MainThread = 1,
    }
}
