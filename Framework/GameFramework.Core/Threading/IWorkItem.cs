namespace GameFramework.Threading
{
    /// <summary>
    /// 一个可执行的工作项，位于 Core。由 <see cref="WorkerPool"/> 在工作线程上取出并调用
    /// <see cref="Execute"/>，或者在内联模式下由投递方线程直接调用。
    /// <para>
    /// 用接口而不是 <c>Action</c>：同一种工作反复投递时实现可以复用，热路径不产生委托和闭包分配。
    /// 实现方通常把状态放在字段里，从池中取出后调用方填好状态再投递。
    /// </para>
    /// <para>
    /// 线程：<see cref="Execute"/> 在工作线程上调用，**不得**访问 Unity API、Lua、状态机、
    /// 模块字段或任何只在主拍读写的集合。需要影响主拍状态时把结果写进命令，
    /// 投递到 <see cref="MainThreadMailbox"/>，由主拍执行。
    /// </para>
    /// </summary>
    public interface IWorkItem
    {
        /// <summary>
        /// 执行工作。抛出的异常由工作线程池捕获、计入失败数并写 Error 日志，不会终止线程。
        /// 实现不得阻塞等待主拍，否则会占住工作线程。
        /// </summary>
        void Execute();
    }
}
