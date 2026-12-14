using System;
using System.Buffers.Binary;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档体混淆，位于 Core。用密钥和文件序号派生一条密钥流，与存档体逐字节异或。
    /// <para>
    /// 职责：只做「让明文不可读」的混淆，不是加密。密钥内嵌在客户端里，能反编译就一定能还原，
    /// 目标是挡住手改存档，不是挡住专门破解。完整性由文件尾的 MAC 保证，两者一起用。
    /// 密钥流只由一次 SHA-256 派生种子，之后用 xorshift128+ 展开，避免每个字节都做哈希。
    /// </para>
    /// <para>
    /// 寿命与分配：只用栈上的盐、种子和 8 字节字缓冲，零堆分配；不持有密钥副本。
    /// </para>
    /// <para>
    /// 线程：无静态可变状态，任意线程可调用，没有锁。对同一段数据连续调用两次会还原原文。
    /// </para>
    /// </summary>
    internal static class SaveCipher
    {
        /// <summary>
        /// 对一段字节就地做异或混淆。密钥流由密钥、文件序号和保存时间共同决定，同一份存档每次写出的密文不同。
        /// </summary>
        /// <param name="key">混淆密钥，不得为空，归调用方所有。</param>
        /// <param name="sequence">文件写入序号，写进文件头，解码时原样传回。</param>
        /// <param name="savedAtUtcTicks">保存时间的 UTC 刻度，写进文件头，解码时原样传回。</param>
        /// <param name="data">要混淆的区间，就地改写；长度为 0 时是空操作。</param>
        public static void Apply(ReadOnlySpan<byte> key, uint sequence, long savedAtUtcTicks, Span<byte> data)
        {
            if (data.Length == 0)
            {
                return;
            }

            Span<byte> salt = stackalloc byte[16];
            BinaryPrimitives.WriteUInt32LittleEndian(salt, sequence);
            BinaryPrimitives.WriteInt64LittleEndian(salt.Slice(4, 8), savedAtUtcTicks);

            Span<byte> seed = stackalloc byte[SaveSha256.HashSize];
            SaveSha256.Compute2(key, salt, seed);

            ulong state0 = BinaryPrimitives.ReadUInt64LittleEndian(seed.Slice(0, 8));
            ulong state1 = BinaryPrimitives.ReadUInt64LittleEndian(seed.Slice(8, 8));
            if (state0 == 0UL && state1 == 0UL)
            {
                state1 = 0x9E3779B97F4A7C15UL;
            }

            Span<byte> word = stackalloc byte[8];
            int offset = 0;
            while (offset + 8 <= data.Length)
            {
                NextWord(ref state0, ref state1, word);
                for (int i = 0; i < 8; i++)
                {
                    data[offset + i] ^= word[i];
                }

                offset += 8;
            }

            int tail = data.Length - offset;
            if (tail > 0)
            {
                NextWord(ref state0, ref state1, word);
                for (int i = 0; i < tail; i++)
                {
                    data[offset + i] ^= word[i];
                }
            }
        }

        /// <summary>
        /// 推进 xorshift128+ 状态并写出 8 字节密钥流。状态全零时已经被种子替换，不会卡死。
        /// </summary>
        /// <param name="state0">第一个状态字。</param>
        /// <param name="state1">第二个状态字。</param>
        /// <param name="destination">8 字节输出，长度必须正好 8。</param>
        private static void NextWord(ref ulong state0, ref ulong state1, Span<byte> destination)
        {
            ulong x = state0;
            ulong y = state1;
            state0 = y;
            x ^= x << 23;
            state1 = x ^ y ^ (x >> 17) ^ (y >> 26);
            BinaryPrimitives.WriteUInt64LittleEndian(destination, state1 + y);
        }
    }
}
