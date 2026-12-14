using System;
using System.Buffers.Binary;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档文件头，位于 Core。固定 32 字节，放在每个槽位文件最前面，读档界面只看它就能列出槽位信息，
    /// 不需要反序列化整份文档。
    /// <para>
    /// 职责：描述文件格式版本、业务档版本、写入序号、保存时间、体长度、体校验、能力和编码方式。
    /// 布局：魔数 4 字节、格式版本 2 字节、业务版本 2 字节、序号 4 字节、保存时间 8 字节、
    /// 体长度 4 字节、体 CRC 4 字节、标志 1 字节、编码 1 字节、保留 2 字节，全部小端。
    /// </para>
    /// <para>
    /// 寿命与分配：只读结构体，不持有引用，不分配。
    /// </para>
    /// <para>
    /// 线程：纯值类型，任意线程可读。读写文件时由工作线程解析。
    /// </para>
    /// </summary>
    public readonly struct SaveFileHeader
    {
        /// <summary>文件头固定字节数。</summary>
        public const int Size = 32;

        /// <summary>当前程序写出的格式版本。读到更大的版本按不支持处理。</summary>
        public const ushort CurrentFormatVersion = 1;

        /// <summary>未使用压缩时的编码编号。</summary>
        public const byte CodecNone = 0;

        /// <summary>头部声明的体长度绝对上限，超过按损坏处理，避免为恶意文件分配巨量内存。</summary>
        public const int MaxPayloadLength = 64 * 1024 * 1024;

        /// <summary>魔数第 0 字节，字符 G。</summary>
        private const byte Magic0 = (byte)'G';

        /// <summary>魔数第 1 字节，字符 F。</summary>
        private const byte Magic1 = (byte)'F';

        /// <summary>魔数第 2 字节，字符 S。</summary>
        private const byte Magic2 = (byte)'S';

        /// <summary>魔数第 3 字节，字符 V。</summary>
        private const byte Magic3 = (byte)'V';

        /// <summary>文件格式版本，由框架维护，用于演进头部布局。</summary>
        private readonly ushort _formatVersion;

        /// <summary>业务档版本，由业务维护，用于选择迁移链。</summary>
        private readonly ushort _payloadVersion;

        /// <summary>写入序号，同一槽位每次保存递增，A/B 两个文件里取序号更大的那个。</summary>
        private readonly uint _sequence;

        /// <summary>保存时刻的 UTC 刻度，用于读档界面显示和冲突比较。</summary>
        private readonly long _savedAtUtcTicks;

        /// <summary>体字节数，不含文件头和文件尾的 MAC。</summary>
        private readonly int _payloadLength;

        /// <summary>明文体（混淆或压缩之前）的 CRC-32。</summary>
        private readonly uint _payloadCrc32;

        /// <summary>体经过的处理，按位组合。</summary>
        private readonly SaveFileFlags _flags;

        /// <summary>体的编码编号，第一版只有 0。</summary>
        private readonly byte _codec;

        /// <summary>
        /// 创建文件头。只由 <see cref="SaveFileCodec"/> 在写档时调用，调用方负责保证字段取值合法。
        /// </summary>
        /// <param name="formatVersion">文件格式版本，必须大于 0。</param>
        /// <param name="payloadVersion">业务档版本，必须大于 0。</param>
        /// <param name="sequence">写入序号。</param>
        /// <param name="savedAtUtcTicks">保存时刻的 UTC 刻度。</param>
        /// <param name="payloadLength">体字节数，必须大于等于 0。</param>
        /// <param name="payloadCrc32">明文体 CRC-32。</param>
        /// <param name="flags">体处理标志。</param>
        /// <param name="codec">编码编号。</param>
        internal SaveFileHeader(
            ushort formatVersion,
            ushort payloadVersion,
            uint sequence,
            long savedAtUtcTicks,
            int payloadLength,
            uint payloadCrc32,
            SaveFileFlags flags,
            byte codec)
        {
            _formatVersion = formatVersion;
            _payloadVersion = payloadVersion;
            _sequence = sequence;
            _savedAtUtcTicks = savedAtUtcTicks;
            _payloadLength = payloadLength;
            _payloadCrc32 = payloadCrc32;
            _flags = flags;
            _codec = codec;
        }

        /// <summary>文件格式版本。</summary>
        public ushort FormatVersion
        {
            get { return _formatVersion; }
        }

        /// <summary>业务档版本。</summary>
        public ushort PayloadVersion
        {
            get { return _payloadVersion; }
        }

        /// <summary>写入序号。</summary>
        public uint Sequence
        {
            get { return _sequence; }
        }

        /// <summary>保存时刻的 UTC 刻度。</summary>
        public long SavedAtUtcTicks
        {
            get { return _savedAtUtcTicks; }
        }

        /// <summary>保存时刻的 UTC 时间；刻度超出范围时返回 <see cref="DateTime.MinValue"/>。</summary>
        public DateTime SavedAtUtc
        {
            get
            {
                if (_savedAtUtcTicks < DateTime.MinValue.Ticks || _savedAtUtcTicks > DateTime.MaxValue.Ticks)
                {
                    return DateTime.MinValue;
                }

                return new DateTime(_savedAtUtcTicks, DateTimeKind.Utc);
            }
        }

        /// <summary>体字节数。</summary>
        public int PayloadLength
        {
            get { return _payloadLength; }
        }

        /// <summary>明文体 CRC-32。</summary>
        public uint PayloadCrc32
        {
            get { return _payloadCrc32; }
        }

        /// <summary>体处理标志。</summary>
        public SaveFileFlags Flags
        {
            get { return _flags; }
        }

        /// <summary>体编码编号。</summary>
        public byte Codec
        {
            get { return _codec; }
        }

        /// <summary>
        /// 把一个文件头写进调用方给的目标区间。目标长度必须至少 <see cref="Size"/> 字节。
        /// </summary>
        /// <param name="header">要写出的文件头。</param>
        /// <param name="destination">目标区间，归调用方所有。</param>
        /// <exception cref="ArgumentException"><paramref name="destination"/> 短于 32 字节。</exception>
        public static void Write(in SaveFileHeader header, Span<byte> destination)
        {
            if (destination.Length < Size)
            {
                throw new ArgumentException("文件头目标区间至少需要 32 字节。", nameof(destination));
            }

            destination[0] = Magic0;
            destination[1] = Magic1;
            destination[2] = Magic2;
            destination[3] = Magic3;
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(4, 2), header._formatVersion);
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(6, 2), header._payloadVersion);
            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(8, 4), header._sequence);
            BinaryPrimitives.WriteInt64LittleEndian(destination.Slice(12, 8), header._savedAtUtcTicks);
            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(20, 4), (uint)header._payloadLength);
            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(24, 4), header._payloadCrc32);
            destination[28] = (byte)header._flags;
            destination[29] = header._codec;
            destination[30] = 0;
            destination[31] = 0;
        }

        /// <summary>
        /// 从文件开头解析文件头，只做结构校验，不校验 MAC 和 CRC。
        /// </summary>
        /// <param name="source">文件开头至少 32 字节，归调用方所有。</param>
        /// <param name="header">解析出的文件头；失败时写入默认值。</param>
        /// <returns>成功返回 <see cref="SaveLoadStatus.Ok"/>，否则返回具体原因。</returns>
        public static SaveLoadStatus TryRead(ReadOnlySpan<byte> source, out SaveFileHeader header)
        {
            header = default;
            if (source.Length < Size)
            {
                return SaveLoadStatus.Corrupted;
            }

            if (source[0] != Magic0 || source[1] != Magic1 || source[2] != Magic2 || source[3] != Magic3)
            {
                return SaveLoadStatus.Corrupted;
            }

            ushort formatVersion = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(4, 2));
            if (formatVersion == 0)
            {
                return SaveLoadStatus.Corrupted;
            }

            if (formatVersion > CurrentFormatVersion)
            {
                return SaveLoadStatus.UnsupportedVersion;
            }

            ushort payloadVersion = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(6, 2));
            if (payloadVersion == 0)
            {
                return SaveLoadStatus.Corrupted;
            }

            uint sequence = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(8, 4));
            long savedAtUtcTicks = BinaryPrimitives.ReadInt64LittleEndian(source.Slice(12, 8));
            uint rawLength = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(20, 4));
            if (rawLength > MaxPayloadLength)
            {
                return SaveLoadStatus.TooLarge;
            }

            uint payloadCrc32 = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(24, 4));
            SaveFileFlags flags = (SaveFileFlags)source[28];
            if ((flags & SaveFileFlags.Compressed) != 0)
            {
                return SaveLoadStatus.UnsupportedVersion;
            }

            byte codec = source[29];
            if (codec != CodecNone)
            {
                return SaveLoadStatus.UnsupportedVersion;
            }

            header = new SaveFileHeader(
                formatVersion,
                payloadVersion,
                sequence,
                savedAtUtcTicks,
                (int)rawLength,
                payloadCrc32,
                flags,
                codec);
            return SaveLoadStatus.Ok;
        }
    }
}
