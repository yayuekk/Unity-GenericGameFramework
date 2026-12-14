using System;
using System.Buffers.Binary;
using System.Text;

namespace GameFramework.Net
{
    /// <summary>
    /// Protobuf 线格式写入器，位于 Core.Net。把字段号和值写成标准 Protobuf 字节，
    /// 只写入调用方提供的 <see cref="Span{T}"/>；空间不够时返回 false，不留下半条字段。
    /// <para>
    /// 层：Core.Net 的编解码原语。写出的字节是标准 Protobuf 线格式，和 Google.Protobuf
    /// 生成的类型、Lua 的 protobuf 库以及服务器端 Protobuf 实现互通；框架本身不引用 Protobuf 库。
    /// </para>
    /// <para>
    /// 寿命与分配：ref struct，值类型，不分配；在调用方栈上创建，用完即丢弃。
    /// 需要可增长缓冲时用 <see cref="ProtoBuffer"/>。
    /// </para>
    /// <para>
    /// 线程：只在创建它的线程上使用，内部没有共享状态。
    /// </para>
    /// </summary>
    public ref struct ProtoWriter
    {
        /// <summary>目标缓冲，由调用方持有，本类型只写入不释放。</summary>
        private readonly Span<byte> _destination;

        /// <summary>下一个可写字节的下标，等于已经写出的字节数。</summary>
        private int _position;

        /// <summary>
        /// 在给定缓冲上创建写入器，从下标 0 开始写。
        /// </summary>
        /// <param name="destination">目标缓冲，由调用方持有；本类型只读取它的长度并写入前若干字节。</param>
        public ProtoWriter(Span<byte> destination)
        {
            _destination = destination;
            _position = 0;
        }

        /// <summary>已经写出的字节数。</summary>
        public int Position
        {
            get { return _position; }
        }

        /// <summary>还能写的字节数。</summary>
        public int Remaining
        {
            get { return _destination.Length - _position; }
        }

        /// <summary>已经写出的字节视图，只在写入器生命周期内有效。</summary>
        public Span<byte> WrittenSpan
        {
            get { return _destination.Slice(0, _position); }
        }

        /// <summary>
        /// 计算变长整数编码后的字节数，最多 10 字节。
        /// </summary>
        /// <param name="value">要编码的无符号值。</param>
        /// <returns>1 到 10 之间的字节数。</returns>
        public static int GetVarintSize(ulong value)
        {
            int size = 1;
            while (value >= 0x80)
            {
                value >>= 7;
                size++;
            }

            return size;
        }

        /// <summary>
        /// 计算字段标签的字节数。字段号非法时返回 0。
        /// </summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <returns>标签字节数；字段号非法时返回 0。</returns>
        public static int GetTagSize(int fieldNumber)
        {
            if (!IsValidFieldNumber(fieldNumber))
            {
                return 0;
            }

            return GetVarintSize((ulong)(uint)fieldNumber << 3);
        }

        /// <summary>
        /// 把 32 位有符号数编码成 Protobuf sint32 的 zigzag 形式。
        /// </summary>
        /// <param name="value">原始值。</param>
        /// <returns>zigzag 编码后的无符号值。</returns>
        public static uint ZigZagEncode(int value)
        {
            return unchecked((uint)((value << 1) ^ (value >> 31)));
        }

        /// <summary>
        /// 把 64 位有符号数编码成 Protobuf sint64 的 zigzag 形式。
        /// </summary>
        /// <param name="value">原始值。</param>
        /// <returns>zigzag 编码后的无符号值。</returns>
        public static ulong ZigZagEncode(long value)
        {
            return unchecked((ulong)((value << 1) ^ (value >> 63)));
        }

        /// <summary>
        /// 写一个字段标签。字段号非法或线类型不受支持时返回 false。
        /// </summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="wireType">线格式类型，只支持 Varint、Fixed64、LengthDelimited 和 Fixed32。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteTag(int fieldNumber, ProtoWireType wireType)
        {
            if (!IsValidFieldNumber(fieldNumber) || !IsSupportedWireType(wireType))
            {
                return false;
            }

            return TryWriteVarint(((ulong)(uint)fieldNumber << 3) | (byte)wireType);
        }

        /// <summary>
        /// 写一个变长无符号整数。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteVarint(ulong value)
        {
            int size = GetVarintSize(value);
            if (Remaining < size)
            {
                return false;
            }

            Span<byte> target = _destination.Slice(_position, size);
            int index = 0;
            while (value >= 0x80)
            {
                target[index] = (byte)((value & 0x7F) | 0x80);
                value >>= 7;
                index++;
            }

            target[index] = (byte)value;
            _position += size;
            return true;
        }

        /// <summary>
        /// 写一个 int32 值。负数按 Protobuf 规则写成 10 字节。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteInt32(int value)
        {
            return TryWriteVarint(unchecked((ulong)(long)value));
        }

        /// <summary>
        /// 写一个 int64 值。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteInt64(long value)
        {
            return TryWriteVarint(unchecked((ulong)value));
        }

        /// <summary>
        /// 写一个 uint32 值。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteUInt32(uint value)
        {
            return TryWriteVarint(value);
        }

        /// <summary>
        /// 写一个 uint64 值。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteUInt64(ulong value)
        {
            return TryWriteVarint(value);
        }

        /// <summary>
        /// 写一个 sint32 值，使用 zigzag 编码，负数只占 1 到 5 字节。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteSInt32(int value)
        {
            return TryWriteVarint(ZigZagEncode(value));
        }

        /// <summary>
        /// 写一个 sint64 值，使用 zigzag 编码。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteSInt64(long value)
        {
            return TryWriteVarint(ZigZagEncode(value));
        }

        /// <summary>
        /// 写一个 bool 值，true 编码为 1。
        /// </summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteBool(bool value)
        {
            return TryWriteVarint(value ? 1UL : 0UL);
        }

        /// <summary>写一个 fixed32 值，固定 4 字节小端。</summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteFixed32(uint value)
        {
            if (Remaining < 4)
            {
                return false;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(_destination.Slice(_position, 4), value);
            _position += 4;
            return true;
        }

        /// <summary>写一个 fixed64 值，固定 8 字节小端。</summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteFixed64(ulong value)
        {
            if (Remaining < 8)
            {
                return false;
            }

            BinaryPrimitives.WriteUInt64LittleEndian(_destination.Slice(_position, 8), value);
            _position += 8;
            return true;
        }

        /// <summary>写一个 float 值，按 IEEE 754 的 4 字节小端写。</summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteFloat(float value)
        {
            return TryWriteFixed32(unchecked((uint)BitConverter.SingleToInt32Bits(value)));
        }

        /// <summary>写一个 double 值，按 IEEE 754 的 8 字节小端写。</summary>
        /// <param name="value">要写的值。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteDouble(double value)
        {
            return TryWriteFixed64(unchecked((ulong)BitConverter.DoubleToInt64Bits(value)));
        }

        /// <summary>
        /// 写一个长度前缀字节块，不含字段标签；用于 packed 重复字段或调用方自己写标签的场景。
        /// </summary>
        /// <param name="value">字节内容，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteLengthDelimited(ReadOnlySpan<byte> value)
        {
            int prefixSize = GetVarintSize((ulong)value.Length);
            if (Remaining < prefixSize + value.Length)
            {
                return false;
            }

            if (!TryWriteVarint((ulong)value.Length))
            {
                return false;
            }

            value.CopyTo(_destination.Slice(_position, value.Length));
            _position += value.Length;
            return true;
        }

        /// <summary>
        /// 写一个长度前缀字符串，不含字段标签。null 按空字符串写。
        /// </summary>
        /// <param name="value">字符串，可为 null。调用方保留所有权，本方法只读取。</param>
        /// <returns>写入成功返回 true；空间不足返回 false。</returns>
        public bool TryWriteString(string? value)
        {
            string text = value ?? string.Empty;
            int byteCount = Encoding.UTF8.GetByteCount(text);
            if (Remaining < GetVarintSize((ulong)byteCount) + byteCount)
            {
                return false;
            }

            if (!TryWriteVarint((ulong)byteCount))
            {
                return false;
            }

            Encoding.UTF8.GetBytes(text, _destination.Slice(_position, byteCount));
            _position += byteCount;
            return true;
        }

        /// <summary>写一个 int32 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteInt32(int fieldNumber, int value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Varint) && TryWriteInt32(value);
        }

        /// <summary>写一个 int64 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteInt64(int fieldNumber, long value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Varint) && TryWriteInt64(value);
        }

        /// <summary>写一个 uint32 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteUInt32(int fieldNumber, uint value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Varint) && TryWriteUInt32(value);
        }

        /// <summary>写一个 uint64 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteUInt64(int fieldNumber, ulong value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Varint) && TryWriteUInt64(value);
        }

        /// <summary>写一个 sint32 字段，含标签，使用 zigzag 编码。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteSInt32(int fieldNumber, int value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Varint) && TryWriteSInt32(value);
        }

        /// <summary>写一个 sint64 字段，含标签，使用 zigzag 编码。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteSInt64(int fieldNumber, long value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Varint) && TryWriteSInt64(value);
        }

        /// <summary>写一个 bool 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteBool(int fieldNumber, bool value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Varint) && TryWriteBool(value);
        }

        /// <summary>写一个 fixed32 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteFixed32(int fieldNumber, uint value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Fixed32) && TryWriteFixed32(value);
        }

        /// <summary>写一个 fixed64 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteFixed64(int fieldNumber, ulong value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Fixed64) && TryWriteFixed64(value);
        }

        /// <summary>写一个 float 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteFloat(int fieldNumber, float value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Fixed32) && TryWriteFloat(value);
        }

        /// <summary>写一个 double 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字段值。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteDouble(int fieldNumber, double value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.Fixed64) && TryWriteDouble(value);
        }

        /// <summary>写一个 string 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字符串，可为 null，按空字符串写。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteString(int fieldNumber, string? value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.LengthDelimited) && TryWriteString(value);
        }

        /// <summary>写一个 bytes 字段，含标签。</summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="value">字节内容，可为空。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteBytes(int fieldNumber, ReadOnlySpan<byte> value)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.LengthDelimited) && TryWriteLengthDelimited(value);
        }

        /// <summary>
        /// 写一个嵌套消息字段，含标签。字节必须已经是编码好的消息体，本方法不再递归解释。
        /// </summary>
        /// <param name="fieldNumber">字段号，1 到 536870911。</param>
        /// <param name="message">已经编码好的嵌套消息体，可为空。</param>
        /// <returns>写入成功返回 true；参数非法或空间不足返回 false。</returns>
        public bool TryWriteMessage(int fieldNumber, ReadOnlySpan<byte> message)
        {
            return TryWriteTag(fieldNumber, ProtoWireType.LengthDelimited) && TryWriteLengthDelimited(message);
        }

        /// <summary>
        /// 判断字段号是否在 Protobuf 允许的范围 1 到 536870911 之间。
        /// </summary>
        /// <param name="fieldNumber">待判断的字段号。</param>
        /// <returns>合法返回 true。</returns>
        internal static bool IsValidFieldNumber(int fieldNumber)
        {
            return fieldNumber > 0 && fieldNumber <= 0x1FFFFFFF;
        }

        /// <summary>
        /// 判断线类型是否受本框架支持。组（StartGroup、EndGroup）不写也不读。
        /// </summary>
        /// <param name="wireType">待判断的线类型。</param>
        /// <returns>支持返回 true。</returns>
        internal static bool IsSupportedWireType(ProtoWireType wireType)
        {
            return wireType == ProtoWireType.Varint ||
                   wireType == ProtoWireType.Fixed64 ||
                   wireType == ProtoWireType.LengthDelimited ||
                   wireType == ProtoWireType.Fixed32;
        }
    }
}
