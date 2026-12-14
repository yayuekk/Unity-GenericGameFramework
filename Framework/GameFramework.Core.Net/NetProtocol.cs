namespace GameFramework.Net
{
    /// <summary>
    /// 网络协议的固定常量，位于 Core.Net。TCP、KCP、HTTP 三个通道共用同一份帧格式：
    /// HeaderLength(2) + MessageId(2) + BodyLength(4) + Checksum(2) + Body(变长)，
    /// 需要压缩或批量时帧头扩展 6 字节，写入 Flags(1) + Reserved(1) + OriginalLength(4)。
    /// <para>
    /// 层：Core.Net 的公共协议定义，不知道业务消息含义，也不引用 UnityEngine。
    /// </para>
    /// <para>
    /// 寿命与分配：全部是编译期常量，不分配。
    /// </para>
    /// </summary>
    public static class NetProtocol
    {
        /// <summary>
        /// 基础帧头长度，字段依次是头长度、协议号、体长度、校验和。普通消息只写这 10 字节。
        /// </summary>
        public const int HeaderLength = 10;

        /// <summary>
        /// 扩展帧头长度。带压缩或批量标志时头长度字段写 16，10 到 15 字节是标志区。
        /// 只写 10 字节头的老解码器会按头长度字段跳过这 6 字节，仍然能读出帧体。
        /// </summary>
        public const int ExtendedHeaderLength = 16;

        /// <summary>扩展帧头里标志字节的偏移，紧跟在 10 字节基础头之后。</summary>
        public const int FlagsOffset = 10;

        /// <summary>扩展帧头里解压后长度字段的偏移，小端 int32。</summary>
        public const int OriginalLengthOffset = 12;

        /// <summary>保留给批量帧外壳的协议号。业务不得注册或发送这个协议号。</summary>
        public const ushort BatchMessageId = 0xFFFF;

        /// <summary>
        /// 保留给 RPC 信封的协议号。RPC 调用、响应、结束和取消都装在这一种协议号的消息体里，
        /// 由 Runtime 的 <c>RpcModule</c> 按连接再分发给各自的 <see cref="RpcClient"/> 或 <see cref="RpcServer"/>。
        /// 业务不得注册或发送这个协议号。
        /// </summary>
        public const ushort RpcMessageId = 0xFFFE;

        /// <summary>允许的扩展头长度上限，解码时更大的头按未知扩展头跳过。</summary>
        public const int MaxHeaderLength = 256;

        /// <summary>消息体默认上限，1 MiB。通道可以通过选项调小，调大时受 KCP 单消息上限约束。</summary>
        public const int DefaultMaxBodyLength = 1024 * 1024;

        /// <summary>TCP 每次接收使用的默认缓冲区大小，16 KiB。</summary>
        public const int DefaultReceiveBufferSize = 16 * 1024;

        /// <summary>接收队列和发送队列的默认容量。</summary>
        public const int DefaultQueueCapacity = 256;

        /// <summary>保留的无效协议号。注册和发送都拒绝这个值。</summary>
        public const ushort InvalidMessageId = 0;

        /// <summary>不含消息体的最小帧长度。</summary>
        public const int MinFrameLength = HeaderLength;
    }
}
