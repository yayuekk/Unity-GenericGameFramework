using System;
using System.Buffers.Binary;
using System.Text;

namespace GameFramework.Net
{
    /// <summary>
    /// Protobuf 线格式读取器，位于 Core.Net。按字段标签逐个读取标准 Protobuf 字节，
    /// 字节块和嵌套消息以 <see cref="ReadOnlySpan{T}"/> 切片返回，不复制；字符串才复制一次。
    /// <para>
    /// 层：Core.Net 的编解码原语。读的是标准 Protobuf 线格式，和 Google.Protobuf、Lua
    /// 的 protobuf 库以及服务器端实现互通；框架本身不引用 Protobuf 库。
    /// </para>
    /// <para>
    /// 寿命与分配：ref struct，值类型，不分配；返回的切片指向调用方缓冲，只在原缓冲有效期内有效。
    /// </para>
    /// <para>
    /// 线程：只在创建它的线程上使用，内部没有共享状态。
    /// </para>
    /// </summary>
    public ref struct ProtoReader
    {
        /// <summary>来源缓冲，由调用方持有，本类型只读取不释放。</summary>
        private readonly ReadOnlySpan<byte> _source;

        /// <summary>下一个待读字节的下标。</summary>
        private int _position;

        /// <summary>
        /// 在一段 Protobuf 字节上创建读取器，从下标 0 开始读。
        /// </summary>
        /// <param name="source">来源缓冲，由调用方持有；只在本次解析期间有效。</param>
        public ProtoReader(ReadOnlySpan<byte> source)
        {
            _source = source;
            _position = 0;
        }

        /// <summary>已经读掉的字节数。读取失败后位置不保证回到调用前。</summary>
        public int Position
        {
            get { return _position; }
        }

        /// <summary>还没读的字节数。</summary>
        public int Remaining
        {
            get { return _source.Length - _position; }
        }

        /// <summary>是否已经读到末尾。</summary>
        public bool IsAtEnd
        {
            get { return _position >= _source.Length; }
        }

        /// <summary>
        /// 读一个字段标签。字段号为 0、超过上限、线类型为组或非法时返回 false。
        /// 返回 false 表示数据非法；调用方应把整条消息当作解析失败。
        /// </summary>
        /// <param name="fieldNumber">读到的字段号。</param>
        /// <param name="wireType">读到的线类型。</param>
        /// <returns>读取成功返回 true；数据截断或格式非法返回 false。</returns>
        public bool TryReadTag(out int fieldNumber, out ProtoWireType wireType)
        {
            fieldNumber = 0;
            wireType = ProtoWireType.Varint;
            if (!TryReadVarint(out ulong tag))
            {
                return false;
            }

            int field = (int)(tag >> 3);
            byte type = (byte)(tag & 0x07);
            if (!ProtoWriter.IsValidFieldNumber(field) || type > 5 || type == 3 || type == 4)
            {
                return false;
            }

            fieldNumber = field;
            wireType = (ProtoWireType)type;
            return true;
        }

        /// <summary>
        /// 读一个变长无符号整数。超过 10 字节、第 10 字节溢出或数据截断时返回 false。
        /// </summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadVarint(out ulong value)
        {
            value = 0;
            int shift = 0;
            for (int i = 0; i < 10; i++)
            {
                if (_position >= _source.Length)
                {
                    return false;
                }

                byte current = _source[_position];
                _position++;
                if (shift == 63 && (current & 0x7E) != 0)
                {
                    return false;
                }

                value |= (ulong)(current & 0x7F) << shift;
                if ((current & 0x80) == 0)
                {
                    return true;
                }

                shift += 7;
            }

            return false;
        }

        /// <summary>读一个 int32 值。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadInt32(out int value)
        {
            value = 0;
            if (!TryReadVarint(out ulong raw))
            {
                return false;
            }

            value = unchecked((int)raw);
            return true;
        }

        /// <summary>读一个 int64 值。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadInt64(out long value)
        {
            value = 0;
            if (!TryReadVarint(out ulong raw))
            {
                return false;
            }

            value = unchecked((long)raw);
            return true;
        }

        /// <summary>读一个 uint32 值。超过 32 位时返回 false。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadUInt32(out uint value)
        {
            value = 0;
            if (!TryReadVarint(out ulong raw) || raw > uint.MaxValue)
            {
                return false;
            }

            value = (uint)raw;
            return true;
        }

        /// <summary>读一个 uint64 值。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadUInt64(out ulong value)
        {
            return TryReadVarint(out value);
        }

        /// <summary>读一个 sint32 值，按 zigzag 解码。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadSInt32(out int value)
        {
            value = 0;
            if (!TryReadVarint(out ulong raw) || raw > uint.MaxValue)
            {
                return false;
            }

            uint encoded = (uint)raw;
            value = unchecked((int)(encoded >> 1) ^ -(int)(encoded & 1));
            return true;
        }

        /// <summary>读一个 sint64 值，按 zigzag 解码。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadSInt64(out long value)
        {
            value = 0;
            if (!TryReadVarint(out ulong raw))
            {
                return false;
            }

            value = unchecked((long)(raw >> 1) ^ -(long)(raw & 1));
            return true;
        }

        /// <summary>读一个 bool 值，非 0 为 true。</summary>
        /// <param name="value">读到的值；失败时为 false。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadBool(out bool value)
        {
            value = false;
            if (!TryReadVarint(out ulong raw))
            {
                return false;
            }

            value = raw != 0;
            return true;
        }

        /// <summary>读一个 fixed32 值，固定 4 字节小端。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true；剩余字节不足 4 时返回 false。</returns>
        public bool TryReadFixed32(out uint value)
        {
            value = 0;
            if (Remaining < 4)
            {
                return false;
            }

            value = BinaryPrimitives.ReadUInt32LittleEndian(_source.Slice(_position, 4));
            _position += 4;
            return true;
        }

        /// <summary>读一个 fixed64 值，固定 8 字节小端。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true；剩余字节不足 8 时返回 false。</returns>
        public bool TryReadFixed64(out ulong value)
        {
            value = 0;
            if (Remaining < 8)
            {
                return false;
            }

            value = BinaryPrimitives.ReadUInt64LittleEndian(_source.Slice(_position, 8));
            _position += 8;
            return true;
        }

        /// <summary>读一个 float 值。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadFloat(out float value)
        {
            value = 0f;
            if (!TryReadFixed32(out uint raw))
            {
                return false;
            }

            value = BitConverter.Int32BitsToSingle(unchecked((int)raw));
            return true;
        }

        /// <summary>读一个 double 值。</summary>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadDouble(out double value)
        {
            value = 0d;
            if (!TryReadFixed64(out ulong raw))
            {
                return false;
            }

            value = BitConverter.Int64BitsToDouble(unchecked((long)raw));
            return true;
        }

        /// <summary>
        /// 读一个长度前缀字节块，返回原缓冲上的切片，不复制。长度超过剩余字节时返回 false。
        /// </summary>
        /// <param name="value">读到的切片；失败时为空。只在原缓冲有效期内有效。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadLengthDelimited(out ReadOnlySpan<byte> value)
        {
            value = default;
            if (!TryReadVarint(out ulong length) || length > (ulong)Remaining)
            {
                return false;
            }

            value = _source.Slice(_position, (int)length);
            _position += (int)length;
            return true;
        }

        /// <summary>
        /// 读一个长度前缀字符串。空串返回 <see cref="string.Empty"/>；非法 UTF-8 由
        /// <see cref="Encoding.UTF8"/> 替换，不抛异常。
        /// </summary>
        /// <param name="value">读到的字符串；失败时为 null。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadString(out string? value)
        {
            value = null;
            if (!TryReadLengthDelimited(out ReadOnlySpan<byte> bytes))
            {
                return false;
            }

            value = bytes.Length == 0 ? string.Empty : Encoding.UTF8.GetString(bytes);
            return true;
        }

        /// <summary>
        /// 读一个变长整数字段：先读标签，字段号不匹配或线类型不是 Varint 时返回 false。
        /// </summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadVarintField(int fieldNumber, out ulong value)
        {
            value = 0;
            if (!TryReadTag(out int actualField, out ProtoWireType wireType) ||
                actualField != fieldNumber ||
                wireType != ProtoWireType.Varint)
            {
                return false;
            }

            return TryReadVarint(out value);
        }

        /// <summary>
        /// 读一个 int32 字段：先读标签，字段号不匹配或线类型不是 Varint 时返回 false。
        /// </summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadInt32Field(int fieldNumber, out int value)
        {
            value = 0;
            if (!TryReadVarintField(fieldNumber, out ulong raw))
            {
                return false;
            }

            value = unchecked((int)raw);
            return true;
        }

        /// <summary>读一个 int64 字段，含标签校验。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadInt64Field(int fieldNumber, out long value)
        {
            value = 0;
            if (!TryReadVarintField(fieldNumber, out ulong raw))
            {
                return false;
            }

            value = unchecked((long)raw);
            return true;
        }

        /// <summary>读一个 uint32 字段，含标签校验；超过 32 位返回 false。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadUInt32Field(int fieldNumber, out uint value)
        {
            value = 0;
            if (!TryReadVarintField(fieldNumber, out ulong raw) || raw > uint.MaxValue)
            {
                return false;
            }

            value = (uint)raw;
            return true;
        }

        /// <summary>读一个 uint64 字段，含标签校验。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadUInt64Field(int fieldNumber, out ulong value)
        {
            return TryReadVarintField(fieldNumber, out value);
        }

        /// <summary>读一个 sint32 字段，含标签校验和 zigzag 解码。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadSInt32Field(int fieldNumber, out int value)
        {
            value = 0;
            if (!TryReadVarintField(fieldNumber, out ulong raw) || raw > uint.MaxValue)
            {
                return false;
            }

            uint encoded = (uint)raw;
            value = unchecked((int)(encoded >> 1) ^ -(int)(encoded & 1));
            return true;
        }

        /// <summary>读一个 sint64 字段，含标签校验和 zigzag 解码。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadSInt64Field(int fieldNumber, out long value)
        {
            value = 0;
            if (!TryReadVarintField(fieldNumber, out ulong raw))
            {
                return false;
            }

            value = unchecked((long)(raw >> 1) ^ -(long)(raw & 1));
            return true;
        }

        /// <summary>读一个 bool 字段，含标签校验。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 false。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadBoolField(int fieldNumber, out bool value)
        {
            value = false;
            if (!TryReadVarintField(fieldNumber, out ulong raw))
            {
                return false;
            }

            value = raw != 0;
            return true;
        }

        /// <summary>读一个 fixed32 字段，含标签校验。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadFixed32Field(int fieldNumber, out uint value)
        {
            value = 0;
            if (!TryReadTag(out int actualField, out ProtoWireType wireType) ||
                actualField != fieldNumber ||
                wireType != ProtoWireType.Fixed32)
            {
                return false;
            }

            return TryReadFixed32(out value);
        }

        /// <summary>读一个 fixed64 字段，含标签校验。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadFixed64Field(int fieldNumber, out ulong value)
        {
            value = 0;
            if (!TryReadTag(out int actualField, out ProtoWireType wireType) ||
                actualField != fieldNumber ||
                wireType != ProtoWireType.Fixed64)
            {
                return false;
            }

            return TryReadFixed64(out value);
        }

        /// <summary>读一个 float 字段，含标签校验。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadFloatField(int fieldNumber, out float value)
        {
            value = 0f;
            if (!TryReadFixed32Field(fieldNumber, out uint raw))
            {
                return false;
            }

            value = BitConverter.Int32BitsToSingle(unchecked((int)raw));
            return true;
        }

        /// <summary>读一个 double 字段，含标签校验。</summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadDoubleField(int fieldNumber, out double value)
        {
            value = 0d;
            if (!TryReadFixed64Field(fieldNumber, out ulong raw))
            {
                return false;
            }

            value = BitConverter.Int64BitsToDouble(unchecked((long)raw));
            return true;
        }

        /// <summary>
        /// 读一个字符串字段：先读标签，字段号不匹配或线类型不是 LengthDelimited 时返回 false。
        /// </summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的字符串；失败时为 null。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadStringField(int fieldNumber, out string? value)
        {
            value = null;
            if (!TryReadTag(out int actualField, out ProtoWireType wireType) ||
                actualField != fieldNumber ||
                wireType != ProtoWireType.LengthDelimited)
            {
                return false;
            }

            return TryReadString(out value);
        }

        /// <summary>
        /// 读一个 bytes 或嵌套消息字段：先读标签，字段号不匹配或线类型不是 LengthDelimited 时返回 false。
        /// 返回原缓冲上的切片，不复制。
        /// </summary>
        /// <param name="fieldNumber">期望的字段号。</param>
        /// <param name="value">读到的切片；失败时为空。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadBytesField(int fieldNumber, out ReadOnlySpan<byte> value)
        {
            value = default;
            if (!TryReadTag(out int actualField, out ProtoWireType wireType) ||
                actualField != fieldNumber ||
                wireType != ProtoWireType.LengthDelimited)
            {
                return false;
            }

            return TryReadLengthDelimited(out value);
        }

        /// <summary>
        /// 跳过一个未知字段的值，按线类型消费对应字节数。组类型返回 false。
        /// </summary>
        /// <param name="wireType">当前字段的线类型，来自 <see cref="TryReadTag"/>。</param>
        /// <returns>跳过成功返回 true；数据截断或线类型不受支持返回 false。</returns>
        public bool TrySkipField(ProtoWireType wireType)
        {
            switch (wireType)
            {
                case ProtoWireType.Varint:
                    return TryReadVarint(out _);
                case ProtoWireType.Fixed64:
                    return Skip(8);
                case ProtoWireType.Fixed32:
                    return Skip(4);
                case ProtoWireType.LengthDelimited:
                    return TryReadLengthDelimited(out _);
                default:
                    return false;
            }
        }

        /// <summary>跳过固定字节数，越界返回 false。</summary>
        /// <param name="count">要跳过的字节数。</param>
        /// <returns>剩余字节足够返回 true。</returns>
        private bool Skip(int count)
        {
            if (Remaining < count)
            {
                return false;
            }

            _position += count;
            return true;
        }
    }
}
