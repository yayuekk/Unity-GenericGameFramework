namespace GameFramework.Net
{
    /// <summary>
    /// RPC 层的常量，位于 Core.Net。所有 RPC 帧都复用 <see cref="NetProtocol.RpcMessageId"/> 这一种协议号，
    /// 消息体是 Protobuf 线格式的 RPC 信封；信封里的调用号和信封类型负责把同一条连接上的并发调用分开。
    /// <para>
    /// 层：Core.Net 的公共协议定义，不知道业务方法含义，也不引用 UnityEngine。
    /// </para>
    /// <para>
    /// 寿命与分配：全部是编译期常量，不分配。
    /// </para>
    /// </summary>
    public static class RpcProtocol
    {
        /// <summary>RPC 帧使用的协议号，等于 <see cref="NetProtocol.RpcMessageId"/>，业务不得占用。</summary>
        public const ushort MessageId = NetProtocol.RpcMessageId;

        /// <summary>方法路径的最大字符数。路径形如 <c>/package.Service/Method</c>。</summary>
        public const int MaxPathLength = 255;

        /// <summary>状态说明的最大 UTF-8 字节数，超过按协议错误拒绝，避免错误路径无限放大内存。</summary>
        public const int MaxStatusMessageBytes = 4096;

        /// <summary>一个客户端同时存在的调用上限的默认值。</summary>
        public const int DefaultClientCallCapacity = 64;

        /// <summary>一条服务器连接同时存在的调用上限的默认值。</summary>
        public const int DefaultServerCallCapacity = 64;

        /// <summary>服务器同时保存的连接数上限默认值。</summary>
        public const int DefaultServerConnectionCapacity = 32;

        /// <summary>服务器可注册的方法处理器数量上限默认值。</summary>
        public const int DefaultHandlerCapacity = 128;

        /// <summary>客户端默认超时秒数，0 表示不在本地计时。业务可以按调用覆盖。</summary>
        public const double DefaultTimeoutSeconds = 0d;

        /// <summary>信封字段号：调用号，64 位无符号变长整数。</summary>
        internal const int CallIdField = 1;

        /// <summary>信封字段号：方法编号，32 位无符号变长整数。</summary>
        internal const int MethodField = 2;

        /// <summary>信封字段号：信封类型，对应 <see cref="RpcKind"/>。</summary>
        internal const int KindField = 3;

        /// <summary>信封字段号：标志位，对应 <see cref="RpcFlags"/>。</summary>
        internal const int FlagsField = 4;

        /// <summary>信封字段号：结束状态，对应 <see cref="RpcStatus"/>。</summary>
        internal const int StatusField = 5;

        /// <summary>信封字段号：状态说明的 UTF-8 字节。</summary>
        internal const int StatusMessageField = 6;

        /// <summary>信封字段号：业务负载字节。</summary>
        internal const int PayloadField = 7;

        /// <summary>信封字段号：客户端给出的相对超时毫秒数，0 表示没有超时。</summary>
        internal const int TimeoutField = 8;

        /// <summary>空负载帧除了负载字段之外的最大信封字节数，用于估算发送缓冲。</summary>
        internal const int MaxEnvelopeOverhead = 64;
    }
}
