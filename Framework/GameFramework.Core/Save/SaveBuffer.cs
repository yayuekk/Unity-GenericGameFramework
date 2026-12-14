using System;
using System.Buffers.Binary;
using System.Text;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档二进制写入器，位于 Core。内部维护一个可增长数组，按小端和变长整数写出文档、文件头和校验数据。
    /// <para>
    /// 职责：只做字节写入和扩容，不做格式校验。容量不足时按倍增扩容，<see cref="Clear"/> 保留容量复用。
    /// </para>
    /// <para>
    /// 寿命与分配：由文档编解码在写档时创建，属于冷路径分配；<see cref="Buffer"/> 归本实例所有，
    /// 编解码结束后随实例不可达。数组可能大于 <see cref="Length"/>，落盘时只写前 <see cref="Length"/> 字节。
    /// </para>
    /// <para>
    /// 线程：只在调用它的线程上使用，没有锁。写文件时整个编码在工作线程完成。
    /// </para>
    /// </summary>
    internal sealed class SaveBuffer
    {
        /// <summary>当前数组。长度可能大于实际已写字节数，扩容时整体替换。</summary>
        private byte[] _data;

        /// <summary>已写字节数，也是下一次写入的偏移。</summary>
        private int _length;

        /// <summary>
        /// 创建写入器并一次分配初始数组。构造属于冷路径分配。
        /// </summary>
        /// <param name="capacity">初始容量，必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public SaveBuffer(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }

            _data = new byte[capacity];
            _length = 0;
        }

        /// <summary>底层数组。归本实例所有，调用方不得修改，也不得在实例仍被使用时保存引用。</summary>
        public byte[] Buffer
        {
            get { return _data; }
        }

        /// <summary>已写字节数。落盘时只写这个长度。</summary>
        public int Length
        {
            get { return _length; }
        }

        /// <summary>已写区间的只读视图。</summary>
        public ReadOnlySpan<byte> Written
        {
            get { return new ReadOnlySpan<byte>(_data, 0, _length); }
        }

        /// <summary>
        /// 把已写长度归零，保留数组容量，供下一次编码复用。
        /// </summary>
        public void Clear()
        {
            _length = 0;
        }

        /// <summary>写一个字节。</summary>
        /// <param name="value">要写入的值。</param>
        public void WriteByte(byte value)
        {
            Ensure(1);
            _data[_length] = value;
            _length++;
        }

        /// <summary>按小端写一个 16 位无符号整数。</summary>
        /// <param name="value">要写入的值。</param>
        public void WriteUInt16(ushort value)
        {
            Ensure(2);
            BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(_data, _length, 2), value);
            _length += 2;
        }

        /// <summary>按小端写一个 32 位无符号整数。</summary>
        /// <param name="value">要写入的值。</param>
        public void WriteUInt32(uint value)
        {
            Ensure(4);
            BinaryPrimitives.WriteUInt32LittleEndian(new Span<byte>(_data, _length, 4), value);
            _length += 4;
        }

        /// <summary>按小端写一个 64 位有符号整数，固定 8 字节。</summary>
        /// <param name="value">要写入的值。</param>
        public void WriteInt64(long value)
        {
            Ensure(8);
            BinaryPrimitives.WriteInt64LittleEndian(new Span<byte>(_data, _length, 8), value);
            _length += 8;
        }

        /// <summary>按小端写一个单精度浮点，固定 4 字节。</summary>
        /// <param name="value">要写入的值。</param>
        public void WriteFloat(float value)
        {
            Ensure(4);
            BinaryPrimitives.WriteInt32LittleEndian(new Span<byte>(_data, _length, 4), BitConverter.SingleToInt32Bits(value));
            _length += 4;
        }

        /// <summary>按小端写一个双精度浮点，固定 8 字节。</summary>
        /// <param name="value">要写入的值。</param>
        public void WriteDouble(double value)
        {
            Ensure(8);
            BinaryPrimitives.WriteInt64LittleEndian(new Span<byte>(_data, _length, 8), BitConverter.DoubleToInt64Bits(value));
            _length += 8;
        }

        /// <summary>写一个无符号变长整数，每字节低 7 位是数据，最高位表示还有后续。</summary>
        /// <param name="value">要写入的值。</param>
        public void WriteVarint(ulong value)
        {
            Ensure(10);
            while (value >= 0x80UL)
            {
                _data[_length] = (byte)((value & 0x7FUL) | 0x80UL);
                _length++;
                value >>= 7;
            }

            _data[_length] = (byte)value;
            _length++;
        }

        /// <summary>
        /// 写一个有符号变长整数：先做 ZigZag 变换，把小负数变成小正数，再按变长整数写。
        /// </summary>
        /// <param name="value">要写入的值。</param>
        public void WriteZigZag(long value)
        {
            WriteVarint((ulong)((value << 1) ^ (value >> 63)));
        }

        /// <summary>
        /// 写 UTF-8 文本：先写 UTF-8 字节数的变长整数，再写字节。文本不得为 null，空文本写 0 长度。
        /// </summary>
        /// <param name="value">要写入的文本，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="value"/> 为 null。</exception>
        public void WriteString(string value)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            int byteCount = Encoding.UTF8.GetByteCount(value);
            WriteVarint((ulong)byteCount);
            Ensure(byteCount);
            if (byteCount > 0)
            {
                Encoding.UTF8.GetBytes(value, new Span<byte>(_data, _length, byteCount));
            }

            _length += byteCount;
        }

        /// <summary>写一段原始字节，不加长度前缀。调用方负责长度语义。</summary>
        /// <param name="source">要写入的字节，允许为空。</param>
        public void WriteRaw(ReadOnlySpan<byte> source)
        {
            Ensure(source.Length);
            source.CopyTo(new Span<byte>(_data, _length, source.Length));
            _length += source.Length;
        }

        /// <summary>
        /// 把底层数组整理成恰好等于已写长度的副本。只在需要交出独立数组时调用，属于冷路径分配。
        /// </summary>
        /// <returns>新的字节数组。</returns>
        public byte[] ToArray()
        {
            byte[] result = new byte[_length];
            Array.Copy(_data, result, _length);
            return result;
        }

        /// <summary>
        /// 保证还能再写指定字节数，不足时按倍增扩容。
        /// </summary>
        /// <param name="extra">接下来要写的字节数，不得为负。</param>
        private void Ensure(int extra)
        {
            int required = _length + extra;
            if (required <= _data.Length)
            {
                return;
            }

            int capacity = _data.Length;
            while (capacity < required)
            {
                capacity = capacity > int.MaxValue / 2 ? required : capacity * 2;
            }

            Array.Resize(ref _data, capacity);
        }
    }
}
