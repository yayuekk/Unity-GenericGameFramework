using System;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档文件头里的能力标志，位于 Core。解码方按位判断存档体经过了哪些处理。
    /// <para>
    /// 层：Core 存档原语，只出现在文件头第 28 字节，不进配置也不进 Lua。
    /// </para>
    /// <para>
    /// 线程：纯值定义，任意线程可读，不分配。
    /// </para>
    /// </summary>
    [Flags]
    public enum SaveFileFlags : byte
    {
        /// <summary>没有任何额外处理，体是明文文档。</summary>
        None = 0,

        /// <summary>体做过异或混淆，解码前要先用同一密钥和文件头参数还原。</summary>
        Obfuscated = 1,

        /// <summary>体做过压缩。第一版不写这个标志，为后续压缩保留。</summary>
        Compressed = 2,
    }
}
