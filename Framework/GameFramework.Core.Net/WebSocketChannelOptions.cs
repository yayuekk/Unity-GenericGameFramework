namespace GameFramework.Net
{
    /// <summary>
    /// WebSocket 客户端通道配置，位于 Core.Net。创建通道时校验一次，握手成功后不再变化。
    /// <para>
    /// 寿命与分配：属于冷路径配置对象，由调用方创建并持有；通道只读，不释放。
    /// </para>
    /// </summary>
    public sealed class WebSocketChannelOptions
    {
        /// <summary>
        /// 完整的 WebSocket 地址，必须是绝对 URI，方案只能是 <c>ws</c> 或 <c>wss</c>。
        /// 例如 <c>ws://127.0.0.1:9002/game</c>。
        /// </summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// 可选的子协议名，对应握手头 <c>Sec-WebSocket-Protocol</c>。
        /// 为空或 null 时不发送该头。
        /// </summary>
        public string? SubProtocol { get; set; }

        /// <summary>握手超时毫秒数，必须大于 0，默认 5000。</summary>
        public int ConnectTimeoutMilliseconds { get; set; } = 5000;

        /// <summary>
        /// 控制帧保活间隔毫秒数，默认 30000。0 表示关闭保活。
        /// 保活由 BCL <c>ClientWebSocket</c> 自己发 Ping，业务帧不经过这里。
        /// </summary>
        public int KeepAliveIntervalMilliseconds { get; set; } = 30000;

        /// <summary>每次接收租用的缓冲大小，必须大于 0，默认 16 KiB。</summary>
        public int ReceiveBufferSize { get; set; } = NetProtocol.DefaultReceiveBufferSize;

        /// <summary>接收队列和发送队列的上限，必须大于 0，默认 256。</summary>
        public int QueueCapacity { get; set; } = NetProtocol.DefaultQueueCapacity;

        /// <summary>单帧消息体上限，必须大于 0，默认 1 MiB。</summary>
        public int MaxBodyLength { get; set; } = NetProtocol.DefaultMaxBodyLength;

        /// <summary>解析任务每次最多消费的原始缓冲数量，必须大于 0，默认 64。</summary>
        public int ParseBatchSize { get; set; } = 64;

        /// <summary>
        /// 压缩和批量发送配置，默认两项都关闭。开启批量后同一主拍的多条消息合成一个帧，
        /// 再作为一条二进制 WebSocket 消息发出。
        /// </summary>
        public NetChannelTuning Tuning { get; set; } = new NetChannelTuning();
    }
}
