using System;
using GameFramework.Save;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 一个存档槽位的摘要，位于 Runtime。只来自文件头，不需要反序列化整份文档，供读档界面列槽位用。
    /// <para>
    /// 职责：把槽位名、写入序号、业务档版本、保存时间、文件字节数和状态装在一起。两个轮换文件里
    /// 取序号最大且能解析出头部的那个；两个都坏时 <see cref="Status"/> 是 <see cref="SaveLoadStatus.Corrupted"/>。
    /// </para>
    /// <para>
    /// 寿命与分配：只读结构体，但 <see cref="Slot"/> 持有字符串引用，字符串来自调用方的槽位名，
    /// 由存档模块在每次列槽位时分配，属于冷路径。
    /// </para>
    /// <para>
    /// 线程：纯值类型，任意线程可读。
    /// </para>
    /// </summary>
    public readonly struct SaveSlotInfo
    {
        /// <summary>槽位名。由调用方传入，读档界面直接显示或映射成本地化文本。</summary>
        private readonly string _slot;

        /// <summary>写入序号，同一槽位每次保存递增；损坏或空槽为 0。</summary>
        private readonly uint _sequence;

        /// <summary>文件头里的业务档版本；损坏或空槽为 0。</summary>
        private readonly int _payloadVersion;

        /// <summary>保存时刻的 UTC 时间；损坏或空槽为 <see cref="DateTime.MinValue"/>。</summary>
        private readonly DateTime _savedAtUtc;

        /// <summary>文件的字节数；损坏或空槽为 0。</summary>
        private readonly int _byteLength;

        /// <summary>读取摘要的结果。只有 <see cref="SaveLoadStatus.Ok"/> 时其余字段可信。</summary>
        private readonly SaveLoadStatus _status;

        /// <summary>
        /// 创建槽位摘要。只由存档模块在列槽位或查询单槽信息时调用。
        /// </summary>
        /// <param name="slot">槽位名，不得为 null。</param>
        /// <param name="sequence">写入序号。</param>
        /// <param name="payloadVersion">业务档版本。</param>
        /// <param name="savedAtUtc">保存时刻的 UTC 时间。</param>
        /// <param name="byteLength">文件字节数。</param>
        /// <param name="status">读取摘要的结果。</param>
        internal SaveSlotInfo(
            string slot,
            uint sequence,
            int payloadVersion,
            DateTime savedAtUtc,
            int byteLength,
            SaveLoadStatus status)
        {
            _slot = slot;
            _sequence = sequence;
            _payloadVersion = payloadVersion;
            _savedAtUtc = savedAtUtc;
            _byteLength = byteLength;
            _status = status;
        }

        /// <summary>槽位名。</summary>
        public string Slot
        {
            get { return _slot; }
        }

        /// <summary>写入序号。</summary>
        public uint Sequence
        {
            get { return _sequence; }
        }

        /// <summary>业务档版本。</summary>
        public int PayloadVersion
        {
            get { return _payloadVersion; }
        }

        /// <summary>保存时刻的 UTC 时间，本地显示时再转换成玩家时区。</summary>
        public DateTime SavedAtUtc
        {
            get { return _savedAtUtc; }
        }

        /// <summary>文件字节数，含文件头和 MAC。</summary>
        public int ByteLength
        {
            get { return _byteLength; }
        }

        /// <summary>读取摘要的结果。</summary>
        public SaveLoadStatus Status
        {
            get { return _status; }
        }

        /// <summary>摘要是否可信。只有 <see cref="SaveLoadStatus.Ok"/> 时为 true。</summary>
        public bool IsValid
        {
            get { return _status == SaveLoadStatus.Ok; }
        }
    }
}
