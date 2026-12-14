using System;
using System.Buffers.Binary;

namespace GameFramework.Net
{
    /// <summary>
    /// 默认的网络帧体压缩器，位于 Core.Net。使用自研的 LZ4 块格式实现，只用 BCL，
    /// 不引用任何第三方库；重复度高的 Protobuf 消息通常能压到原始大小的一半以下。
    /// <para>
    /// 层：Core.Net 的传输优化实现，由 <see cref="NetChannelTuning"/> 默认选中。
    /// </para>
    /// <para>
    /// 寿命与分配：对象由通道在启动期创建一个；哈希表在第一次 <see cref="TryCompress"/> 时
    /// 懒分配（两块 4096 项数组，约 32 KiB），之后一直复用，压缩过程不再分配。
    /// 解压只用调用方提供的 span，无状态、无分配。
    /// </para>
    /// <para>
    /// 线程：<see cref="TryDecompress"/> 无状态，可多线程并发；<see cref="TryCompress"/> 使用
    /// 实例内的哈希表，必须由通道串行调用。
    /// </para>
    /// </summary>
    public sealed class NetLz4Compressor : INetCompressor
    {
        /// <summary>哈希表位数，2 的 12 次方个表项。</summary>
        private const int HashBits = 12;

        /// <summary>哈希表大小。</summary>
        private const int HashSize = 1 << HashBits;

        /// <summary>最短匹配长度，LZ4 块格式固定为 4。</summary>
        private const int MinMatch = 4;

        /// <summary>块末尾必须保留的字面量字节数，LZ4 块格式固定为 5。</summary>
        private const int LastLiterals = 5;

        /// <summary>最后可以开始匹配的位置距离块尾的最小字节数，LZ4 快速模式固定为 12。</summary>
        private const int MatchLimit = 12;

        /// <summary>LZ4 标准哈希乘数。</summary>
        private const uint HashMultiplier = 2654435761u;

        /// <summary>匹配起点表，懒分配；表项只在 <see cref="_hashStamps"/> 的标记与本次一致时有效。</summary>
        private int[]? _hashPositions;

        /// <summary>表项代次，避免每次压缩都清空整张表。</summary>
        private uint[]? _hashStamps;

        /// <summary>本次压缩使用的代次，每次 <see cref="TryCompress"/> 自增。</summary>
        private uint _stamp;

        /// <summary>压缩器名字。</summary>
        public string Name
        {
            get { return "lz4-block"; }
        }

        /// <summary>
        /// 计算 LZ4 块格式的压缩上界：原始长度 + 原始长度 / 255 + 16，溢出时返回
        /// <see cref="int.MaxValue"/>。
        /// </summary>
        /// <param name="sourceLength">输入字节数，必须大于等于 0。</param>
        /// <returns>压缩输出可能达到的最大字节数。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="sourceLength"/> 为负数。</exception>
        public int MaxCompressedLength(int sourceLength)
        {
            if (sourceLength < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sourceLength), "输入长度不能为负数。");
            }

            long bound = (long)sourceLength + (sourceLength / 255) + 16;
            return bound > int.MaxValue ? int.MaxValue : (int)bound;
        }

        /// <summary>
        /// 用 LZ4 块格式压缩。输入不足 12 字节、压不小或目标缓冲不足时返回 false。
        /// 使用实例内哈希表，不能与其他线程同时压缩，否则结果错乱。
        /// </summary>
        /// <param name="source">原始字节，调用方保留所有权。</param>
        /// <param name="destination">目标缓冲，长度必须至少是 <see cref="MaxCompressedLength"/> 的结果。</param>
        /// <param name="written">压缩后的字节数；失败时为 0。</param>
        /// <returns>压缩成功且比原始字节更短时返回 true。</returns>
        public bool TryCompress(ReadOnlySpan<byte> source, Span<byte> destination, out int written)
        {
            written = 0;
            int length = source.Length;
            if (length < MatchLimit || destination.Length < MaxCompressedLength(length))
            {
                return false;
            }

            EnsureHashTables();
            int[] hashPositions = _hashPositions!;
            uint[] hashStamps = _hashStamps!;
            uint stamp = NextStamp();

            int anchor = 0;
            int position = 0;
            int output = 0;
            int matchLimit = length - LastLiterals;
            int searchLimit = length - MatchLimit;

            while (position <= searchLimit)
            {
                uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(position, 4));
                int hash = (int)((sequence * HashMultiplier) >> (32 - HashBits));
                int reference = hashStamps[hash] == stamp ? hashPositions[hash] : -1;
                hashPositions[hash] = position;
                hashStamps[hash] = stamp;

                if (reference < 0 ||
                    position - reference > 0xFFFF ||
                    BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(reference, 4)) != sequence)
                {
                    position++;
                    continue;
                }

                int matchLength = MinMatch;
                while (position + matchLength < matchLimit &&
                       source[reference + matchLength] == source[position + matchLength])
                {
                    matchLength++;
                }

                int literalLength = position - anchor;
                int required = 1 + literalLength + 2;
                if (literalLength >= 15)
                {
                    required += (literalLength - 15) / 255 + 1;
                }

                int encodedMatch = matchLength - MinMatch;
                if (encodedMatch >= 15)
                {
                    required += (encodedMatch - 15) / 255 + 1;
                }

                if (output + required > destination.Length)
                {
                    return false;
                }

                int tokenIndex = output;
                output++;
                int token;
                if (literalLength >= 15)
                {
                    token = 0xF0;
                    int extra = literalLength - 15;
                    while (extra >= 255)
                    {
                        destination[output] = 255;
                        output++;
                        extra -= 255;
                    }

                    destination[output] = (byte)extra;
                    output++;
                }
                else
                {
                    token = literalLength << 4;
                }

                source.Slice(anchor, literalLength).CopyTo(destination.Slice(output));
                output += literalLength;

                int offset = position - reference;
                destination[output] = (byte)offset;
                destination[output + 1] = (byte)(offset >> 8);
                output += 2;

                if (encodedMatch >= 15)
                {
                    token |= 0x0F;
                    int extra = encodedMatch - 15;
                    while (extra >= 255)
                    {
                        destination[output] = 255;
                        output++;
                        extra -= 255;
                    }

                    destination[output] = (byte)extra;
                    output++;
                }
                else
                {
                    token |= encodedMatch;
                }

                destination[tokenIndex] = (byte)token;
                position += matchLength;
                anchor = position;
            }

            int lastLiterals = length - anchor;
            int tailSize = 1 + lastLiterals;
            if (lastLiterals >= 15)
            {
                tailSize += (lastLiterals - 15) / 255 + 1;
            }

            if (output + tailSize > destination.Length)
            {
                return false;
            }

            int tailTokenIndex = output;
            output++;
            int tailToken;
            if (lastLiterals >= 15)
            {
                tailToken = 0xF0;
                int extra = lastLiterals - 15;
                while (extra >= 255)
                {
                    destination[output] = 255;
                    output++;
                    extra -= 255;
                }

                destination[output] = (byte)extra;
                output++;
            }
            else
            {
                tailToken = lastLiterals << 4;
            }

            source.Slice(anchor, lastLiterals).CopyTo(destination.Slice(output));
            output += lastLiterals;
            destination[tailTokenIndex] = (byte)tailToken;

            if (output >= length)
            {
                return false;
            }

            written = output;
            return true;
        }

        /// <summary>
        /// 用 LZ4 块格式解压。对输入做完整边界检查，非法或截断时返回 false；无状态，可多线程并发。
        /// </summary>
        /// <param name="source">压缩字节，调用方保留所有权。</param>
        /// <param name="destination">目标缓冲，长度不小于帧头记录的解压后长度。</param>
        /// <param name="written">解压后的字节数；失败时为 0。</param>
        /// <returns>完整解压成功返回 true。</returns>
        public bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination, out int written)
        {
            written = 0;
            int sourceLength = source.Length;
            int destinationLength = destination.Length;
            int input = 0;
            int output = 0;

            while (true)
            {
                if (input >= sourceLength)
                {
                    return false;
                }

                int token = source[input];
                input++;
                int literalLength = token >> 4;
                if (literalLength == 15)
                {
                    int current;
                    do
                    {
                        if (input >= sourceLength)
                        {
                            return false;
                        }

                        current = source[input];
                        input++;
                        if (current > sourceLength - literalLength)
                        {
                            return false;
                        }

                        literalLength += current;
                    }
                    while (current == 255);
                }

                if (literalLength > sourceLength - input || literalLength > destinationLength - output)
                {
                    return false;
                }

                source.Slice(input, literalLength).CopyTo(destination.Slice(output));
                input += literalLength;
                output += literalLength;

                if (input == sourceLength)
                {
                    written = output;
                    return true;
                }

                if (sourceLength - input < 2)
                {
                    return false;
                }

                int offset = source[input] | (source[input + 1] << 8);
                input += 2;
                if (offset == 0 || offset > output)
                {
                    return false;
                }

                int matchLength = (token & 0x0F) + MinMatch;
                if ((token & 0x0F) == 15)
                {
                    int current;
                    do
                    {
                        if (input >= sourceLength)
                        {
                            return false;
                        }

                        current = source[input];
                        input++;
                        if (current > destinationLength - matchLength)
                        {
                            return false;
                        }

                        matchLength += current;
                    }
                    while (current == 255);
                }

                if (matchLength > destinationLength - output)
                {
                    return false;
                }

                int from = output - offset;
                for (int i = 0; i < matchLength; i++)
                {
                    destination[output + i] = destination[from + i];
                }

                output += matchLength;
            }
        }

        /// <summary>第一次压缩时懒分配哈希表，属于冷路径；之后一直复用。</summary>
        private void EnsureHashTables()
        {
            if (_hashPositions == null)
            {
                _hashPositions = new int[HashSize];
            }

            if (_hashStamps == null)
            {
                _hashStamps = new uint[HashSize];
            }
        }

        /// <summary>
        /// 取下一个代次。代次回绕到 0 时清空标记表，避免旧表项被误认为本次有效。
        /// </summary>
        /// <returns>本次压缩使用的非 0 代次。</returns>
        private uint NextStamp()
        {
            uint stamp = _stamp + 1;
            if (stamp == 0)
            {
                Array.Clear(_hashStamps!, 0, HashSize);
                stamp = 1;
            }

            _stamp = stamp;
            return stamp;
        }
    }
}
