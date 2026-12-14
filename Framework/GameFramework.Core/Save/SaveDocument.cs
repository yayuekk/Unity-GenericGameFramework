using System;

namespace GameFramework.Save
{
    /// <summary>
    /// 一份完整存档的业务内容，位于 Core。根分节下按模块划分若干顶层分节，每个分节可以继续嵌套。
    /// 文件头里的格式版本和槽位信息不在这里，这里只保存业务数据。
    /// <para>
    /// 职责：持有分节树和业务档版本号，给 C# 分节编解码器和 Lua 桥读写用；不负责文件、校验、加密和槽位。
    /// 那些由 <see cref="SaveFileCodec"/> 和 Runtime 的存档模块完成。
    /// </para>
    /// <para>
    /// 寿命：一份文档对应一次存档或读档，读完写完即不可达，属于冷路径分配。根分节随文档一起创建，
    /// 子分节在第一次写入时创建；<see cref="Clear"/> 保留容量，需要重复提交同一份文档时可以复用。
    /// </para>
    /// <para>
    /// 线程：只在主拍读写。交给异步写操作后调用方不得再改，直到主拍收到完成回调。
    /// </para>
    /// </summary>
    public sealed class SaveDocument
    {
        /// <summary>业务档版本号。由业务自己维护，读档时用于选择迁移链，和文件格式版本无关。</summary>
        private int _payloadVersion;

        /// <summary>根分节。名字为空字符串，创建后一直由本文档持有。</summary>
        private readonly SaveSection _root;

        /// <summary>
        /// 创建一份空文档并建立根分节。构造属于冷路径分配。
        /// </summary>
        /// <param name="payloadVersion">业务档版本号，必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="payloadVersion"/> 小于等于 0。</exception>
        public SaveDocument(int payloadVersion = 1)
        {
            if (payloadVersion <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(payloadVersion));
            }

            _payloadVersion = payloadVersion;
            _root = new SaveSection(string.Empty);
        }

        /// <summary>
        /// 业务档版本号，必须大于 0。读档时由文件头写入，业务据此判断要不要跑迁移。
        /// 写档时由业务或分节编解码器设置。
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">赋值为小于等于 0。</exception>
        public int PayloadVersion
        {
            get { return _payloadVersion; }
            set
            {
                if (value <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                _payloadVersion = value;
            }
        }

        /// <summary>根分节。只读引用，增删顶层分节通过本文档的方法完成。</summary>
        public SaveSection Root
        {
            get { return _root; }
        }

        /// <summary>顶层分节数量。</summary>
        public int SectionCount
        {
            get { return _root.ChildCount; }
        }

        /// <summary>
        /// 取顶层分节，不存在时创建。业务第一次写某个模块的数据时用这个方法开分节。
        /// </summary>
        /// <param name="name">顶层分节名，不得为 null 或空。</param>
        /// <returns>已存在的或新建的分节，归本文档所有。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        /// <exception cref="ArgumentException">名字为空或过长。</exception>
        public SaveSection GetOrAddSection(string name)
        {
            return _root.GetOrAddChild(name);
        }

        /// <summary>取顶层分节，不存在时返回 null。</summary>
        /// <param name="name">顶层分节名，不得为 null。</param>
        /// <returns>分节或 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        public SaveSection? GetSection(string name)
        {
            return _root.GetChild(name);
        }

        /// <summary>取顶层分节，不存在时返回 false。</summary>
        /// <param name="name">顶层分节名，不得为 null。</param>
        /// <param name="section">找到时写入分节，否则写入 null。</param>
        /// <returns>存在返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        public bool TryGetSection(string name, out SaveSection? section)
        {
            section = GetSection(name);
            return section != null;
        }

        /// <summary>移除一个顶层分节。只摘引用，需要回收内容时先自己清空。</summary>
        /// <param name="name">顶层分节名，不得为 null。</param>
        /// <returns>确实移除返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        public bool RemoveSection(string name)
        {
            return _root.RemoveChild(name);
        }

        /// <summary>清空全部分节内容，保留根分节和字典容量。版本号不变。</summary>
        public void Clear()
        {
            _root.Clear();
        }
    }
}
