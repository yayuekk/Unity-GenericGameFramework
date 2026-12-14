using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 一条服务器响应视图，位于 Core.Net。只在 <see cref="IRpcCallListener.OnRpcMessage"/> 回调期间有效，
    /// 内部负载指向分发器借出的缓冲。
    /// <para>
    /// 寿命与分配：ref struct，不分配；需要跨回调保存时必须复制负载。
    /// </para>
    /// </summary>
    public readonly ref struct RpcResponseView
    {
        /// <summary>响应负载切片，由分发器缓冲持有。</summary>
        private readonly ReadOnlySpan<byte> _payload;

        /// <summary>创建响应视图。只由 <see cref="RpcClient"/> 在派发响应时调用。</summary>
        /// <param name="callId">调用号。</param>
        /// <param name="method">方法编号。</param>
        /// <param name="payload">业务负载切片。</param>
        internal RpcResponseView(long callId, RpcMethodId method, ReadOnlySpan<byte> payload)
        {
            CallId = callId;
            Method = method;
            _payload = payload;
        }

        /// <summary>调用号，同一客户端内唯一。</summary>
        public long CallId { get; }

        /// <summary>方法编号。</summary>
        public RpcMethodId Method { get; }

        /// <summary>响应负载，只在本次回调期间有效。</summary>
        public ReadOnlySpan<byte> Payload
        {
            get { return _payload; }
        }
    }
}
