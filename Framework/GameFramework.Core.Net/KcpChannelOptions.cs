namespace GameFramework.Net
{
    /// <summary>
    /// KCP 通道配置，位于 Core.Net。创建 <see cref="KcpChannel"/> 时校验一次，连接成功后不再变化。
    /// <para>
    /// 寿命与分配：属于冷路径配置对象，由调用方创建并持有；通道只读，不释放。
    /// </para>
    /// </summary>
    public sealed class KcpChannelOptions
    {
        /// <summary>服务器地址，可以是 IP 或域名。默认 127.0.0.1。</summary>
        public string Host { get; set; } = "127.0.0.1";

        /// <summary>服务器 UDP 端口，1 到 65535。</summary>
        public int Port { get; set; } = 1;

        /// <summary>KCP 会话编号，收发两端必须一致；0 也是合法值。默认 1。</summary>
        public uint Conv { get; set; } = 1;

        /// <summary>MTU，必须大于等于 50，默认 1400。实际 UDP 数据报不超过该值。</summary>
        public int Mtu { get; set; } = 1400;

        /// <summary>发送窗口，单位是段，必须大于 0，默认 128。</summary>
        public int SendWindow { get; set; } = 128;

        /// <summary>接收窗口，单位是段，必须大于 0，默认 128。</summary>
        public int ReceiveWindow { get; set; } = 128;

        /// <summary>内部刷新间隔，毫秒，必须大于 0，默认 10。越小延迟越低，CPU 占用越高。</summary>
        public int UpdateIntervalMilliseconds { get; set; } = 10;

        /// <summary>是否启用 nodelay，默认 true。</summary>
        public bool NoDelay { get; set; } = true;

        /// <summary>快速重传阈值，0 表示关闭，默认 2。</summary>
        public int FastResend { get; set; } = 2;

        /// <summary>是否忽略拥塞窗口，默认 true。游戏消息通常不需要 KCP 的拥塞控制。</summary>
        public bool NoCongestionControl { get; set; } = true;

        /// <summary>每次接收租用的缓冲大小，必须大于 0，默认 64 KiB，足以容纳一个 UDP 数据报。</summary>
        public int ReceiveBufferSize { get; set; } = 64 * 1024;

        /// <summary>接收队列和发送队列的上限，必须大于 0，默认 256。</summary>
        public int QueueCapacity { get; set; } = NetProtocol.DefaultQueueCapacity;

        /// <summary>单帧消息体上限，必须大于 0，默认 1 MiB。</summary>
        public int MaxBodyLength { get; set; } = NetProtocol.DefaultMaxBodyLength;

        /// <summary>解析任务每次最多消费的原始缓冲数量，必须大于 0，默认 64。</summary>
        public int ParseBatchSize { get; set; } = 64;

        /// <summary>
        /// 压缩和批量发送配置，默认两项都关闭。开启批量后同一主拍的多条消息合成一个帧；
        /// 开启压缩后达到阈值的帧体会被压缩。批量上限默认 1200 字节，接近常见 MTU。
        /// </summary>
        public NetChannelTuning Tuning { get; set; } = new NetChannelTuning();
    }
}
