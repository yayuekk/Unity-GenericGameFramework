namespace GameFramework.Async
{
    /// <summary>
    /// 异步操作完成回调，位于 Core。由调用方实现并在创建操作时传入，
    /// <see cref="AsyncSystem"/> 在主拍派发阶段调用它。
    /// <para>
    /// 用接口而不是 <c>Action</c>：同一种操作反复创建时回调对象可以复用，热路径不产生闭包和委托分配。
    /// 实现方通常把回调实例存成字段或启动期创建一次；本接口不持有它的所有权，操作取消后可由调用方释放。
    /// </para>
    /// <para>
    /// 线程：与 <see cref="AsyncSystem"/> 相同，只在主拍调用，不并发。
    /// </para>
    /// </summary>
    public interface IAsyncCallback
    {
        /// <summary>
        /// 操作完成时在主拍回调一次。取消的操作不会回调，所以回调里不需要再判断取消。
        /// <para>
        /// 本方法内可以创建新的异步操作、取消同拍内其它到期操作、关闭组；新建的操作最早下一拍完成。
        /// 抛出的异常由 <see cref="AsyncSystem"/> 捕获并写 Error 日志，同拍其它回调继续执行。
        /// </para>
        /// </summary>
        /// <param name="handle">刚刚完成的操作凭证。回调返回时该凭证已经失效，槽位可以已被新操作复用。</param>
        void OnCompleted(AsyncHandle handle);
    }
}
