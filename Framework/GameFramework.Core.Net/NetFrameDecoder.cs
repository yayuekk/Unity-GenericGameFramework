using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Threading;

namespace GameFramework.Net
{
    /// <summary>
    /// TCP 和 KCP 共用的帧解码器，位于 Core.Net。把任意切分的字节流还原成完整帧，
    /// 处理粘包、半包、扩展头、体长度校验和校验和校验，并在标志位要求时先解压、
    /// 再把批量帧展开成一条条消息交给 <see cref="INetFrameSink"/>。
    /// <para>
    /// 层：Core.Net 的公共处理，TCP 和 KCP 通道各持有一个实例；HTTP 响应也复用它。
    /// 不知道通道和业务，只把完整帧交给接收方。
    /// </para>
    /// <para>
    /// 寿命与分配：累积缓冲和按需使用的解压缓冲从 <see cref="ArrayPool{T}.Shared"/> 借入，
    /// 放不下时扩容，<see cref="Dispose"/> 时归还。普通帧解码不分配；解压缓冲只在第一次
    /// 收到压缩帧时借入，批量和压缩的展开过程也不再分配。
    /// </para>
    /// <para>
    /// 线程：同一个实例不可被多个线程同时调用；每个通道的解析任务在同一个工作线程上串行执行。
    /// 计数属性是 <see cref="long"/>，任意线程可读。
    /// </para>
    /// </summary>
    public sealed class NetFrameDecoder : IDisposable
    {
        /// <summary>累积缓冲，从 <see cref="ArrayPool{T}.Shared"/> 借入，Dispose 时归还。</summary>
        private byte[] _buffer;

        /// <summary>第一个未消费字节的下标。等于 <see cref="_end"/> 时缓冲为空。</summary>
        private int _start;

        /// <summary>累积数据末尾的下标。</summary>
        private int _end;

        /// <summary>单条消息体上限，构造时确定。</summary>
        private readonly int _maxBodyLength;

        /// <summary>单个帧体上限，批量帧的整包负载按它校验，必须大于等于单条消息体上限。</summary>
        private readonly int _maxPayloadLength;

        /// <summary>单帧整帧上限，等于扩展头上限加帧体上限。</summary>
        private readonly int _maxFrameLength;

        /// <summary>累积缓冲的硬上限，超过说明对端连续发送非法长度，按协议错误处理。</summary>
        private readonly int _maxBufferedLength;

        /// <summary>解压器；为 null 表示不接受压缩帧。</summary>
        private readonly INetCompressor? _decompressor;

        /// <summary>解压缓冲，第一次收到压缩帧时从数组池借入，Dispose 时归还。</summary>
        private byte[]? _decompressBuffer;

        /// <summary>收到的压缩帧数，任意线程可读。</summary>
        private long _compressedFrames;

        /// <summary>从批量帧里展开出的消息条数，任意线程可读。</summary>
        private long _batchedMessages;

        /// <summary>是否已经释放。释放后 <see cref="Feed"/> 返回 <see cref="NetDecodeStatus.ProtocolError"/>。</summary>
        private bool _disposed;

        /// <summary>
        /// 创建解码器。构造属于启动期分配，真正的累积缓冲在第一次 <see cref="Feed"/> 时借入。
        /// </summary>
        /// <param name="maxBodyLength">单条消息体上限，必须大于 0，默认 1 MiB。</param>
        /// <param name="initialCapacity">首次借入的累积缓冲大小，必须大于等于 10，默认 16 KiB。</param>
        /// <param name="decompressor">
        /// 解压器，可为 null。为 null 时收到压缩帧按协议错误处理；
        /// 传入实现必须是线程安全的 <see cref="INetCompressor"/>。
        /// </param>
        /// <param name="maxPayloadLength">
        /// 单个帧体上限，0 表示等于 <paramref name="maxBodyLength"/>。开启批量时传批量上限，
        /// 必须大于等于 <paramref name="maxBodyLength"/>。
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">任一数值参数不在允许范围。</exception>
        public NetFrameDecoder(
            int maxBodyLength = NetProtocol.DefaultMaxBodyLength,
            int initialCapacity = NetProtocol.DefaultReceiveBufferSize,
            INetCompressor? decompressor = null,
            int maxPayloadLength = 0)
        {
            if (maxBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBodyLength), "消息体上限必须大于 0。");
            }

            if (initialCapacity < NetProtocol.HeaderLength)
            {
                throw new ArgumentOutOfRangeException(nameof(initialCapacity), "累积缓冲至少要有 10 字节。");
            }

            if (maxPayloadLength < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPayloadLength), "帧体上限不能为负数。");
            }

            _maxBodyLength = maxBodyLength;
            _maxPayloadLength = maxPayloadLength == 0 ? maxBodyLength : Math.Max(maxPayloadLength, maxBodyLength);
            _maxFrameLength = NetProtocol.MaxHeaderLength + _maxPayloadLength;
            _maxBufferedLength = _maxFrameLength + NetProtocol.DefaultReceiveBufferSize;
            _decompressor = decompressor;
            _buffer = ArrayPool<byte>.Shared.Rent(initialCapacity);
        }

        /// <summary>单条消息体上限，构造时确定。</summary>
        public int MaxBodyLength
        {
            get { return _maxBodyLength; }
        }

        /// <summary>单个帧体上限，批量帧的整包负载按它校验。</summary>
        public int MaxPayloadLength
        {
            get { return _maxPayloadLength; }
        }

        /// <summary>是否接受压缩帧。构造时没有传解压器就不接受。</summary>
        public bool AcceptsCompressedFrames
        {
            get { return _decompressor != null; }
        }

        /// <summary>尚未消费的累积字节数，只用于诊断。</summary>
        public int BufferedLength
        {
            get { return _end - _start; }
        }

        /// <summary>已经解出并展开的压缩帧数，任意线程可读。</summary>
        public long CompressedFrames
        {
            get { return Interlocked.Read(ref _compressedFrames); }
        }

        /// <summary>已经从批量帧里展开出的消息条数，任意线程可读。</summary>
        public long BatchedMessages
        {
            get { return Interlocked.Read(ref _batchedMessages); }
        }

        /// <summary>
        /// 喂入一段刚收到的字节并解出所有完整帧。任意切分都可以，解码器自己拼接。
        /// 协议错误时清空累积数据并返回 <see cref="NetDecodeStatus.ProtocolError"/>，调用方应关闭连接。
        /// 一帧校验和错误时丢弃该帧并继续，最后返回 <see cref="NetDecodeStatus.ChecksumError"/>。
        /// 压缩帧解压失败、批量帧格式非法、扩展头没有压缩或批量标志、收到不认识的标志位都按协议错误处理。
        /// </summary>
        /// <param name="data">刚收到的字节，可为空。调用方保留所有权，本方法只读取。</param>
        /// <param name="sink">完整帧接收方，不得为 null。调用方保留所有权。</param>
        /// <returns>本轮的最终解码结果。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="sink"/> 为 null。</exception>
        public NetDecodeStatus Feed(ReadOnlySpan<byte> data, INetFrameSink sink)
        {
            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }

            if (_disposed)
            {
                return NetDecodeStatus.ProtocolError;
            }

            if (data.IsEmpty)
            {
                return NetDecodeStatus.Ok;
            }

            if (!Append(data))
            {
                Reset();
                return NetDecodeStatus.ProtocolError;
            }

            NetDecodeStatus status = NetDecodeStatus.Ok;
            while (true)
            {
                int available = _end - _start;
                if (available < NetProtocol.HeaderLength)
                {
                    break;
                }

                int headerLength = BinaryPrimitives.ReadUInt16LittleEndian(
                    new ReadOnlySpan<byte>(_buffer, _start, NetProtocol.HeaderLength));
                if (headerLength < NetProtocol.HeaderLength || headerLength > NetProtocol.MaxHeaderLength)
                {
                    Reset();
                    return NetDecodeStatus.ProtocolError;
                }

                if (available < headerLength)
                {
                    break;
                }

                int bodyLength = BinaryPrimitives.ReadInt32LittleEndian(
                    new ReadOnlySpan<byte>(_buffer, _start + 4, 4));
                if (bodyLength < 0 || bodyLength > _maxPayloadLength)
                {
                    Reset();
                    return NetDecodeStatus.ProtocolError;
                }

                int frameLength = headerLength + bodyLength;
                if (frameLength < headerLength || frameLength > _maxFrameLength)
                {
                    Reset();
                    return NetDecodeStatus.ProtocolError;
                }

                if (available < frameLength)
                {
                    break;
                }

                ushort messageId = BinaryPrimitives.ReadUInt16LittleEndian(
                    new ReadOnlySpan<byte>(_buffer, _start + 2, 2));
                ushort storedChecksum = BinaryPrimitives.ReadUInt16LittleEndian(
                    new ReadOnlySpan<byte>(_buffer, _start + 8, 2));
                ReadOnlySpan<byte> body = new ReadOnlySpan<byte>(_buffer, _start + headerLength, bodyLength);
                if (messageId == NetProtocol.InvalidMessageId ||
                    NetChecksum.Compute(messageId, body) != storedChecksum)
                {
                    status = NetDecodeStatus.ChecksumError;
                    _start += frameLength;
                    continue;
                }

                NetFrameFlags flags = NetFrameFlags.None;
                int originalLength = 0;
                if (headerLength >= NetProtocol.ExtendedHeaderLength)
                {
                    flags = (NetFrameFlags)_buffer[_start + NetProtocol.FlagsOffset];
                    originalLength = BinaryPrimitives.ReadInt32LittleEndian(
                        new ReadOnlySpan<byte>(_buffer, _start + NetProtocol.OriginalLengthOffset, 4));
                    if (flags == NetFrameFlags.None ||
                        (flags & ~(NetFrameFlags.Compressed | NetFrameFlags.Batched)) != 0 ||
                        originalLength < 0 ||
                        originalLength > _maxPayloadLength)
                    {
                        Reset();
                        return NetDecodeStatus.ProtocolError;
                    }
                }

                bool compressed = (flags & NetFrameFlags.Compressed) != 0;
                bool batched = (flags & NetFrameFlags.Batched) != 0;
                if (!batched && bodyLength > _maxBodyLength)
                {
                    Reset();
                    return NetDecodeStatus.ProtocolError;
                }

                if (batched)
                {
                    if (messageId != NetProtocol.BatchMessageId)
                    {
                        Reset();
                        return NetDecodeStatus.ProtocolError;
                    }
                }
                else if (messageId == NetProtocol.BatchMessageId)
                {
                    Reset();
                    return NetDecodeStatus.ProtocolError;
                }

                if (compressed)
                {
                    if (_decompressor == null || originalLength <= 0)
                    {
                        Reset();
                        return NetDecodeStatus.ProtocolError;
                    }

                    Span<byte> decompressed = EnsureDecompressBuffer(originalLength);
                    if (!_decompressor.TryDecompress(body, decompressed, out int written) || written != originalLength)
                    {
                        Reset();
                        return NetDecodeStatus.ProtocolError;
                    }

                    Interlocked.Increment(ref _compressedFrames);
                    body = decompressed.Slice(0, written);
                }
                else if (batched && originalLength != 0 && originalLength != bodyLength)
                {
                    Reset();
                    return NetDecodeStatus.ProtocolError;
                }

                if (batched)
                {
                    if (!DispatchBatch(body, sink))
                    {
                        Reset();
                        return NetDecodeStatus.ProtocolError;
                    }
                }
                else
                {
                    sink.OnFrame(messageId, body);
                }

                _start += frameLength;
            }

            if (_start == _end)
            {
                _start = 0;
                _end = 0;
            }

            return status;
        }

        /// <summary>丢弃累积数据，保留已经借入的缓冲，供同名连接重新使用。</summary>
        public void Reset()
        {
            _start = 0;
            _end = 0;
        }

        /// <summary>
        /// 释放累积缓冲和解压缓冲并归还给数组池。重复调用是空操作。
        /// 释放后 <see cref="Feed"/> 返回 <see cref="NetDecodeStatus.ProtocolError"/>。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            byte[] buffer = _buffer;
            _buffer = Array.Empty<byte>();
            _start = 0;
            _end = 0;
            ArrayPool<byte>.Shared.Return(buffer);

            byte[]? decompress = _decompressBuffer;
            _decompressBuffer = null;
            if (decompress != null)
            {
                ArrayPool<byte>.Shared.Return(decompress);
            }
        }

        /// <summary>
        /// 展开一个批量帧负载，按顺序把每条消息交给接收方。格式为
        /// 条数(2) + [协议号(2) + 变长长度 + 消息体]...，条数为 0、协议号非法、长度越界
        /// 或尾部有多余字节时返回 false。已经回调过的消息不会撤回。
        /// </summary>
        /// <param name="payload">批量负载，只在本次调用期间有效。</param>
        /// <param name="sink">完整帧接收方，不得为 null。</param>
        /// <returns>整包格式合法返回 true。</returns>
        private bool DispatchBatch(ReadOnlySpan<byte> payload, INetFrameSink sink)
        {
            if (payload.Length < 2)
            {
                return false;
            }

            int count = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(0, 2));
            if (count == 0)
            {
                return false;
            }

            int position = 2;
            for (int i = 0; i < count; i++)
            {
                if (payload.Length - position < 3)
                {
                    return false;
                }

                ushort messageId = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(position, 2));
                position += 2;
                if (messageId == NetProtocol.InvalidMessageId || messageId == NetProtocol.BatchMessageId)
                {
                    return false;
                }

                if (!NetVarint.TryReadUInt32(payload, ref position, out uint length))
                {
                    return false;
                }

                if (length > (uint)_maxBodyLength || length > (uint)(payload.Length - position))
                {
                    return false;
                }

                sink.OnFrame(messageId, payload.Slice(position, (int)length));
                position += (int)length;
                Interlocked.Increment(ref _batchedMessages);
            }

            return position == payload.Length;
        }

        /// <summary>
        /// 取得至少指定长度的解压缓冲，不够时从数组池换更大的。只在第一次压缩帧或
        /// 解压后长度变大时发生，正常解码不分配。
        /// </summary>
        /// <param name="requiredLength">本次解压后的字节数，必须大于 0。</param>
        /// <returns>可写缓冲，长度不小于 <paramref name="requiredLength"/>。</returns>
        private Span<byte> EnsureDecompressBuffer(int requiredLength)
        {
            byte[]? buffer = _decompressBuffer;
            if (buffer != null && buffer.Length >= requiredLength)
            {
                return new Span<byte>(buffer, 0, requiredLength);
            }

            if (buffer != null)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            buffer = ArrayPool<byte>.Shared.Rent(requiredLength);
            _decompressBuffer = buffer;
            return new Span<byte>(buffer, 0, requiredLength);
        }

        /// <summary>
        /// 把新数据追加到累积缓冲末尾。先搬走已消费的前缀，再在需要时扩容；
        /// 超过硬上限说明对端在连续发送非法长度，返回 false。
        /// </summary>
        /// <param name="data">新数据，调用方已确认非空。</param>
        /// <returns>追加成功返回 true；超过硬上限返回 false。</returns>
        private bool Append(ReadOnlySpan<byte> data)
        {
            int count = _end - _start;
            if (_start > 0)
            {
                if (count > 0)
                {
                    Buffer.BlockCopy(_buffer, _start, _buffer, 0, count);
                }

                _start = 0;
                _end = count;
            }

            int needed;
            try
            {
                needed = checked(_end + data.Length);
            }
            catch (OverflowException)
            {
                return false;
            }

            if (needed > _maxBufferedLength)
            {
                return false;
            }

            if (needed > _buffer.Length)
            {
                int size = _buffer.Length;
                while (size < needed)
                {
                    if (size > int.MaxValue / 2)
                    {
                        size = needed;
                        break;
                    }

                    size <<= 1;
                }

                byte[] next = ArrayPool<byte>.Shared.Rent(size);
                Buffer.BlockCopy(_buffer, 0, next, 0, _end);
                ArrayPool<byte>.Shared.Return(_buffer);
                _buffer = next;
            }

            data.CopyTo(new Span<byte>(_buffer, _end, data.Length));
            _end = needed;
            return true;
        }
    }
}
