namespace GameFramework.Net
{
    /// <summary>
    /// TCP 通道配置，位于 Core.Net。创建 <see cref="TcpChannel"/> 时校验一次，
    /// 连接成功后不再变化。
    /// <para>
    /// 寿命与分配：属于冷路径配置对象，由调用方创建并持有；通道只读，不释放。
    /// </para>
    /// </summary>
    public sealed class TcpChannelOptions
    {
        /// <summary>服务器地址，可以是 IP 或域名。默认 127.0.0.1。</summary>
        public string Host { get; set; } = "127.0.0.1";

        /// <summary>服务器端口，1 到 65535。</summary>
        public int Port { get; set; } = 1;

        /// <summary>连接超时毫秒数，必须大于 0，默认 5000。</summary>
        public int ConnectTimeoutMilliseconds { get; set; } = 5000;

        /// <summary>每次接收租用的缓冲大小，必须大于 0，默认 16 KiB。</summary>
        public int ReceiveBufferSize { get; set; } = NetProtocol.DefaultReceiveBufferSize;

        /// <summary>接收队列和发送队列的上限，必须大于 0，默认 256。</summary>
        public int QueueCapacity { get; set; } = NetProtocol.DefaultQueueCapacity;

        /// <summary>单帧消息体上限，必须大于 0，默认 1 MiB。</summary>
        public int MaxBodyLength { get; set; } = NetProtocol.DefaultMaxBodyLength;

        /// <summary>解析任务每次最多消费的原始缓冲数量，必须大于 0，默认 64。</summary>
        public int ParseBatchSize { get; set; } = 64;

        /// <summary>是否关闭 Nagle 算法，默认 true。游戏消息通常需要低延迟。</summary>
        public bool NoDelay { get; set; } = true;

        /// <summary>
        /// 压缩和批量发送配置，默认两项都关闭。开启批量后同一主拍的多条消息合成一个帧，
        /// 只占一个帧头和一次系统调用；开启压缩后达到阈值的帧体会被压缩。
        /// </summary>
        public NetChannelTuning Tuning { get; set; } = new NetChannelTuning();
    }
}
