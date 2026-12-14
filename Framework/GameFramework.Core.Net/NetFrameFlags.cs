namespace GameFramework.Net
{
    /// <summary>
    /// 已编码帧的标志位，位于 Core.Net。写在扩展帧头第 10 字节，低两位分别是压缩和批量；
    /// 没有标志时通道只写 10 字节基础帧头，省掉扩展的 6 字节。
    /// <para>
    /// 层：Core.Net 的协议定义。取值必须与 <see cref="NetFrameDecoder"/> 的校验一致。
    /// </para>
    /// <para>
    /// 寿命与分配：枚举，值类型，不分配。
    /// </para>
    /// </summary>
    [System.Flags]
    public enum NetFrameFlags : byte
    {
        /// <summary>普通帧，帧体就是一条 Protobuf 消息，帧头 10 字节。</summary>
        None = 0,

        /// <summary>帧体是压缩后的字节，解压后长度记录在扩展帧头的 OriginalLength 字段。</summary>
        Compressed = 1,

        /// <summary>帧体是批量包，先记录消息条数，再逐条记录协议号、变长长度和消息体。</summary>
        Batched = 2,
    }
}
