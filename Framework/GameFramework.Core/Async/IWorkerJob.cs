using GameFramework.Threading;

namespace GameFramework.Async
{
    /// <summary>
    /// 投到工作线程执行的作业，位于 Core。由 <see cref="AsyncSystem"/> 的上层模块提交，
    /// 在 <see cref="TaskThread.AnyWorker"/> 上调用 <see cref="Execute"/>，完成后回到主拍触发
    /// <see cref="IAsyncCallback"/>。
    /// <para>
    /// 用接口而不是委托：作业对象由调用方复用，提交不产生闭包。作业把只读输入放在字段里，
    /// 把结果写进调用方自己准备的槽位；写完再返回，主拍回调里才能读。
    /// </para>
    /// <para>
    /// 线程：<see cref="Execute"/> 在工作线程上调用，不得访问 Unity、Lua 和只在主拍读写的状态。
    /// 循环里要查询 <see cref="CancellationToken.IsCancellationRequested"/> 并自行返回。
    /// 抛出的异常会被捕获并写 Error 日志，主拍不回调成功。
    /// </para>
    /// </summary>
    public interface IWorkerJob
    {
        /// <summary>
        /// 在工作线程上执行一次。取消时尽快返回。不得阻塞等待主拍。
        /// </summary>
        /// <param name="cancellation">本次提交的取消令牌。操作被取消或槽位被关闭时变为已取消。</param>
        void Execute(CancellationToken cancellation);
    }
}
