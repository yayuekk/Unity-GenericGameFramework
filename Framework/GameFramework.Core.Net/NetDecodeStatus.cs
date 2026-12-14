namespace GameFramework.Net
{
    /// <summary>
    /// 一次喂数据之后的解码结果，位于 Core.Net。
    /// <para>
    /// 寿命与分配：值类型枚举，不分配。
    /// </para>
    /// </summary>
    public enum NetDecodeStatus : byte
    {
        /// <summary>数据合法，已经解出全部可解的帧；剩余数据还不构成完整帧。</summary>
        Ok = 0,

        /// <summary>数据合法，但还不构成完整帧，等待后续字节。</summary>
        NeedMore = 1,

        /// <summary>至少一帧校验和不匹配。该帧被丢弃，后面的帧继续尝试解码。</summary>
        ChecksumError = 2,

        /// <summary>头长度、体长度或缓冲上限非法，解码器已经重置，连接不应继续使用。</summary>
        ProtocolError = 3,
    }
}
