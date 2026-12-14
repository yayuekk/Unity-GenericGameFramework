namespace GameFramework.Save
{
    /// <summary>
    /// 存档文件读取或解码的结果，位于 Core。同步和异步读档都返回它，调用方按值判断，不需要解析错误文本。
    /// <para>
    /// 层：Core 存档原语，由 <see cref="SaveFileCodec"/> 产出，Runtime 存档模块原样向上转发。
    /// </para>
    /// <para>
    /// 线程：纯值定义，任意线程可读，不分配。
    /// </para>
    /// </summary>
    public enum SaveLoadStatus
    {
        /// <summary>读取并解析成功。</summary>
        Ok = 0,

        /// <summary>槽位文件不存在，通常是新档或已经删除。</summary>
        NotFound = 1,

        /// <summary>文件存在但内容不可信：魔数错误、长度不符、校验或 MAC 不通过、结构损坏。</summary>
        Corrupted = 2,

        /// <summary>文件系统读写失败：没有权限、目录不可写、文件被占用。</summary>
        IoError = 3,

        /// <summary>文件或文档超过配置的长度上限。</summary>
        TooLarge = 4,

        /// <summary>槽位名不合法：为空、过长或含有路径分隔符等保留字符。</summary>
        InvalidSlot = 5,

        /// <summary>文件格式版本高于当前程序支持的版本，通常是降级运行旧包。</summary>
        UnsupportedVersion = 6,

        /// <summary>模块已经关闭或读档队列已满，本次操作没有执行。</summary>
        Unavailable = 7,
    }
}
