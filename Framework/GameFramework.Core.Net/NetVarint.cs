using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 批量帧负载里使用的变长整数读写，位于 Core.Net。格式与 Protobuf varint 一致，
    /// 用来给每条消息的长度做 1 到 3 字节的紧凑前缀，替代 4 字节定长长度。
    /// <para>
    /// 层：Core.Net 的帧内部格式工具。只被 <see cref="NetBatchWriter"/> 和
    /// <see cref="NetFrameDecoder"/> 的批量解析使用，不暴露给上层。
    /// </para>
    /// <para>
    /// 寿命与分配：静态方法，只读写调用方提供的 span，不分配。
    /// </para>
    /// <para>
    /// 线程：无状态，任意线程可同时调用。
    /// </para>
    /// </summary>
    internal static class NetVarint
    {
        /// <summary>
        /// 计算 32 位无符号变长整数的字节数。
        /// </summary>
        /// <param name="value">要编码的值。</param>
        /// <returns>1 到 5 之间的字节数。</returns>
        internal static int GetSize(uint value)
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
        /// 把 32 位无符号变长整数写到目标缓冲的当前下标处，成功后下标前移。
        /// </summary>
        /// <param name="destination">目标缓冲，调用方保留所有权。</param>
        /// <param name="position">写入起点，成功后移动到末尾；失败时不变。</param>
        /// <param name="value">要写的值。</param>
        /// <returns>空间足够返回 true；空间不足返回 false 且不写入。</returns>
        internal static bool TryWriteUInt32(Span<byte> destination, ref int position, uint value)
        {
            int size = GetSize(value);
            if (destination.Length - position < size)
            {
                return false;
            }

            while (value >= 0x80)
            {
                destination[position] = (byte)((value & 0x7F) | 0x80);
                position++;
                value >>= 7;
            }

            destination[position] = (byte)value;
            position++;
            return true;
        }

        /// <summary>
        /// 从目标缓冲的当前下标处读一个 32 位无符号变长整数，成功后下标前移。
        /// </summary>
        /// <param name="source">来源缓冲，调用方保留所有权。</param>
        /// <param name="position">读取起点，成功后移动到末尾；失败时位置不保证。</param>
        /// <param name="value">读到的值；失败时为 0。</param>
        /// <returns>读取成功返回 true；截断、超过 5 字节或超过 32 位返回 false。</returns>
        internal static bool TryReadUInt32(ReadOnlySpan<byte> source, ref int position, out uint value)
        {
            value = 0;
            int shift = 0;
            for (int i = 0; i < 5; i++)
            {
                if (position >= source.Length)
                {
                    return false;
                }

                byte current = source[position];
                position++;
                if (shift == 28 && (current & 0x70) != 0)
                {
                    value = 0;
                    return false;
                }

                value |= (uint)(current & 0x7F) << shift;
                if ((current & 0x80) == 0)
                {
                    return true;
                }

                shift += 7;
            }

            value = 0;
            return false;
        }
    }
}
