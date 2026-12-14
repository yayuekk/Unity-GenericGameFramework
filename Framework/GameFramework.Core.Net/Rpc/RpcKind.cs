namespace GameFramework.Net
{
    /// <summary>
    /// RPC 信封的类型，位于 Core.Net。一条 RPC 消息体永远是「信封 + 可选负载」，
    /// 信封里的 <see cref="RpcKind"/> 决定 <see cref="RpcServer"/> 和 <see cref="RpcClient"/> 怎么处理。
    /// <para>
    /// 寿命与分配：枚举，不分配。数字写进线格式，不能随意调整。
    /// </para>
    /// </summary>
    public enum RpcKind
    {
        /// <summary>非法类型，解码时拒绝。</summary>
        Invalid = 0,

        /// <summary>客户端发往服务器的一条请求负载。</summary>
        Request = 1,

        /// <summary>服务器发往客户端的一条响应负载。</summary>
        Response = 2,

        /// <summary>服务器结束调用，携带最终状态和状态说明。</summary>
        End = 3,

        /// <summary>客户端取消调用，服务器不再发送响应。</summary>
        Cancel = 4,

        /// <summary>客户端结束请求流，之后不会再发请求，但调用还没结束。</summary>
        HalfClose = 5,
    }
}
