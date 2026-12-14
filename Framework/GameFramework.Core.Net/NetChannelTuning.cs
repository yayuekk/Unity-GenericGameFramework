using System;

namespace GameFramework.Net
{
    /// <summary>
    /// TCP 和 KCP 通道共用的发送优化配置，位于 Core.Net。决定要不要压帧体、
    /// 要不要把同一时刻的多条消息合成一个批量帧发出。默认两项都关闭，
    /// 保持「一条消息一个帧」的直观语义。
    /// <para>
    /// 层：Core.Net 的通道配置。由调用方在创建通道前填好，通道只读，之后不再变化。
    /// </para>
    /// <para>
    /// 寿命与分配：配置对象由调用方创建并持有；压缩器和批量缓冲由通道在构造时创建，
    /// 属于启动期长生命，通道释放时归还。压缩器在第一次真正压缩时才分配哈希表。
    /// </para>
    /// <para>
    /// 线程：只在创建通道前读写，通道运行后不再修改，避免和解析线程竞争。
    /// </para>
    /// </summary>
    public sealed class NetChannelTuning
    {
        /// <summary>默认启用的压缩器实例，只用于解压。解压无状态，可以跨通道共享。</summary>
        private static readonly INetCompressor SharedDecompressor = new NetLz4Compressor();

        /// <summary>
        /// 是否压缩帧体，默认 false。开启后只有帧体达到 <see cref="CompressionThresholdBytes"/>
        /// 且压缩收益达到 <see cref="CompressionMinimumGainPercent"/> 才发压缩帧，小包仍然发原始帧。
        /// </summary>
        public bool EnableCompression { get; set; }

        /// <summary>
        /// 压缩阈值，帧体小于该字节数时不尝试压缩，默认 256。小包的 LZ4 头开销会抵消收益。
        /// </summary>
        public int CompressionThresholdBytes { get; set; } = 256;

        /// <summary>
        /// 最低压缩收益百分比，默认 12。压缩后必须比原始帧体小这么多才发压缩帧，
        /// 避免为了几个字节引入解压开销。范围 0 到 99。
        /// </summary>
        public int CompressionMinimumGainPercent { get; set; } = 12;

        /// <summary>
        /// 是否把同一时刻的多条消息合成一个批量帧，默认 false。开启后 <c>NetModule</c> 每拍
        /// 结束前刷出一次，一批只占一个帧头和一次系统调用，压缩也按整批做。
        /// 代价是最多一个主拍的发送延迟。
        /// </summary>
        public bool EnableBatching { get; set; }

        /// <summary>
        /// 单个批量帧的最大负载字节数，默认 1200，接近常见 MTU，避免 UDP 分片。
        /// 超过后立即刷出当前批次。
        /// </summary>
        public int MaxBatchBytes { get; set; } = 1200;

        /// <summary>
        /// 单个批量帧最多包含多少条消息，默认 32。超过后立即刷出当前批次。
        /// </summary>
        public int MaxBatchMessages { get; set; } = 32;

        /// <summary>
        /// 自定义压缩器，默认 null 表示使用 <see cref="NetLz4Compressor"/>。换成别的实现时，
        /// <see cref="INetCompressor.TryDecompress"/> 必须无状态。
        /// </summary>
        public INetCompressor? Compressor { get; set; }

        /// <summary>
        /// 取编码用的压缩器。自定义压缩器直接返回；没有自定义时每次创建一个新的 LZ4 实例，
        /// 让每个通道的编码器独占带哈希表状态的压缩器，避免共享同一份配置对象时多通道并发压缩互相踩踏。
        /// 只有 <see cref="EnableCompression"/> 为 true 的通道会调用，创建属于启动期分配。
        /// </summary>
        /// <returns>可用的压缩器，不为 null。</returns>
        internal INetCompressor ResolveCompressor()
        {
            return Compressor ?? new NetLz4Compressor();
        }

        /// <summary>
        /// 取解码用的压缩器。没有自定义时返回跨通道共享的无状态 LZ4 实例，
        /// 这样即使本端没开压缩，也能接收对端发来的压缩帧。
        /// </summary>
        /// <returns>可用的解压器，不为 null。</returns>
        internal INetCompressor ResolveDecompressor()
        {
            return Compressor ?? SharedDecompressor;
        }

        /// <summary>
        /// 校验范围。通道构造时调用一次，非法值抛参数异常而不是运行期悄悄失效。
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">阈值、收益百分比或批量上限不在允许范围。</exception>
        internal void Validate()
        {
            if (CompressionThresholdBytes < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(CompressionThresholdBytes), "压缩阈值不能为负数。");
            }

            if (CompressionMinimumGainPercent < 0 || CompressionMinimumGainPercent > 99)
            {
                throw new ArgumentOutOfRangeException(nameof(CompressionMinimumGainPercent), "最低压缩收益必须在 0 到 99 之间。");
            }

            if (MaxBatchBytes < 64)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxBatchBytes), "批量帧上限至少 64 字节。");
            }

            if (MaxBatchMessages <= 0 || MaxBatchMessages > ushort.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxBatchMessages), "批量消息条数必须在 1 到 65535 之间。");
            }
        }
    }
}
