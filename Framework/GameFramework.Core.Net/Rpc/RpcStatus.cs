namespace GameFramework.Net
{
    /// <summary>
    /// RPC 结束状态，位于 Core.Net。取值与 gRPC 的状态码一一对应，客户端和服务器用同一套数字，
    /// 便于和服务器、Lua 或其它语言的 gRPC 网关对齐。
    /// <para>
    /// 寿命与分配：枚举，不分配。只有 <see cref="Ok"/> 表示业务成功，其余都是失败原因。
    /// </para>
    /// </summary>
    public enum RpcStatus
    {
        /// <summary>调用成功，服务器已经正常结束。</summary>
        Ok = 0,

        /// <summary>调用被调用方或本端主动取消。</summary>
        Cancelled = 1,

        /// <summary>未知失败，通常是服务器未预期到的异常。</summary>
        Unknown = 2,

        /// <summary>请求参数不合法，客户端不应该原样重试。</summary>
        InvalidArgument = 3,

        /// <summary>超过截止时间，可能是客户端本地超时，也可能是服务器侧超时。</summary>
        DeadlineExceeded = 4,

        /// <summary>方法或资源不存在。</summary>
        NotFound = 5,

        /// <summary>要创建的对象已经存在。</summary>
        AlreadyExists = 6,

        /// <summary>调用方没有权限。</summary>
        PermissionDenied = 7,

        /// <summary>资源耗尽，例如同时进行的调用超过上限。</summary>
        ResourceExhausted = 8,

        /// <summary>系统状态不满足调用前提。</summary>
        FailedPrecondition = 9,

        /// <summary>调用被中断，通常是并发冲突。</summary>
        Aborted = 10,

        /// <summary>参数超出允许范围。</summary>
        OutOfRange = 11,

        /// <summary>服务器没有实现这个方法。</summary>
        Unimplemented = 12,

        /// <summary>服务器内部错误。</summary>
        Internal = 13,

        /// <summary>服务暂时不可用，可以稍后重试。</summary>
        Unavailable = 14,

        /// <summary>数据丢失或损坏。</summary>
        DataLoss = 15,

        /// <summary>调用方没有通过认证。</summary>
        Unauthenticated = 16,
    }
}
