using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 服务器收到的一条 RPC 请求视图，位于 Core.Net。只在
    /// <see cref="IRpcMethodHandler.OnRpcRequest"/> 回调期间有效，负载指向分发器或服务器接收缓冲。
    /// <para>
    /// 寿命与分配：ref struct，不分配；负载切片只在本次回调期间有效。
    /// </para>
    /// </summary>
    public readonly ref struct RpcRequestView
    {
        /// <summary>请求负载切片。</summary>
        private readonly ReadOnlySpan<byte> _payload;

        /// <summary>创建请求视图。只由 <see cref="RpcServer"/> 在派发请求时调用。</summary>
        /// <param name="method">方法编号。</param>
        /// <param name="payload">业务负载切片。</param>
        /// <param name="endStream">客户端是否在这条请求上结束了请求流。</param>
        internal RpcRequestView(RpcMethodId method, ReadOnlySpan<byte> payload, bool endStream)
        {
            Method = method;
            _payload = payload;
            EndStream = endStream;
        }

        /// <summary>被调用的方法编号。</summary>
        public RpcMethodId Method { get; }

        /// <summary>请求负载，只在本次回调期间有效。</summary>
        public ReadOnlySpan<byte> Payload
        {
            get { return _payload; }
        }

        /// <summary>客户端是否在这条请求上结束了请求流；为 true 时不会再有 <see cref="RpcKind.HalfClose"/>。</summary>
        public bool EndStream { get; }
    }
}
