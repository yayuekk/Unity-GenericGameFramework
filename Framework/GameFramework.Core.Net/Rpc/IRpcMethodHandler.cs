namespace GameFramework.Net
{
    /// <summary>
    /// 服务器端 RPC 方法处理器，位于 Core.Net。业务按方法注册一个处理器，服务器每收到一条请求就回调
    /// <see cref="OnRpcRequest"/>；客户端结束请求流回调 <see cref="OnRpcHalfClose"/>；客户端取消回调
    /// <see cref="OnRpcCanceled"/>。
    /// <para>
    /// 层：Core.Net 的服务器端口。处理器只依赖 <see cref="RpcServerCallContext"/> 和 <see cref="RpcRequestView"/>，
    /// 不接触信封、连接或 Socket；服务器端和 Unity 客户端可以复用同一份业务处理器。
    /// </para>
    /// <para>
    /// 线程：只由 <see cref="RpcServer.OnFrameReceived"/> 的调用方线程回调，通常是服务器会话线程或主拍。
    /// 处理器不得阻塞；需要异步完成时保存上下文，稍后在同一个线程调用 <see cref="RpcServerCallContext.TryComplete"/>。
    /// 处理器抛异常时服务器捕获、写 Error 日志并用 <see cref="RpcStatus.Internal"/> 结束调用。
    /// </para>
    /// </summary>
    public interface IRpcMethodHandler
    {
        /// <summary>
        /// 收到一条请求负载。一元调用只回调一次，且 <see cref="RpcRequestView.EndStream"/> 为 true。
        /// </summary>
        /// <param name="context">调用上下文，可保存到异步完成时使用。</param>
        /// <param name="request">请求视图，负载只在本次回调期间有效。</param>
        void OnRpcRequest(in RpcServerCallContext context, RpcRequestView request);

        /// <summary>
        /// 客户端结束了请求流，但没有把结束标志放在最后一条请求上。处理器可以在这里补发响应并结束调用。
        /// </summary>
        /// <param name="context">调用上下文。</param>
        void OnRpcHalfClose(in RpcServerCallContext context);

        /// <summary>
        /// 客户端取消了调用，或连接断开导致调用失效。之后不要再发响应；处理器应归还自己占用的资源。
        /// </summary>
        /// <param name="context">已经失效的调用上下文，只用于读取调用号和方法。</param>
        void OnRpcCanceled(in RpcServerCallContext context);
    }
}
