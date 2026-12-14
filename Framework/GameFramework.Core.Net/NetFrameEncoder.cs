using System;
using System.Buffers;
using System.Threading;

namespace GameFramework.Net
{
    /// <summary>
    /// 帧编码器，位于 Core.Net。把一条消息或一批消息编码成一个完整帧：计算校验和、
    /// 按需压缩帧体、选择 10 字节基础帧头或 16 字节扩展帧头。TCP、KCP、HTTP 三个通道共用。
    /// <para>
    /// 层：Core.Net 的发送优化实现。压缩决策（阈值、收益）、批量帧头和压缩缓冲都在这里，
    /// 通道只负责把写好的帧放进发送队列。
    /// </para>
    /// <para>
    /// 寿命与分配：压缩缓冲在构造时从 <see cref="ArrayPool{T}.Shared"/> 借入，属于启动期长生命，
    /// 通道释放时归还；编码热路径只写调用方提供的 span，不分配。压缩器的哈希表在第一次
    /// 真正压缩时才分配，属于冷路径。
    /// </para>
    /// <para>
    /// 线程：本类型有压缩缓冲和压缩器状态，必须由通道用同一把锁串行调用。
    /// </para>
    /// </summary>
    internal sealed class NetFrameEncoder : IDisposable
    {
        /// <summary>调优配置，通道构造时确定，之后只读。</summary>
        private readonly NetChannelTuning _tuning;

        /// <summary>压缩器；没有开启压缩时为 null。</summary>
        private readonly INetCompressor? _compressor;

        /// <summary>压缩输出缓冲，从数组池借入；没有开启压缩时为空数组。</summary>
        private readonly byte[] _compressBuffer;

        /// <summary>已经发出的压缩帧数，只用于诊断。</summary>
        private long _compressedFrames;

        /// <summary>已经压缩的原始字节数，只用于诊断。</summary>
        private long _compressedSourceBytes;

        /// <summary>是否已经释放。释放后编码返回 false。</summary>
        private bool _disposed;

        /// <summary>
        /// 创建编码器。开启压缩时立刻解析压缩器并借入压缩缓冲，属于启动期分配。
        /// </summary>
        /// <param name="tuning">调优配置，不得为 null，已经通过校验。通道只读。</param>
        /// <param name="maxBodyLength">单条消息体上限，必须大于 0。</param>
        internal NetFrameEncoder(NetChannelTuning tuning, int maxBodyLength)
        {
            _tuning = tuning;
            if (tuning.EnableCompression)
            {
                INetCompressor compressor = tuning.ResolveCompressor();
                _compressor = compressor;
                int size = compressor.MaxCompressedLength(Math.Max(maxBodyLength, tuning.MaxBatchBytes));
                _compressBuffer = ArrayPool<byte>.Shared.Rent(Math.Max(size, 256));
            }
            else
            {
                _compressBuffer = Array.Empty<byte>();
            }
        }

        /// <summary>已经发出的压缩帧数，任意线程可读。</summary>
        internal long CompressedFrames
        {
            get { return Interlocked.Read(ref _compressedFrames); }
        }

        /// <summary>已经压缩的原始字节数，任意线程可读。</summary>
        internal long CompressedSourceBytes
        {
            get { return Interlocked.Read(ref _compressedSourceBytes); }
        }

        /// <summary>
        /// 计算编码后的帧长度上界，调用方按它租发送缓冲。压缩开启且达到阈值时同时考虑压缩路径和
        /// 退回原始帧的路径，取两者较大值；自定义压缩器的上界小于原始长度时也不会租小。
        /// 批量帧按扩展帧头算。
        /// </summary>
        /// <param name="bodyLength">待编码的帧体长度，必须大于等于 0。</param>
        /// <param name="batched">是否要编码成批量帧。</param>
        /// <returns>帧长度上界，包含帧头。</returns>
        internal int MaxEncodedLength(int bodyLength, bool batched = false)
        {
            int headerLength = batched ? NetProtocol.ExtendedHeaderLength : NetProtocol.HeaderLength;
            int plainLength = headerLength + bodyLength;
            if (_compressor != null && bodyLength >= _tuning.CompressionThresholdBytes)
            {
                int compressedLength = NetProtocol.ExtendedHeaderLength + _compressor.MaxCompressedLength(bodyLength);
                return Math.Max(plainLength, compressedLength);
            }

            return plainLength;
        }

        /// <summary>
        /// 编码一条消息。压缩开启且达到阈值、收益达标时写压缩帧；否则写普通 10 字节头帧。
        /// 压缩失败会退化成普通帧，不会丢消息。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权。</param>
        /// <param name="destination">目标缓冲，长度必须至少是 <see cref="MaxEncodedLength(int, bool)"/> 的结果。</param>
        /// <param name="written">实际写出的帧长度；失败时为 0。</param>
        /// <returns>编码成功返回 true；协议号非法、缓冲不足或已经释放返回 false。</returns>
        internal bool TryEncodeMessage(ushort messageId, ReadOnlySpan<byte> body, Span<byte> destination, out int written)
        {
            written = 0;
            if (_disposed || messageId == NetProtocol.InvalidMessageId)
            {
                return false;
            }

            INetCompressor? compressor = _compressor;
            if (compressor != null &&
                body.Length >= _tuning.CompressionThresholdBytes &&
                TryCompressBody(body, compressor, out int compressedLength))
            {
                if (NetFrameWriter.TryWriteExtended(
                        destination,
                        messageId,
                        NetFrameFlags.Compressed,
                        body.Length,
                        new ReadOnlySpan<byte>(_compressBuffer, 0, compressedLength)))
                {
                    written = NetProtocol.ExtendedHeaderLength + compressedLength;
                    Interlocked.Increment(ref _compressedFrames);
                    Interlocked.Add(ref _compressedSourceBytes, body.Length);
                    return true;
                }
            }

            if (!NetFrameWriter.TryWrite(destination, messageId, body))
            {
                return false;
            }

            written = NetProtocol.HeaderLength + body.Length;
            return true;
        }

        /// <summary>
        /// 编码一个批量帧。压缩开启且整批达到阈值、收益达标时写「压缩 + 批量」帧；
        /// 否则写 16 字节扩展头的普通批量帧。
        /// </summary>
        /// <param name="payload">以条数开头的批量负载，来自 <see cref="NetBatchWriter.Finish"/>。</param>
        /// <param name="destination">目标缓冲，长度必须至少是 <see cref="MaxEncodedLength(int, bool)"/> 的结果。</param>
        /// <param name="written">实际写出的帧长度；失败时为 0。</param>
        /// <returns>编码成功返回 true；缓冲不足或已经释放返回 false。</returns>
        internal bool TryEncodeBatch(ReadOnlySpan<byte> payload, Span<byte> destination, out int written)
        {
            written = 0;
            if (_disposed || payload.IsEmpty)
            {
                return false;
            }

            INetCompressor? compressor = _compressor;
            if (compressor != null &&
                payload.Length >= _tuning.CompressionThresholdBytes &&
                TryCompressBody(payload, compressor, out int compressedLength))
            {
                if (NetFrameWriter.TryWriteExtended(
                        destination,
                        NetProtocol.BatchMessageId,
                        NetFrameFlags.Batched | NetFrameFlags.Compressed,
                        payload.Length,
                        new ReadOnlySpan<byte>(_compressBuffer, 0, compressedLength)))
                {
                    written = NetProtocol.ExtendedHeaderLength + compressedLength;
                    Interlocked.Increment(ref _compressedFrames);
                    Interlocked.Add(ref _compressedSourceBytes, payload.Length);
                    return true;
                }
            }

            if (!NetFrameWriter.TryWriteExtended(
                    destination,
                    NetProtocol.BatchMessageId,
                    NetFrameFlags.Batched,
                    payload.Length,
                    payload))
            {
                return false;
            }

            written = NetProtocol.ExtendedHeaderLength + payload.Length;
            return true;
        }

        /// <summary>
        /// 擦除压缩缓冲并归还数组池。重复调用是空操作。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_compressBuffer.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(_compressBuffer);
            }
        }

        /// <summary>
        /// 压缩一段帧体并判断收益是否达标。压缩器返回 false、压不小或收益低于配置下限时返回 false。
        /// </summary>
        /// <param name="body">待压缩帧体，调用方保留所有权。</param>
        /// <param name="compressor">压缩器，不得为 null。</param>
        /// <param name="compressedLength">压缩后的字节数；失败时为 0。</param>
        /// <returns>值得发压缩帧返回 true。</returns>
        private bool TryCompressBody(ReadOnlySpan<byte> body, INetCompressor compressor, out int compressedLength)
        {
            compressedLength = 0;
            if (!compressor.TryCompress(body, _compressBuffer, out int written) ||
                written <= 0 ||
                written >= body.Length)
            {
                return false;
            }

            int gainPercent = (int)(((long)(body.Length - written) * 100L) / body.Length);
            if (gainPercent < _tuning.CompressionMinimumGainPercent)
            {
                return false;
            }

            compressedLength = written;
            return true;
        }
    }
}
