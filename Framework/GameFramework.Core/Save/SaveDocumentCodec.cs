using System;
using System.Collections.Generic;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档文档编解码，位于 Core。把 <see cref="SaveDocument"/> 与它会话树编码成一段二进制，或反向还原。
    /// 键和子分节在编码前按序数排序，同一份文档每次编码结果一致，便于比对和自检。
    /// <para>
    /// 职责：只做文档体。文件头、校验、混淆和槽位由 <see cref="SaveFileCodec"/> 处理；版本号由文件头携带，
    /// 不在体里重复。解码遇到任何越界、超限或未知类型只返回 false，不抛异常。
    /// </para>
    /// <para>
    /// 寿命与分配：编码时创建写入器和按键排序的临时列表，解码时创建文档与分节，全部属于冷路径分配；
    /// 解码出的文档归调用方所有，失败时不返回半成品。
    /// </para>
    /// <para>
    /// 线程：只在调用它的线程上运行，没有锁。存档读写时整个编解码在工作线程完成。
    /// </para>
    /// </summary>
    public static class SaveDocumentCodec
    {
        /// <summary>分节最大嵌套层数。解码超过这个层数按格式错误拒绝，避免恶意文件撑爆调用栈。</summary>
        public const int MaxSectionDepth = 32;

        /// <summary>单个分节允许的最大值数量。解码超过按格式错误拒绝。</summary>
        public const int MaxValuesPerSection = 4096;

        /// <summary>单个分节允许的最大子分节数量。解码超过按格式错误拒绝。</summary>
        public const int MaxChildrenPerSection = 1024;

        /// <summary>
        /// 把文档编码成字节。根分节名和版本号不写进体，版本号由文件头携带。
        /// </summary>
        /// <param name="document">待编码文档，不得为 null；调用方保留所有权。</param>
        /// <param name="maxBytes">体长度上限，必须大于 0，超过时返回 false。</param>
        /// <param name="buffer">编码结果；失败时为 null。数组可能大于 <paramref name="length"/>。</param>
        /// <param name="length">实际写入的字节数；失败时为 0。</param>
        /// <returns>编码成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> 小于等于 0。</exception>
        public static bool TryEncode(SaveDocument document, int maxBytes, out byte[]? buffer, out int length)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (maxBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            buffer = null;
            length = 0;

            SaveBuffer writer = new SaveBuffer(maxBytes < 4096 ? maxBytes : 4096);
            if (!TryWriteSection(writer, document.Root, 0, maxBytes))
            {
                return false;
            }

            buffer = writer.Buffer;
            length = writer.Length;
            return true;
        }

        /// <summary>
        /// 从字节还原文档。版本号先按 1 创建，调用方读到文件头后再写 <see cref="SaveDocument.PayloadVersion"/>。
        /// </summary>
        /// <param name="source">文档体字节，不得包含文件头、校验和混淆。</param>
        /// <param name="maxBytes">允许的最大体长度，必须大于 0。</param>
        /// <param name="document">解码出的文档；失败时为 null。归调用方所有。</param>
        /// <returns>解码成功返回 true。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> 小于等于 0。</exception>
        public static bool TryDecode(ReadOnlySpan<byte> source, int maxBytes, out SaveDocument? document)
        {
            if (maxBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            document = null;
            if (source.Length == 0 || source.Length > maxBytes)
            {
                return false;
            }

            SaveBufferReader reader = new SaveBufferReader(source);
            SaveDocument result = new SaveDocument(1);
            if (!TryReadSectionInto(ref reader, result.Root, 0))
            {
                return false;
            }

            if (!reader.IsAtEnd)
            {
                return false;
            }

            document = result;
            return true;
        }

        /// <summary>
        /// 递归写出一个分节：名字、值、子分节。值先按类型写出，再按键排序，保证输出稳定。
        /// </summary>
        /// <param name="writer">目标写入器，不得为 null。</param>
        /// <param name="section">待写分节，不得为 null。</param>
        /// <param name="depth">当前层数，根分节为 0。</param>
        /// <param name="maxBytes">体长度上限。</param>
        /// <returns>写入成功返回 true。</returns>
        private static bool TryWriteSection(SaveBuffer writer, SaveSection section, int depth, int maxBytes)
        {
            if (depth >= MaxSectionDepth)
            {
                return false;
            }

            List<string> names = new List<string>(section.ValueCount > 0 ? section.ValueCount : 4);
            section.CopyKeys(names);
            names.Sort(StringComparer.Ordinal);

            writer.WriteString(section.Name);
            writer.WriteVarint((ulong)names.Count);
            for (int i = 0; i < names.Count; i++)
            {
                string key = names[i];
                SaveValue entry;
                if (!section.TryGetValue(key, out entry) || entry.Type == SaveValueType.None)
                {
                    return false;
                }

                if (!TryWriteValue(writer, key, entry))
                {
                    return false;
                }
            }

            List<string> childNames = new List<string>(section.ChildCount > 0 ? section.ChildCount : 4);
            section.CopyChildNames(childNames);
            childNames.Sort(StringComparer.Ordinal);

            writer.WriteVarint((ulong)childNames.Count);
            for (int i = 0; i < childNames.Count; i++)
            {
                SaveSection? child = section.GetChild(childNames[i]);
                if (child == null || !TryWriteSection(writer, child, depth + 1, maxBytes))
                {
                    return false;
                }
            }

            return writer.Length <= maxBytes;
        }

        /// <summary>
        /// 写出一个值：类型字节、键名，再按类型写负载。
        /// </summary>
        /// <param name="writer">目标写入器，不得为 null。</param>
        /// <param name="key">键名，必须已经通过分节校验。</param>
        /// <param name="entry">待写条目，类型不得为 None。</param>
        /// <returns>写入成功返回 true。</returns>
        private static bool TryWriteValue(SaveBuffer writer, string key, SaveValue entry)
        {
            writer.WriteByte((byte)entry.Type);
            writer.WriteString(key);

            switch (entry.Type)
            {
                case SaveValueType.Int:
                case SaveValueType.Long:
                case SaveValueType.Bool:
                    writer.WriteZigZag(entry.Integer);
                    return true;

                case SaveValueType.Float:
                    writer.WriteFloat((float)entry.Number);
                    return true;

                case SaveValueType.Double:
                    writer.WriteDouble(entry.Number);
                    return true;

                case SaveValueType.String:
                    writer.WriteString(entry.Text ?? string.Empty);
                    return true;

                case SaveValueType.Bytes:
                {
                    byte[] bytes = entry.Bytes ?? Array.Empty<byte>();
                    writer.WriteVarint((ulong)bytes.Length);
                    writer.WriteRaw(bytes);
                    return true;
                }

                default:
                    return false;
            }
        }

        /// <summary>
        /// 读取根分节：先读名字并和根分节比对，再把值和子分节读进目标分节。解码失败时目标分节可能已经写入
        /// 部分内容，但整个文档会被丢弃，不会再交给上层。
        /// </summary>
        /// <param name="reader">读取器，按引用传递以保持偏移。</param>
        /// <param name="target">目标分节，不得为 null。</param>
        /// <param name="depth">当前层数，根分节为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        private static bool TryReadSectionInto(ref SaveBufferReader reader, SaveSection target, int depth)
        {
            if (depth >= MaxSectionDepth)
            {
                return false;
            }

            string name;
            if (!reader.TryReadString(SaveSection.MaxNameLength * 4, out name))
            {
                return false;
            }

            if (!string.Equals(name, target.Name, StringComparison.Ordinal))
            {
                return false;
            }

            return TryReadSectionBody(ref reader, target, depth);
        }

        /// <summary>
        /// 读取分节体和子分节。分节名已经由调用方读过，这里不再重复读，写侧每个分节也只写一次名字。
        /// </summary>
        /// <param name="reader">读取器，按引用传递以保持偏移。</param>
        /// <param name="target">目标分节，不得为 null。</param>
        /// <param name="depth">当前层数，根分节为 0。</param>
        /// <returns>读取成功返回 true。</returns>
        private static bool TryReadSectionBody(ref SaveBufferReader reader, SaveSection target, int depth)
        {
            ulong valueCount;
            if (!reader.TryReadVarint(out valueCount) || valueCount > MaxValuesPerSection)
            {
                return false;
            }

            for (ulong i = 0; i < valueCount; i++)
            {
                byte rawType;
                string key;
                if (!reader.TryReadByte(out rawType) ||
                    !reader.TryReadString(SaveSection.MaxNameLength * 4, out key))
                {
                    return false;
                }

                SaveValue entry;
                if (!TryReadValue(ref reader, rawType, out entry))
                {
                    return false;
                }

                if (target.ContainsKey(key))
                {
                    return false;
                }

                target.SetValue(key, entry);
            }

            ulong childCount;
            if (!reader.TryReadVarint(out childCount) || childCount > MaxChildrenPerSection)
            {
                return false;
            }

            for (ulong i = 0; i < childCount; i++)
            {
                string childName;
                if (!reader.TryReadString(SaveSection.MaxNameLength * 4, out childName))
                {
                    return false;
                }

                if (childName.Length == 0 || target.GetChild(childName) != null)
                {
                    return false;
                }

                SaveSection child = target.GetOrAddChild(childName);
                if (!TryReadSectionBody(ref reader, child, depth + 1))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 读取一个值的负载并填进条目。未知类型、长度超限或越界时返回 false。
        /// </summary>
        /// <param name="reader">读取器，按引用传递以保持偏移。</param>
        /// <param name="rawType">已读到的类型字节。</param>
        /// <param name="entry">读出的条目；失败时为默认条目。</param>
        /// <returns>读取成功返回 true。</returns>
        private static bool TryReadValue(ref SaveBufferReader reader, byte rawType, out SaveValue entry)
        {
            entry = default;
            SaveValueType type = (SaveValueType)rawType;
            switch (type)
            {
                case SaveValueType.Int:
                case SaveValueType.Long:
                case SaveValueType.Bool:
                {
                    long value;
                    if (!reader.TryReadZigZag(out value))
                    {
                        return false;
                    }

                    if (type == SaveValueType.Int && (value < int.MinValue || value > int.MaxValue))
                    {
                        return false;
                    }

                    if (type == SaveValueType.Bool && value != 0L && value != 1L)
                    {
                        return false;
                    }

                    entry.Type = type;
                    entry.Integer = value;
                    return true;
                }

                case SaveValueType.Float:
                {
                    float value;
                    if (!reader.TryReadFloat(out value))
                    {
                        return false;
                    }

                    entry.Type = type;
                    entry.Number = value;
                    return true;
                }

                case SaveValueType.Double:
                {
                    double value;
                    if (!reader.TryReadDouble(out value))
                    {
                        return false;
                    }

                    entry.Type = type;
                    entry.Number = value;
                    return true;
                }

                case SaveValueType.String:
                {
                    string value;
                    if (!reader.TryReadString(MaxStringValueBytes, out value))
                    {
                        return false;
                    }

                    entry.Type = type;
                    entry.Text = value;
                    return true;
                }

                case SaveValueType.Bytes:
                {
                    byte[]? value;
                    if (!reader.TryReadBytes(MaxBytesValueLength, out value))
                    {
                        return false;
                    }

                    entry.Type = type;
                    entry.Bytes = value;
                    return true;
                }

                default:
                    return false;
            }
        }

        /// <summary>单个文本值允许的最大 UTF-8 字节数。</summary>
        private const int MaxStringValueBytes = 1024 * 1024;

        /// <summary>单个字节值允许的最大长度。</summary>
        private const int MaxBytesValueLength = 4 * 1024 * 1024;
    }
}
