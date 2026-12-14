using System;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档文件编解码，位于 Core。把文档编成「32 字节文件头 + 体 + 16 字节 MAC」的完整文件，或反向校验并还原。
    /// <para>
    /// 职责：串起文档编解码、CRC、混淆和 MAC。解码顺序固定为「结构 → MAC → 还原混淆 → CRC → 文档」，
    /// 任何一步失败都返回具体 <see cref="SaveLoadStatus"/>，不抛异常、不返回半成品。
    /// MAC 覆盖文件头和体，所以改文件头（序号、时间、版本）同样会被发现。
    /// </para>
    /// <para>
    /// 寿命与分配：编码时为体和成文件分配数组；解码时尽量复用调用方读出的数组，只有需要还原混淆时才复制体。
    /// 全部属于冷路径分配。返回的文件归调用方所有。
    /// </para>
    /// <para>
    /// 线程：只在调用它的线程上运行，没有锁。存档读写时整个编解码在工作线程完成。
    /// </para>
    /// </summary>
    public static class SaveFileCodec
    {
        /// <summary>文件尾 MAC 的字节数。取 SHA-256 摘要的前 16 字节。</summary>
        public const int MacSize = 16;

        /// <summary>文件最小长度：文件头加 MAC，没有体。</summary>
        public const int MinFileSize = SaveFileHeader.Size + MacSize;

        /// <summary>
        /// 把文档编码成完整文件。
        /// </summary>
        /// <param name="document">待保存文档，不得为 null；调用方保留所有权。</param>
        /// <param name="sequence">写入序号，写进文件头；同一槽位每次保存应递增。</param>
        /// <param name="savedAtUtcTicks">保存时刻的 UTC 刻度，写进文件头，同时参与混淆密钥流。</param>
        /// <param name="key">MAC 和混淆用的密钥，可为空；为空时 MAC 不可防重算，只用于发现随机损坏。</param>
        /// <param name="obfuscate">是否对体做异或混淆。</param>
        /// <param name="maxBytes">整个文件（含头和 MAC）的长度上限，必须大于等于 48。</param>
        /// <param name="file">编码结果；失败时为 null。数组长度可能大于 <paramref name="length"/>。</param>
        /// <param name="length">实际文件字节数；失败时为 0。</param>
        /// <returns>编码成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> 小于 48。</exception>
        public static bool TryEncode(
            SaveDocument document,
            uint sequence,
            long savedAtUtcTicks,
            ReadOnlySpan<byte> key,
            bool obfuscate,
            int maxBytes,
            out byte[]? file,
            out int length)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (maxBytes < MinFileSize)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            file = null;
            length = 0;

            int payloadVersion = document.PayloadVersion;
            if (payloadVersion <= 0 || payloadVersion > ushort.MaxValue)
            {
                return false;
            }

            int bodyLimit = maxBytes - MinFileSize;
            byte[]? body;
            int bodyLength;
            if (!SaveDocumentCodec.TryEncode(document, bodyLimit, out body, out bodyLength) || body == null)
            {
                return false;
            }

            int total = SaveFileHeader.Size + bodyLength + MacSize;
            if (total > maxBytes)
            {
                return false;
            }

            byte[] result = new byte[total];
            uint crc = SaveCrc32.Compute(new ReadOnlySpan<byte>(body, 0, bodyLength));
            SaveFileFlags flags = obfuscate ? SaveFileFlags.Obfuscated : SaveFileFlags.None;
            SaveFileHeader header = new SaveFileHeader(
                SaveFileHeader.CurrentFormatVersion,
                (ushort)payloadVersion,
                sequence,
                savedAtUtcTicks,
                bodyLength,
                crc,
                flags,
                SaveFileHeader.CodecNone);

            SaveFileHeader.Write(header, result);
            new ReadOnlySpan<byte>(body, 0, bodyLength).CopyTo(new Span<byte>(result, SaveFileHeader.Size, bodyLength));

            if (obfuscate)
            {
                SaveCipher.Apply(key, sequence, savedAtUtcTicks, new Span<byte>(result, SaveFileHeader.Size, bodyLength));
            }

            Span<byte> mac = stackalloc byte[SaveSha256.HashSize];
            SaveSha256.Compute2(key, new ReadOnlySpan<byte>(result, 0, SaveFileHeader.Size + bodyLength), mac);
            mac.Slice(0, MacSize).CopyTo(new Span<byte>(result, SaveFileHeader.Size + bodyLength, MacSize));

            file = result;
            length = total;
            return true;
        }

        /// <summary>
        /// 校验并还原一份完整存档文件。只有返回 <see cref="SaveLoadStatus.Ok"/> 时才会给出文档。
        /// </summary>
        /// <param name="file">文件全部字节，归调用方所有。</param>
        /// <param name="key">MAC 和混淆用的密钥，必须和写入时一致。</param>
        /// <param name="maxBytes">允许的最大文件长度，必须大于 0。</param>
        /// <param name="document">还原出的文档；失败时为 null。归调用方所有。</param>
        /// <param name="header">解析出的文件头；失败时为默认值。</param>
        /// <returns>成功返回 <see cref="SaveLoadStatus.Ok"/>，否则返回具体原因。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> 小于等于 0。</exception>
        public static SaveLoadStatus TryDecode(
            ReadOnlySpan<byte> file,
            ReadOnlySpan<byte> key,
            int maxBytes,
            out SaveDocument? document,
            out SaveFileHeader header)
        {
            if (maxBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            document = null;
            header = default;

            if (file.Length > maxBytes)
            {
                return SaveLoadStatus.TooLarge;
            }

            if (file.Length < MinFileSize)
            {
                return SaveLoadStatus.Corrupted;
            }

            SaveLoadStatus headerStatus = SaveFileHeader.TryRead(file, out header);
            if (headerStatus != SaveLoadStatus.Ok)
            {
                return headerStatus;
            }

            int payloadLength = header.PayloadLength;
            if (payloadLength < 0 || SaveFileHeader.Size + payloadLength + MacSize != file.Length)
            {
                return SaveLoadStatus.Corrupted;
            }

            Span<byte> mac = stackalloc byte[SaveSha256.HashSize];
            SaveSha256.Compute2(key, file.Slice(0, SaveFileHeader.Size + payloadLength), mac);
            if (!FixedTimeEquals(mac.Slice(0, MacSize), file.Slice(SaveFileHeader.Size + payloadLength, MacSize)))
            {
                return SaveLoadStatus.Corrupted;
            }

            ReadOnlySpan<byte> payload = default;
            byte[]? copied = null;
            if ((header.Flags & SaveFileFlags.Obfuscated) != 0)
            {
                copied = new byte[payloadLength];
                file.Slice(SaveFileHeader.Size, payloadLength).CopyTo(copied);
                SaveCipher.Apply(key, header.Sequence, header.SavedAtUtcTicks, copied);
                payload = copied;
            }
            else
            {
                payload = file.Slice(SaveFileHeader.Size, payloadLength);
            }

            if (SaveCrc32.Compute(payload) != header.PayloadCrc32)
            {
                return SaveLoadStatus.Corrupted;
            }

            SaveDocument? decoded;
            if (!SaveDocumentCodec.TryDecode(payload, payloadLength, out decoded) || decoded == null)
            {
                return SaveLoadStatus.Corrupted;
            }

            decoded.PayloadVersion = header.PayloadVersion;
            document = decoded;
            return SaveLoadStatus.Ok;
        }

        /// <summary>
        /// 只用文件开头的 32 字节解析文件头，用于读档界面列出槽位，不校验 MAC 和 CRC。
        /// </summary>
        /// <param name="file">文件开头至少 32 字节，归调用方所有。</param>
        /// <param name="header">解析出的文件头；失败时为默认值。</param>
        /// <returns>成功返回 <see cref="SaveLoadStatus.Ok"/>，否则返回具体原因。</returns>
        public static SaveLoadStatus TryReadHeader(ReadOnlySpan<byte> file, out SaveFileHeader header)
        {
            return SaveFileHeader.TryRead(file, out header);
        }

        /// <summary>
        /// 定长比较两段字节，长度不同直接返回 false，长度相同时遍历全部字节，避免按首个不同字节提前返回。
        /// </summary>
        /// <param name="left">左区间，归调用方所有。</param>
        /// <param name="right">右区间，归调用方所有。</param>
        /// <returns>长度和内容都相同返回 true。</returns>
        private static bool FixedTimeEquals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
        {
            if (left.Length != right.Length)
            {
                return false;
            }

            int difference = 0;
            for (int i = 0; i < left.Length; i++)
            {
                difference |= left[i] ^ right[i];
            }

            return difference == 0;
        }
    }
}
