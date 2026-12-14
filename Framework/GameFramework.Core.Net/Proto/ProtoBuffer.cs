using System;
using System.Buffers;
using System.Text;

namespace GameFramework.Net
{
    /// <summary>
    /// 可增长的 Protobuf 写入缓冲，位于 Core.Net。从 <see cref="ArrayPool{T}.Shared"/> 借入数组，
    /// 按需扩容，写完后把 <see cref="WrittenSpan"/> 交给网络发送路径；不限制单条消息长度，
    /// 上限由通道的 <c>MaxBodyLength</c> 决定。
    /// <para>
    /// 层：Core.Net 的编解码原语。实现 <see cref="IBufferWriter{T}"/> 是为了让 Google.Protobuf
    /// 一类库也能直接写进池化缓冲；框架自身只把它当 Protobuf 字节容器。
    /// </para>
    /// <para>
    /// 寿命与分配：对象由调用方用 <c>new</c> 创建，数组在构造时从 <see cref="ArrayPool{T}.Shared"/>
    /// 借入，扩容时换更大的数组并归还旧的，<see cref="Dispose"/> 时清空已用区间并归还。
    /// 属于池化复用；复用前必须 <see cref="Reset"/>，长度归零后旧数据不会被读出。
    /// </para>
    /// <para>
    /// 线程：同一个实例不可被多个线程同时写入；写完交给发送路径后不要再改。
    /// </para>
    /// </summary>
    public sealed class ProtoBuffer : IBufferWriter<byte>, IDisposable
    {
        /// <summary>默认初始容量，256 字节。</summary>
        private const int MinimumCapacity = 256;

        /// <summary>字节数组，从 <see cref="ArrayPool{T}.Shared"/> 借入，Dispose 时归还。</summary>
        private byte[] _buffer;

        /// <summary>已经写出的字节数，也是 <see cref="WrittenSpan"/> 的长度。</summary>
        private int _length;

        /// <summary>是否已经释放。释放后写入和读写属性抛 <see cref="ObjectDisposedException"/>。</summary>
        private bool _disposed;

        /// <summary>
        /// 创建一个初始容量 256 字节的缓冲，数组在构造时从数组池借入，属于池化复用。
        /// </summary>
        public ProtoBuffer()
            : this(MinimumCapacity)
        {
        }

        /// <summary>
        /// 创建指定初始容量的缓冲。数组在构造时从数组池借入，属于池化复用。
        /// </summary>
        /// <param name="initialCapacity">初始容量，必须大于 0；实际借入的数组可能更大。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="initialCapacity"/> 小于等于 0。</exception>
        public ProtoBuffer(int initialCapacity)
        {
            if (initialCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(initialCapacity), "初始容量必须大于 0。");
            }

            _buffer = ArrayPool<byte>.Shared.Rent(initialCapacity);
            _length = 0;
        }

        /// <summary>已经写出的字节数。</summary>
        public int Length
        {
            get { return _length; }
        }

        /// <summary>当前数组容量，扩容后变大，只在诊断时使用。</summary>
        public int Capacity
        {
            get { return _buffer.Length; }
        }

        /// <summary>已经写出的字节视图，只在写完成、交给下一层之前有效。</summary>
        public ReadOnlySpan<byte> WrittenSpan
        {
            get
            {
                ThrowIfDisposed();
                return new ReadOnlySpan<byte>(_buffer, 0, _length);
            }
        }

        /// <summary>已经写出的字节内存视图，供异步发送使用；只在下一轮写入前有效。</summary>
        public ReadOnlyMemory<byte> WrittenMemory
        {
            get
            {
                ThrowIfDisposed();
                return new ReadOnlyMemory<byte>(_buffer, 0, _length);
            }
        }

        /// <summary>
        /// 返回一段可写内存，至少 <paramref name="sizeHint"/> 字节。实现 <see cref="IBufferWriter{T}"/>。
        /// 写入后必须调用 <see cref="Advance"/> 提交，否则长度不变。
        /// </summary>
        /// <param name="sizeHint">本次至少写入的字节数；0 表示任意可用空间。</param>
        /// <returns>可写内存，位于当前已写内容之后。</returns>
        /// <exception cref="ObjectDisposedException">缓冲已经释放。</exception>
        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            ThrowIfDisposed();
            int hint = sizeHint <= 0 ? 1 : sizeHint;
            EnsureCapacity(checked(_length + hint));
            return new Memory<byte>(_buffer, _length, _buffer.Length - _length);
        }

        /// <summary>
        /// 返回一段可写 span，至少 <paramref name="sizeHint"/> 字节。实现 <see cref="IBufferWriter{T}"/>。
        /// 写入后必须调用 <see cref="Advance"/> 提交。
        /// </summary>
        /// <param name="sizeHint">本次至少写入的字节数；0 表示任意可用空间。</param>
        /// <returns>可写 span，位于当前已写内容之后。</returns>
        /// <exception cref="ObjectDisposedException">缓冲已经释放。</exception>
        public Span<byte> GetSpan(int sizeHint = 0)
        {
            ThrowIfDisposed();
            int hint = sizeHint <= 0 ? 1 : sizeHint;
            EnsureCapacity(checked(_length + hint));
            return new Span<byte>(_buffer, _length, _buffer.Length - _length);
        }

        /// <summary>
        /// 提交通过 <see cref="GetSpan"/> 或 <see cref="GetMemory"/> 写入的字节数，长度前移。
        /// </summary>
        /// <param name="count">本次写入的字节数，必须大于等于 0 且不超过可用空间。</param>
        /// <exception cref="ObjectDisposedException">缓冲已经释放。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> 越界。</exception>
        public void Advance(int count)
        {
            ThrowIfDisposed();
            if (count < 0 || count > _buffer.Length - _length)
            {
                throw new ArgumentOutOfRangeException(nameof(count), "提交的字节数超过可用空间。");
            }

            _length += count;
        }

        /// <summary>
        /// 把长度归零，保留已经借入的数组供下一条消息复用。旧数据仍在数组里，但长度归零后
        /// 不会通过 <see cref="WrittenSpan"/> 暴露；需要彻底擦除时调用 <see cref="ClearUsedRange"/>。
        /// </summary>
        public void Reset()
        {
            ThrowIfDisposed();
            _length = 0;
        }

        /// <summary>
        /// 把已写区间清零。池化缓冲交给不受信任的下一层或要长时间持有时使用，正常发送路径不需要。
        /// </summary>
        public void ClearUsedRange()
        {
            ThrowIfDisposed();
            if (_length > 0)
            {
                Array.Clear(_buffer, 0, _length);
            }
        }

        /// <summary>
        /// 写一个字段标签。
        /// </summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="wireType">线类型，只支持 Varint、Fixed64、LengthDelimited 和 Fixed32。</param>
        /// <exception cref="ArgumentOutOfRangeException">字段号或线类型非法。</exception>
        /// <exception cref="ObjectDisposedException">缓冲已经释放。</exception>
        public void WriteTag(int fieldNumber, ProtoWireType wireType)
        {
            int tagSize = ProtoWriter.GetTagSize(fieldNumber);
            if (tagSize == 0 || !ProtoWriter.IsSupportedWireType(wireType))
            {
                throw new ArgumentOutOfRangeException(nameof(fieldNumber), "字段号必须在 1 到 536870911 之间，线类型必须是 Varint、Fixed64、LengthDelimited 或 Fixed32。");
            }

            ProtoWriter writer = BeginWrite(tagSize);
            if (!writer.TryWriteTag(fieldNumber, wireType))
            {
                throw new InvalidOperationException("Protobuf 标签写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 int32 字段，含标签。负数占 10 字节，想省空间用 <see cref="WriteSInt32"/>。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteInt32(int fieldNumber, int value)
        {
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize(unchecked((ulong)(long)value));
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteInt32(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf int32 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 int64 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteInt64(int fieldNumber, long value)
        {
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize(unchecked((ulong)value));
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteInt64(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf int64 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 uint32 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteUInt32(int fieldNumber, uint value)
        {
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize(value);
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteUInt32(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf uint32 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 uint64 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteUInt64(int fieldNumber, ulong value)
        {
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize(value);
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteUInt64(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf uint64 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 sint32 字段，含标签，使用 zigzag 编码。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteSInt32(int fieldNumber, int value)
        {
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize(ProtoWriter.ZigZagEncode(value));
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteSInt32(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf sint32 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 sint64 字段，含标签，使用 zigzag 编码。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteSInt64(int fieldNumber, long value)
        {
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize(ProtoWriter.ZigZagEncode(value));
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteSInt64(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf sint64 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 bool 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteBool(int fieldNumber, bool value)
        {
            int size = RequireTagSize(fieldNumber) + 1;
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteBool(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf bool 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 fixed32 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteFixed32(int fieldNumber, uint value)
        {
            int size = RequireTagSize(fieldNumber) + 4;
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteFixed32(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf fixed32 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 fixed64 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteFixed64(int fieldNumber, ulong value)
        {
            int size = RequireTagSize(fieldNumber) + 8;
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteFixed64(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf fixed64 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 float 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteFloat(int fieldNumber, float value)
        {
            int size = RequireTagSize(fieldNumber) + 4;
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteFloat(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf float 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>写一个 double 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        public void WriteDouble(int fieldNumber, double value)
        {
            int size = RequireTagSize(fieldNumber) + 8;
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteDouble(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf double 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>
        /// 写一个 string 字段，含标签。null 按空字符串写。
        /// </summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字符串，可为 null。调用方保留所有权。</param>
        public void WriteString(int fieldNumber, string? value)
        {
            string text = value ?? string.Empty;
            int byteCount = Encoding.UTF8.GetByteCount(text);
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize((ulong)byteCount) + byteCount;
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteString(fieldNumber, text))
            {
                throw new InvalidOperationException("Protobuf string 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>
        /// 写一个 bytes 字段，含标签。内容被复制进本缓冲，调用返回后调用方可以释放自己的缓冲。
        /// </summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字节内容，可为空。调用方保留所有权。</param>
        public void WriteBytes(int fieldNumber, ReadOnlySpan<byte> value)
        {
            int size = RequireTagSize(fieldNumber) + ProtoWriter.GetVarintSize((ulong)value.Length) + value.Length;
            ProtoWriter writer = BeginWrite(size);
            if (!writer.TryWriteBytes(fieldNumber, value))
            {
                throw new InvalidOperationException("Protobuf bytes 写入失败。");
            }

            Commit(ref writer);
        }

        /// <summary>
        /// 写一个嵌套消息字段，含标签。内容被复制进本缓冲，调用返回后调用方可以释放自己的缓冲。
        /// </summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="message">已经编码好的嵌套消息体，可为空。</param>
        public void WriteMessage(int fieldNumber, ReadOnlySpan<byte> message)
        {
            WriteBytes(fieldNumber, message);
        }

        /// <summary>
        /// 追加一段已经编码好的 Protobuf 字节，不加标签也不加长度前缀。
        /// 用于把 Google.Protobuf 生成的整条消息体放进缓冲。
        /// </summary>
        /// <param name="value">已经编码好的字节，可为空。调用方保留所有权。</param>
        public void WriteRaw(ReadOnlySpan<byte> value)
        {
            ThrowIfDisposed();
            if (value.IsEmpty)
            {
                return;
            }

            EnsureCapacity(checked(_length + value.Length));
            value.CopyTo(new Span<byte>(_buffer, _length, value.Length));
            _length += value.Length;
        }

        /// <summary>
        /// 清空已用区间并把数组归还给数组池。重复调用是空操作；释放后写入抛 <see cref="ObjectDisposedException"/>。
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
            if (_length > 0)
            {
                Array.Clear(buffer, 0, _length);
            }

            _length = 0;
            if (buffer.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        /// <summary>校验字段号并返回标签长度，字段号非法时抛参数异常。</summary>
        /// <param name="fieldNumber">字段号。</param>
        /// <returns>标签字节数，大于 0。</returns>
        /// <exception cref="ArgumentOutOfRangeException">字段号不在 1 到 536870911 之间。</exception>
        private static int RequireTagSize(int fieldNumber)
        {
            int size = ProtoWriter.GetTagSize(fieldNumber);
            if (size == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(fieldNumber), "字段号必须在 1 到 536870911 之间。");
            }

            return size;
        }

        /// <summary>确保剩余空间足够，返回从当前末尾开始的写入器。空间已经预留，TryWrite 不会因空间失败。</summary>
        /// <param name="requiredSize">本次至少需要的连续字节数。</param>
        /// <returns>指向当前末尾的写入器。</returns>
        private ProtoWriter BeginWrite(int requiredSize)
        {
            ThrowIfDisposed();
            EnsureCapacity(checked(_length + requiredSize));
            return new ProtoWriter(new Span<byte>(_buffer, _length, _buffer.Length - _length));
        }

        /// <summary>把写入器已经写出的字节数计入长度。</summary>
        /// <param name="writer">刚完成写入的写入器，由调用方在栈上持有。</param>
        private void Commit(ref ProtoWriter writer)
        {
            _length += writer.Position;
        }

        /// <summary>在需要时扩容，容量翻倍直到够用；旧数组归还给数组池。</summary>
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

        /// <summary>已经释放时抛异常，避免在归还后继续写入。</summary>
        /// <exception cref="ObjectDisposedException">缓冲已经释放。</exception>
        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ProtoBuffer));
            }
        }
    }
}
