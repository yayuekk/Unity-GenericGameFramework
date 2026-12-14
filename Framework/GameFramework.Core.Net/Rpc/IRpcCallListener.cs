namespace GameFramework.Net
{
    /// <summary>
    /// RPC 客户端调用回调，位于 Core.Net。服务器每发来一条响应负载回调一次 <see cref="OnRpcMessage"/>，
    /// 调用结束时回调一次 <see cref="OnRpcCompleted"/>；两个回调都在主拍执行，可以直接读写游戏状态。
    /// <para>
    /// 层：业务通过实现本接口接收 RPC 结果，不接触信封、调用号或通道。
    /// </para>
    /// <para>
    /// 线程：只由 <see cref="RpcClient.Tick(double)"/> 或消息派发线程在主拍调用；实现里不要阻塞。
    /// 回调里可以再次发起或取消其它调用；取消当前调用后 <see cref="OnRpcCompleted"/> 会立即回调。
    /// </para>
    /// </summary>
    public interface IRpcCallListener
    {
        /// <summary>
        /// 收到一条响应负载。负载只在本次回调期间有效，需要保存时自己复制。
        /// </summary>
        /// <param name="message">响应视图，不得保存其负载切片。</param>
        void OnRpcMessage(in RpcResponseView message);

        /// <summary>
        /// 调用结束，携带最终状态；成功时 <see cref="RpcCompletion.Status"/> 为 <see cref="RpcStatus.Ok"/>。
        /// 每个调用只回调一次，之后不会再收到消息。
        /// </summary>
        /// <param name="completion">结束信息，可安全保存。</param>
        void OnRpcCompleted(in RpcCompletion completion);
    }
}
