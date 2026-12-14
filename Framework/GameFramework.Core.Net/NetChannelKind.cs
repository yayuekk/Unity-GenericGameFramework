namespace GameFramework.Net
{
    /// <summary>
    /// 网络通道类型，位于 Core.Net。消息头里不写通道，通道类型由收到消息的会话决定，
    /// 分发时再放进 <see cref="NetMessageView.Channel"/> 交给上层。
    /// <para>
    /// 寿命与分配：值类型枚举，不分配。
    /// </para>
    /// </summary>
    public enum NetChannelKind : byte
    {
        /// <summary>面向连接的 TCP 通道，内部处理粘包、半包。</summary>
        Tcp = 0,

        /// <summary>基于 UDP 的自研可靠 KCP 通道，内部处理重传、分片和重组。</summary>
        Kcp = 1,

        /// <summary>HTTP 请求响应通道，一帧消息对应一次请求或响应体。</summary>
        Http = 2,

        /// <summary>WebSocket 客户端通道。二进制消息里承载与 TCP 相同的协议帧。</summary>
        WebSocket = 3,
    }
}
