using System;
using System.Buffers.Binary;
using System.Text;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档二进制读取器，位于 Core。直接在调用方给的只读字节区间上前进，越界或格式错误一律返回 false，
    /// 不抛异常、不分配。
    /// <para>
    /// 职责：只做字节读取和边界检查。合法性和语义由 <see cref="SaveDocumentCodec"/> 与
    /// <see cref="SaveFileCodec"/> 判断。
    /// </para>
    /// <para>
    /// 寿命与分配：<c>ref struct</c>，不产生堆分配，只能在栈上使用；不持有数据所有权。
    /// </para>
    /// <para>
    /// 线程：只在调用它的线程上使用，没有锁。
    /// </para>
    /// </summary>
    internal ref struct SaveBufferReader
    {
        /// <summary>被读取的字节区间。归调用方所有，读取器只读。</summary>
        private readonly ReadOnlySpan<byte> _data;

        /// <summary>下一个待读字节的偏移。</summary>
        private int _offset;

        /// <summary>在一个只读区间上创建读取器。</summary>
        /// <param name="data">被读取的字节区间，归调用方所有。</param>
        public SaveBufferReader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _offset = 0;
        }

        /// <summary>当前读取偏移。</summary>
        public int Position
        {
            get { return _offset; }
        }

        /// <summary>剩余可读字节数。</summary>
        public int Remaining
        {
            get { return _data.Length - _offset; }
        }

        /// <summary>是否已经读到末尾。</summary>
        public bool IsAtEnd
        {
            get { return _offset >= _data.Length; }
        }

        /// <summary>读取一个字节，越界时返回 false。</summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadByte(out byte value)
        {
            if (_offset >= _data.Length)
            {
                value = 0;
                return false;
            }

            value = _data[_offset];
            _offset++;
            return true;
        }

        /// <summary>按小端读取一个 16 位无符号整数，越界时返回 false。</summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadUInt16(out ushort value)
        {
            if (Remaining < 2)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt16LittleEndian(_data.Slice(_offset, 2));
            _offset += 2;
            return true;
        }

        /// <summary>按小端读取一个 32 位无符号整数，越界时返回 false。</summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadUInt32(out uint value)
        {
            if (Remaining < 4)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt32LittleEndian(_data.Slice(_offset, 4));
            _offset += 4;
            return true;
        }

        /// <summary>按小端读取一个固定 8 字节的 64 位有符号整数，越界时返回 false。</summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadInt64(out long value)
        {
            if (Remaining < 8)
            {
                value = 0L;
                return false;
            }

            value = BinaryPrimitives.ReadInt64LittleEndian(_data.Slice(_offset, 8));
            _offset += 8;
            return true;
        }

        /// <summary>按小端读取一个固定 4 字节的单精度浮点，越界时返回 false。</summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadFloat(out float value)
        {
            if (Remaining < 4)
            {
                value = 0f;
                return false;
            }

            value = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(_offset, 4)));
            _offset += 4;
            return true;
        }

        /// <summary>按小端读取一个固定 8 字节的双精度浮点，越界时返回 false。</summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadDouble(out double value)
        {
            if (Remaining < 8)
            {
                value = 0d;
                return false;
            }

            value = BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(_data.Slice(_offset, 8)));
            _offset += 8;
            return true;
        }

        /// <summary>
        /// 读取一个无符号变长整数。超过 10 字节或超出 64 位范围时返回 false，并把偏移停在失败处。
        /// </summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadVarint(out ulong value)
        {
            value = 0UL;
            int shift = 0;
            while (shift < 70)
            {
                if (_offset >= _data.Length)
                {
                    return false;
                }

                byte current = _data[_offset];
                _offset++;
                if (shift == 63 && (current & 0xFE) != 0)
                {
                    value = 0UL;
                    return false;
                }

                value |= (ulong)(current & 0x7F) << shift;
                if ((current & 0x80) == 0)
                {
                    return true;
                }

                shift += 7;
            }

            value = 0UL;
            return false;
        }

        /// <summary>读取一个有符号 ZigZag 变长整数，越界或变长编码非法时返回 false。</summary>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadZigZag(out long value)
        {
            ulong raw;
            if (!TryReadVarint(out raw))
            {
                value = 0L;
                return false;
            }

            value = (long)(raw >> 1) ^ -(long)(raw & 1UL);
            return true;
        }

        /// <summary>
        /// 读取带长度前缀的 UTF-8 文本。长度超过 <paramref name="maxBytes"/>、越界或编码非法时返回 false。
        /// 成功时按内容分配一个字符串。
        /// </summary>
        /// <param name="maxBytes">允许的最大字节数，必须大于等于 0。</param>
        /// <param name="value">读到的文本；失败时写入空字符串。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadString(int maxBytes, out string value)
        {
            value = string.Empty;
            ulong length;
            if (!TryReadVarint(out length) || length > (ulong)maxBytes || length > (ulong)Remaining)
            {
                return false;
            }

            int count = (int)length;
            if (count == 0)
            {
                return true;
            }

            try
            {
                value = Encoding.UTF8.GetString(_data.Slice(_offset, count));
            }
            catch (ArgumentException)
            {
                value = string.Empty;
                return false;
            }

            _offset += count;
            return true;
        }

        /// <summary>
        /// 读取带长度前缀的原始字节。长度超过 <paramref name="maxBytes"/> 或越界时返回 false。
        /// 成功时分配一个独立数组，归调用方所有。
        /// </summary>
        /// <param name="maxBytes">允许的最大字节数，必须大于等于 0。</param>
        /// <param name="value">读到的字节；失败时写入 null。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryReadBytes(int maxBytes, out byte[]? value)
        {
            value = null;
            ulong length;
            if (!TryReadVarint(out length) || length > (ulong)maxBytes || length > (ulong)Remaining)
            {
                return false;
            }

            int count = (int)length;
            if (count == 0)
            {
                value = Array.Empty<byte>();
                return true;
            }

            byte[] result = new byte[count];
            _data.Slice(_offset, count).CopyTo(result);
            _offset += count;
            value = result;
            return true;
        }

        /// <summary>
        /// 跳过指定字节数，越界时返回 false 且不移动偏移。
        /// </summary>
        /// <param name="count">要跳过的字节数，不得为负。</param>
        /// <returns>跳过成功返回 true。</returns>
        public bool TrySkip(int count)
        {
            if (count < 0 || Remaining < count)
            {
                return false;
            }

            _offset += count;
            return true;
        }
    }
}
