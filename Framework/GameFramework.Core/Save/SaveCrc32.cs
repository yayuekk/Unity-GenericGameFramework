using System;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档 CRC-32（IEEE 多项式 0xEDB88320）校验，位于 Core。用来发现存档体在写入或传输过程中出现的损坏。
    /// <para>
    /// 职责：只算校验值，不做完整性判定，也不参与加密。完整性由文件格式的 MAC 保证；
    /// CRC 在解码时先于文档解析执行，能在格式解析前拦掉随机损坏。
    /// </para>
    /// <para>
    /// 寿命与分配：查表在静态构造时一次生成（1 KiB），属于启动期长生命；<see cref="Compute"/> 与
    /// <see cref="Append"/> 只用调用方给的 span，零分配。
    /// </para>
    /// <para>
    /// 线程：静态表只读，任意线程可调用，没有锁。
    /// </para>
    /// </summary>
    public static class SaveCrc32
    {
        /// <summary>256 项查表。静态构造时生成一次，之后只读。</summary>
        private static readonly uint[] Table = CreateTable();

        /// <summary>
        /// 计算一段字节的 CRC-32。空区间返回 0。
        /// </summary>
        /// <param name="data">待计算的字节，归调用方所有。</param>
        /// <returns>校验值。</returns>
        public static uint Compute(ReadOnlySpan<byte> data)
        {
            return Append(0u, data);
        }

        /// <summary>
        /// 在已有校验值上继续累计，用于分段计算。
        /// </summary>
        /// <param name="crc">上一段的返回值；第一次传 0。</param>
        /// <param name="data">本段字节，归调用方所有。</param>
        /// <returns>累计后的校验值。</returns>
        public static uint Append(uint crc, ReadOnlySpan<byte> data)
        {
            uint current = crc ^ 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
            {
                current = Table[(current ^ data[i]) & 0xFF] ^ (current >> 8);
            }

            return current ^ 0xFFFFFFFFu;
        }

        /// <summary>
        /// 生成查表。只在静态构造时调用一次。
        /// </summary>
        /// <returns>256 项的查表。</returns>
        private static uint[] CreateTable()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint value = i;
                for (int bit = 0; bit < 8; bit++)
                {
                    value = (value & 1u) != 0u ? (value >> 1) ^ 0xEDB88320u : value >> 1;
                }

                table[i] = value;
            }

            return table;
        }
    }
}
