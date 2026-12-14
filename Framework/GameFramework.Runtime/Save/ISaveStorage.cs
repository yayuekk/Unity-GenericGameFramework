using System.Collections.Generic;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 存档文件存储端口，位于 Runtime。存档模块只通过它读写槽位文件，不直接调用 <c>System.IO</c>，
    /// 这样 Android、iOS、鸿蒙的目录差异和测试用的内存实现都收在实现类里。
    /// <para>
    /// 职责：按文件名做存在判断、整文件读写、前缀读取、删除和列表。不负责槽位轮换、校验、加密和文档编解码，
    /// 那些由 <see cref="SaveModule"/> 与 Core 的存档编解码完成。
    /// </para>
    /// <para>
    /// 寿命：由存档模块在启动期创建并持有，模块不释放实现；实现内部的目录句柄和缓冲由实现自己管理。
    /// 默认实现 <see cref="FileSaveStorage"/> 在构造时创建目录，属于启动期长生命分配。
    /// </para>
    /// <para>
    /// 线程：读写会被工作线程调用，实现必须自己保证线程安全。所有失败都以返回 false 表示，不抛异常，
    /// 由调用方决定写什么日志。文件名是相对目录的文件名，不含路径分隔符。
    /// </para>
    /// </summary>
    public interface ISaveStorage
    {
        /// <summary>存档目录的绝对路径。启动期算好，之后只读。</summary>
        string DirectoryPath { get; }

        /// <summary>目录是否可用。构造时创建目录失败会置为 false，此时所有写入都返回 false。</summary>
        bool IsAvailable { get; }

        /// <summary>判断文件是否存在。任意线程可调用，不分配。</summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <returns>存在返回 true。</returns>
        bool Exists(string fileName);

        /// <summary>
        /// 读取整个文件。文件长度超过上限时返回 false，不会为其分配内存。
        /// </summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="maxBytes">允许读取的最大字节数，必须大于 0。</param>
        /// <param name="data">读到的字节；失败时为 null。归调用方所有。</param>
        /// <returns>读取成功返回 true。</returns>
        bool TryRead(string fileName, int maxBytes, out byte[]? data);

        /// <summary>
        /// 只读取文件开头指定字节数，用于读文件头而不加载整个存档。
        /// </summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="length">要读取的字节数，必须大于 0；文件更短时返回实际读到的部分。</param>
        /// <param name="data">读到的字节；文件不存在或读失败时为 null。归调用方所有。</param>
        /// <returns>至少读到 1 个字节时返回 true。</returns>
        bool TryReadPrefix(string fileName, int length, out byte[]? data);

        /// <summary>
        /// 写入整个文件并落盘。实现必须在返回前完成刷盘，避免掉电后留下半截文件。
        /// 写入失败时目标文件可能已被截断，所以存档模块只会写到 A/B 里较旧的那个。
        /// </summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="data">要写入的字节，不得为 null。归调用方所有。</param>
        /// <param name="length">要写入的字节数，不得超过 <paramref name="data"/> 的长度。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        bool TryWrite(string fileName, byte[] data, int length);

        /// <summary>删除文件。文件不存在视为成功。</summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <returns>删除成功或文件本来就不存在返回 true。</returns>
        bool TryDelete(string fileName);

        /// <summary>
        /// 列出目录下的全部文件名（不含路径）。调用方负责过滤槽位后缀，列表先清空。
        /// </summary>
        /// <param name="destination">目标列表，不得为 null。</param>
        void ListFileNames(List<string> destination);

        /// <summary>取文件长度。文件不存在或读取属性失败时返回 false。</summary>
        /// <param name="fileName">相对文件名，不得为 null。</param>
        /// <param name="length">文件字节数；失败时为 0。</param>
        /// <returns>取到长度返回 true。</returns>
        bool TryGetLength(string fileName, out long length);
    }
}
