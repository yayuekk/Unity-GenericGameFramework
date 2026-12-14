namespace GameFramework.Threading
{
    /// <summary>
    /// 一条要在主拍执行的主线程命令，位于 Core。由任意线程通过
    /// <see cref="MainThreadMailbox.Post"/> 投递，主拍在固定阶段取出并调用 <see cref="Execute"/>。
    /// <para>
    /// 这是本框架里唯一允许把「别的线程算出来的结果」带回主拍的通道，对应 UE 的
    /// <c>AsyncTask(ENamedThreads::GameThread, ...)</c>。命令对象通常从池里取出，
    /// 填好结果后投递，执行完立刻归还，因此每拍不产生新对象。
    /// </para>
    /// <para>
    /// 线程：<see cref="Execute"/> 只在主拍调用，可以安全操作 Unity、Lua、状态机和模块字段。
    /// 命令对象在投递之后不得再被生产者线程改写。
    /// </para>
    /// </summary>
    public interface IMainThreadCommand
    {
        /// <summary>
        /// 在主拍执行一次。抛出的异常由邮筒捕获、计入失败数并写 Error 日志，同拍其它命令继续执行。
        /// 实现里可以再投递命令、创建计时器和异步操作。
        /// </summary>
        void Execute();
    }
}
