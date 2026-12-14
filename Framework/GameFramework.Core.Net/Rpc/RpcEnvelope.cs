namespace GameFramework.Net
{
    /// <summary>
    /// 一条 RPC 信封的发送描述，位于 Core.Net。调用号、方法编号、信封类型、标志、状态、状态说明和超时
    /// 一起编码进 <see cref="RpcProtocol.MessageId"/> 的消息体，业务负载单独由编码方法传入。
    /// <para>
    /// 层：Core.Net 的协议值类型。客户端构造请求、服务器构造响应和结束帧都复用它；
    /// 不引用 UnityEngine，也不知道具体业务方法。
    /// </para>
    /// <para>
    /// 寿命与分配：只读结构体，不分配。<see cref="StatusMessage"/> 是调用方持有的字符串，
    /// 只在编码时读取，不复制。
    /// </para>
    /// </summary>
    public readonly struct RpcEnvelope
    {
        /// <summary>
        /// 创建一条信封描述。
        /// </summary>
        /// <param name="callId">调用号，必须大于 0，同一条连接上同一个方向不重复。</param>
        /// <param name="method">方法编号，必须有效。</param>
        /// <param name="kind">信封类型。</param>
        /// <param name="flags">标志位。</param>
        /// <param name="status">结束状态；只有 <see cref="RpcKind.End"/> 会携带非 <see cref="RpcStatus.Ok"/> 的值。</param>
        /// <param name="statusMessage">状态说明，可为 null；只在失败和诊断时填写。</param>
        /// <param name="timeoutMilliseconds">客户端给出的相对超时毫秒数，0 表示没有超时。</param>
        public RpcEnvelope(
            long callId,
            RpcMethodId method,
            RpcKind kind,
            RpcFlags flags,
            RpcStatus status,
            string? statusMessage = null,
            uint timeoutMilliseconds = 0)
        {
            CallId = callId;
            Method = method;
            Kind = kind;
            Flags = flags;
            Status = status;
            StatusMessage = statusMessage;
            TimeoutMilliseconds = timeoutMilliseconds;
        }

        /// <summary>调用号，由发起方分配，同一条连接内唯一。</summary>
        public long CallId { get; }

        /// <summary>被调用的方法编号。</summary>
        public RpcMethodId Method { get; }

        /// <summary>信封类型，决定接收方把它交给客户端还是服务器状态机。</summary>
        public RpcKind Kind { get; }

        /// <summary>标志位，当前只有「请求流最后一条」。</summary>
        public RpcFlags Flags { get; }

        /// <summary>结束状态；请求和响应帧通常是 <see cref="RpcStatus.Ok"/>。</summary>
        public RpcStatus Status { get; }

        /// <summary>状态说明，可为 null。编码时转成 UTF-8，只在错误路径分配。</summary>
        public string? StatusMessage { get; }

        /// <summary>客户端给出的相对超时毫秒数，0 表示没有超时。服务器按收到请求后的时钟计时。</summary>
        public uint TimeoutMilliseconds { get; }
    }
}
