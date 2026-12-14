namespace GameFramework.Net
{
    /// <summary>
    /// 一次 RPC 调用的结束信息，位于 Core.Net。值类型，不持有缓冲，回调结束后仍可保存或跨模块传递。
    /// <para>
    /// 寿命与分配：错误路径下 <see cref="Detail"/> 是解码后的字符串；成功路径为 null，不分配。
    /// </para>
    /// </summary>
    public readonly struct RpcCompletion
    {
        /// <summary>
        /// 创建结束信息。
        /// </summary>
        /// <param name="callId">调用号。</param>
        /// <param name="method">方法编号。</param>
        /// <param name="status">最终状态。</param>
        /// <param name="detail">状态说明，可为 null。调用方持有，本类型只保存引用。</param>
        public RpcCompletion(long callId, RpcMethodId method, RpcStatus status, string? detail)
        {
            CallId = callId;
            Method = method;
            Status = status;
            Detail = detail;
        }

        /// <summary>调用号。</summary>
        public long CallId { get; }

        /// <summary>方法编号。</summary>
        public RpcMethodId Method { get; }

        /// <summary>最终状态。</summary>
        public RpcStatus Status { get; }

        /// <summary>状态说明；成功时通常为 null。</summary>
        public string? Detail { get; }

        /// <summary>是否成功结束。</summary>
        public bool IsSuccess
        {
            get { return Status == RpcStatus.Ok; }
        }
    }
}
