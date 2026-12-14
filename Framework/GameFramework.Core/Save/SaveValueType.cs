namespace GameFramework.Save
{
    /// <summary>
    /// 存档文档里一个值的类型标签，位于 Core。编码进文件时占一个字节，解码时先读它再决定后续字节长度。
    /// <para>
    /// 层：Core 存档原语。只被 <see cref="SaveSection"/> 和文档编解码使用，不进网络帧，也不出现在 Lua 绑定里。
    /// </para>
    /// <para>
    /// 线程：纯值定义，任意线程可读，不分配。
    /// </para>
    /// </summary>
    public enum SaveValueType : byte
    {
        /// <summary>没有值。只用于内部占位，不会写进文件。</summary>
        None = 0,

        /// <summary>32 位有符号整数。文件里按 ZigZag 变长编码。</summary>
        Int = 1,

        /// <summary>64 位有符号整数。文件里按 ZigZag 变长编码。</summary>
        Long = 2,

        /// <summary>单精度浮点。文件里固定 4 字节小端。</summary>
        Float = 3,

        /// <summary>双精度浮点。文件里固定 8 字节小端。</summary>
        Double = 4,

        /// <summary>布尔值。文件里按 0 或 1 的 ZigZag 变长编码。</summary>
        Bool = 5,

        /// <summary>UTF-8 文本。文件里是长度前缀加字节。</summary>
        String = 6,

        /// <summary>原始字节。文件里是长度前缀加字节，不经过文本编码。</summary>
        Bytes = 7,
    }
}
