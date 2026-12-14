using System;
using System.Buffers.Binary;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档用的 SHA-256 实现，位于 Core。只用于文件尾的 MAC 和混淆密钥流的种子，不作为通用哈希对外暴露。
    /// <para>
    /// 职责：对一段或两段连续区间计算 32 字节摘要。自行实现而不是调用 <c>System.Security.Cryptography</c>，
    /// 因为 Unity 在 Android、iOS、鸿蒙各目标上对加密提供程序的裁剪不一致，自实现可以保证三端行为完全相同。
    /// </para>
    /// <para>
    /// 寿命与分配：K 常量表在静态构造时一次生成，属于启动期长生命；计算只用栈上的状态、消息表和分块缓冲，
    /// 零堆分配。目标区间必须正好 32 字节。
    /// </para>
    /// <para>
    /// 线程：无静态可变状态，任意线程可调用，没有锁。
    /// </para>
    /// </summary>
    internal static class SaveSha256
    {
        /// <summary>摘要字节数。</summary>
        public const int HashSize = 32;

        /// <summary>SHA-256 的分块字节数。</summary>
        private const int BlockSize = 64;

        /// <summary>64 轮常量，标准 SHA-256 定义。</summary>
        private static readonly uint[] K = new uint[64]
        {
            0x428a2f98u, 0x71374491u, 0xb5c0fbcfu, 0xe9b5dba5u, 0x3956c25bu, 0x59f111f1u, 0x923f82a4u, 0xab1c5ed5u,
            0xd807aa98u, 0x12835b01u, 0x243185beu, 0x550c7dc3u, 0x72be5d74u, 0x80deb1feu, 0x9bdc06a7u, 0xc19bf174u,
            0xe49b69c1u, 0xefbe4786u, 0x0fc19dc6u, 0x240ca1ccu, 0x2de92c6fu, 0x4a7484aau, 0x5cb0a9dcu, 0x76f988dau,
            0x983e5152u, 0xa831c66du, 0xb00327c8u, 0xbf597fc7u, 0xc6e00bf3u, 0xd5a79147u, 0x06ca6351u, 0x14292967u,
            0x27b70a85u, 0x2e1b2138u, 0x4d2c6dfcu, 0x53380d13u, 0x650a7354u, 0x766a0abbu, 0x81c2c92eu, 0x92722c85u,
            0xa2bfe8a1u, 0xa81a664bu, 0xc24b8b70u, 0xc76c51a3u, 0xd192e819u, 0xd6990624u, 0xf40e3585u, 0x106aa070u,
            0x19a4c116u, 0x1e376c08u, 0x2748774cu, 0x34b0bcb5u, 0x391c0cb3u, 0x4ed8aa4au, 0x5b9cca4fu, 0x682e6ff3u,
            0x748f82eeu, 0x78a5636fu, 0x84c87814u, 0x8cc70208u, 0x90befffau, 0xa4506cebu, 0xbef9a3f7u, 0xc67178f2u,
        };

        /// <summary>
        /// 计算一段区间的摘要。
        /// </summary>
        /// <param name="data">待计算的字节，归调用方所有。</param>
        /// <param name="destination">目标区间，长度必须正好 32 字节。</param>
        /// <exception cref="ArgumentException"><paramref name="destination"/> 长度不是 32。</exception>
        public static void Compute(ReadOnlySpan<byte> data, Span<byte> destination)
        {
            Compute2(data, ReadOnlySpan<byte>.Empty, destination);
        }

        /// <summary>
        /// 按「第一段接第二段」计算摘要，避免为了拼接而分配临时数组。MAC 用它把密钥拼在文件内容前面。
        /// </summary>
        /// <param name="first">第一段字节，归调用方所有。</param>
        /// <param name="second">第二段字节，归调用方所有；可为空。</param>
        /// <param name="destination">目标区间，长度必须正好 32 字节。</param>
        /// <exception cref="ArgumentException"><paramref name="destination"/> 长度不是 32。</exception>
        public static void Compute2(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, Span<byte> destination)
        {
            if (destination.Length != HashSize)
            {
                throw new ArgumentException("SHA-256 摘要必须写入 32 字节。", nameof(destination));
            }

            Span<uint> state = stackalloc uint[8];
            state[0] = 0x6a09e667u;
            state[1] = 0xbb67ae85u;
            state[2] = 0x3c6ef372u;
            state[3] = 0xa54ff53au;
            state[4] = 0x510e527fu;
            state[5] = 0x9b05688cu;
            state[6] = 0x1f83d9abu;
            state[7] = 0x5be0cd19u;

            Span<uint> schedule = stackalloc uint[64];
            Span<byte> block = stackalloc byte[BlockSize];
            int blockLength = 0;
            ulong totalBytes = 0UL;

            Feed(first, block, ref blockLength, ref totalBytes, state, schedule);
            Feed(second, block, ref blockLength, ref totalBytes, state, schedule);

            block[blockLength] = 0x80;
            blockLength++;
            if (blockLength > 56)
            {
                block.Slice(blockLength).Clear();
                Transform(block, state, schedule);
                blockLength = 0;
            }

            block.Slice(blockLength, 56 - blockLength).Clear();
            BinaryPrimitives.WriteUInt64BigEndian(block.Slice(56, 8), totalBytes << 3);
            Transform(block, state, schedule);

            for (int i = 0; i < 8; i++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(i * 4, 4), state[i]);
            }
        }

        /// <summary>
        /// 把一段数据喂进哈希状态：先补齐上一个未满的分块，再整块处理，最后把剩余字节留在分块缓冲里。
        /// </summary>
        /// <param name="source">输入字节，归调用方所有。</param>
        /// <param name="block">分块缓冲，长度必须是 64 字节。</param>
        /// <param name="blockLength">分块缓冲里已有的字节数。</param>
        /// <param name="totalBytes">已经累计的输入字节数。</param>
        /// <param name="state">8 个中间状态字。</param>
        /// <param name="schedule">64 个消息字的临时空间。</param>
        private static void Feed(
            ReadOnlySpan<byte> source,
            Span<byte> block,
            ref int blockLength,
            ref ulong totalBytes,
            Span<uint> state,
            Span<uint> schedule)
        {
            totalBytes += (ulong)source.Length;
            int offset = 0;
            if (blockLength > 0)
            {
                int needed = BlockSize - blockLength;
                if (needed > source.Length)
                {
                    source.CopyTo(block.Slice(blockLength));
                    blockLength += source.Length;
                    return;
                }

                source.Slice(0, needed).CopyTo(block.Slice(blockLength));
                Transform(block, state, schedule);
                blockLength = 0;
                offset = needed;
            }

            while (source.Length - offset >= BlockSize)
            {
                Transform(source.Slice(offset, BlockSize), state, schedule);
                offset += BlockSize;
            }

            int tail = source.Length - offset;
            if (tail > 0)
            {
                source.Slice(offset, tail).CopyTo(block);
                blockLength = tail;
            }
        }

        /// <summary>
        /// 处理一个 64 字节分块，更新 8 个中间状态字。
        /// </summary>
        /// <param name="block">分块，长度必须正好 64 字节。</param>
        /// <param name="state">8 个中间状态字，按引用更新。</param>
        /// <param name="schedule">64 个消息字的临时空间。</param>
        private static void Transform(ReadOnlySpan<byte> block, Span<uint> state, Span<uint> schedule)
        {
            for (int i = 0; i < 16; i++)
            {
                schedule[i] = BinaryPrimitives.ReadUInt32BigEndian(block.Slice(i * 4, 4));
            }

            for (int i = 16; i < 64; i++)
            {
                uint previous15 = schedule[i - 15];
                uint previous2 = schedule[i - 2];
                uint s0 = RotateRight(previous15, 7) ^ RotateRight(previous15, 18) ^ (previous15 >> 3);
                uint s1 = RotateRight(previous2, 17) ^ RotateRight(previous2, 19) ^ (previous2 >> 10);
                schedule[i] = schedule[i - 16] + s0 + schedule[i - 7] + s1;
            }

            uint a = state[0];
            uint b = state[1];
            uint c = state[2];
            uint d = state[3];
            uint e = state[4];
            uint f = state[5];
            uint g = state[6];
            uint h = state[7];

            for (int i = 0; i < 64; i++)
            {
                uint sum1 = RotateRight(e, 6) ^ RotateRight(e, 11) ^ RotateRight(e, 25);
                uint choose = (e & f) ^ (~e & g);
                uint temp1 = h + sum1 + choose + K[i] + schedule[i];
                uint sum0 = RotateRight(a, 2) ^ RotateRight(a, 13) ^ RotateRight(a, 22);
                uint majority = (a & b) ^ (a & c) ^ (b & c);
                uint temp2 = sum0 + majority;

                h = g;
                g = f;
                f = e;
                e = d + temp1;
                d = c;
                c = b;
                b = a;
                a = temp1 + temp2;
            }

            state[0] += a;
            state[1] += b;
            state[2] += c;
            state[3] += d;
            state[4] += e;
            state[5] += f;
            state[6] += g;
            state[7] += h;
        }

        /// <summary>32 位循环右移。</summary>
        /// <param name="value">输入值。</param>
        /// <param name="bits">位移位数，0 到 31。</param>
        /// <returns>右移结果。</returns>
        private static uint RotateRight(uint value, int bits)
        {
            return (value >> bits) | (value << (32 - bits));
        }
    }
}
