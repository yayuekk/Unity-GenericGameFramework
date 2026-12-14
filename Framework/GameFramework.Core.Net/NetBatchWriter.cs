using System;
using System.Buffers;
using System.Buffers.Binary;

namespace GameFramework.Net
{
    /// <summary>
    /// 批量帧负载构造器，位于 Core.Net。把同一时刻要发的多条消息按
    /// 「条数(2) + [协议号(2) + 变长长度 + 消息体]...」的格式攒进一个池化缓冲，
    /// 攒满或主拍结束时交给通道编码成一个帧。
    /// <para>
    /// 层：Core.Net 的发送优化实现，由 <see cref="NetChannelBase"/> 在开启批量时持有。
    /// 上层仍然一次一条调用 <c>Send</c>，不需要知道批量格式。
    /// </para>
    /// <para>
    /// 寿命与分配：负载数组在构造时从 <see cref="ArrayPool{T}.Shared"/> 借入，
    /// 超出上限时换更大的数组并归还旧的；<see cref="Reset"/> 只清长度和计数并擦除已用区间，
    /// 下一条消息不会读到上一批的内容。通道释放时归还数组。
    /// </para>
    /// <para>
    /// 线程：本类型不加锁，由 <see cref="NetChannelBase"/> 的发送锁串行化。
    /// </para>
    /// </summary>
    internal sealed class NetBatchWriter : IDisposable
    {
        /// <summary>负载开头的条数占用的字节数，小端 ushort。</summary>
        private const int CountFieldLength = 2;

        /// <summary>单批负载的硬上限，含条数和每条的消息头。</summary>
        private readonly int _maxBytes;

        /// <summary>负载数组，从数组池借入，Dispose 时归还。</summary>
        private byte[] _buffer;

        /// <summary>已经写出的负载字节数，至少是 2（条数字段）。</summary>
        private int _length;

        /// <summary>本批已经攒下的消息条数。</summary>
        private int _count;

        /// <summary>是否已经释放。释放后写入返回 false。</summary>
        private bool _disposed;

        /// <summary>
        /// 创建构造器并按上限借入负载数组。构造属于启动期分配。
        /// </summary>
        /// <param name="maxBytes">单批负载上限，必须大于 66，由调优配置保证。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> 太小。</exception>
        internal NetBatchWriter(int maxBytes)
        {
            if (maxBytes <= CountFieldLength + 4)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes), "批量负载上限太小。");
            }

            _maxBytes = maxBytes;
            _buffer = ArrayPool<byte>.Shared.Rent(maxBytes);
            Reset();
        }

        /// <summary>本批已经攒下的消息条数。</summary>
        internal int Count
        {
            get { return _count; }
        }

        /// <summary>本批已经写出的负载字节数，含开头的条数字段。</summary>
        internal int PayloadLength
        {
            get { return _length; }
        }

        /// <summary>本批还没有任何消息。</summary>
        internal bool IsEmpty
        {
            get { return _count == 0; }
        }

        /// <summary>
        /// 尝试追加一条消息。消息头加消息体超过剩余空间、条数达到 65535 或已经释放时返回 false，
        /// 调用方应先刷出当前批次再重试；方法不会写入半条消息。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0；由调用方提前校验。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>追加成功返回 true。</returns>
        internal bool TryAppend(ushort messageId, ReadOnlySpan<byte> body)
        {
            if (_disposed || _count >= ushort.MaxValue)
            {
                return false;
            }

            int required = 2 + NetVarint.GetSize((uint)body.Length) + body.Length;
            if (_length + required > _maxBytes)
            {
                return false;
            }

            EnsureCapacity(_length + required);
            int position = _length;
            BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(_buffer, position, 2), messageId);
            position += 2;
            if (!NetVarint.TryWriteUInt32(_buffer, ref position, (uint)body.Length))
            {
                return false;
            }

            body.CopyTo(new Span<byte>(_buffer, position, body.Length));
            position += body.Length;
            _length = position;
            _count++;
            return true;
        }

        /// <summary>
        /// 结束本批：把消息条数写到负载开头，返回可直接编码成帧的负载切片。
        /// 返回的切片指向内部数组，只在下一次 <see cref="Reset"/> 之前有效。
        /// </summary>
        /// <returns>以条数开头的完整负载。</returns>
        internal ReadOnlySpan<byte> Finish()
        {
            BinaryPrimitives.WriteUInt16LittleEndian(_buffer, (ushort)_count);
            return new ReadOnlySpan<byte>(_buffer, 0, _length);
        }

        /// <summary>
        /// 清空本批：条数和长度归零，并擦除上一批写过的消息区，避免旧消息被带到下一批。
        /// 刷出后立即调用。
        /// </summary>
        internal void Reset()
        {
            if (_length > CountFieldLength)
            {
                Array.Clear(_buffer, CountFieldLength, _length - CountFieldLength);
            }

            _length = CountFieldLength;
            _count = 0;
            _buffer[0] = 0;
            _buffer[1] = 0;
        }

        /// <summary>
        /// 擦除并归还负载数组。重复调用是空操作，之后 <see cref="TryAppend"/> 返回 false。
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
            _length = 0;
            _count = 0;
            if (buffer.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>确保容量足够，不够时按 2 的幂扩容并从数组池借新数组。</summary>
        /// <param name="required">本次至少需要的总容量。</param>
        private void EnsureCapacity(int required)
        {
            if (required <= _buffer.Length)
            {
                return;
            }

            int size = _buffer.Length;
            while (size < required)
            {
                if (size > int.MaxValue / 2)
                {
                    size = required;
                    break;
                }

                size <<= 1;
            }

            byte[] next = ArrayPool<byte>.Shared.Rent(size);
            if (_length > 0)
            {
                Buffer.BlockCopy(_buffer, 0, next, 0, _length);
            }

            byte[] previous = _buffer;
            _buffer = next;
            if (previous.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(previous);
            }
        }
    }
}
