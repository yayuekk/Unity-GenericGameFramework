namespace GameFramework.Net
{
    /// <summary>
    /// HTTP 通道配置，位于 Core.Net。创建 <see cref="HttpChannel"/> 时校验一次，之后不再变化。
    /// <para>
    /// 寿命与分配：属于冷路径配置对象，由调用方创建并持有；通道只读，不释放。
    /// </para>
    /// </summary>
    public sealed class HttpChannelOptions
    {
        /// <summary>完整请求地址，必须是绝对的 http 或 https 地址。默认 http://127.0.0.1/。</summary>
        public string Url { get; set; } = "http://127.0.0.1/";

        /// <summary>请求方法，默认 POST。消息帧放在请求体里。</summary>
        public HttpTransportMethod Method { get; set; } = HttpTransportMethod.Post;

        /// <summary>请求体类型，默认 application/octet-stream。</summary>
        public string ContentType { get; set; } = "application/octet-stream";

        /// <summary>单次请求超时毫秒数，必须大于 0，默认 10000。</summary>
        public int TimeoutMilliseconds { get; set; } = 10000;

        /// <summary>同时在途的请求上限，必须大于 0，默认 8。达到上限时 Send 返回 false。</summary>
        public int MaxConcurrentRequests { get; set; } = 8;

        /// <summary>单帧消息体上限，必须大于 0，默认 1 MiB。</summary>
        public int MaxBodyLength { get; set; } = NetProtocol.DefaultMaxBodyLength;

        /// <summary>单个 HTTP 响应体上限，必须大于 0，默认消息体上限加扩展头上限。</summary>
        public int MaxResponseBodyLength { get; set; } = NetProtocol.DefaultMaxBodyLength + NetProtocol.MaxHeaderLength;

        /// <summary>
        /// 压缩配置，默认关闭。HTTP 没有长连接和批量刷出时机，只使用压缩开关和阈值；
        /// <see cref="NetChannelTuning.EnableBatching"/> 和批量上限对 HTTP 无效。
        /// </summary>
        public NetChannelTuning Tuning { get; set; } = new NetChannelTuning();
    }
}
