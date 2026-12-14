using System;
using System.Text;

namespace GameFramework.Net
{
    /// <summary>
    /// 一条已经解码的 RPC 信封视图，位于 Core.Net。负载和状态说明都是输入缓冲上的切片，
    /// 只在本次回调期间有效，需要跨回调保存时必须自己复制。
    /// <para>
    /// 层：Core.Net 的零分配读取视图。<see cref="RpcClient"/> 和 <see cref="RpcServer"/> 用它做状态机判断，
    /// 业务通过 <see cref="RpcResponseView"/> 或 <see cref="RpcRequestView"/> 间接看到负载。
    /// </para>
    /// <para>
    /// 寿命与分配：ref struct，不分配；内部切片指向解码时传入的消息体。
    /// </para>
    /// </summary>
    public readonly ref struct RpcEnvelopeView
    {
        /// <summary>状态说明的 UTF-8 切片，没有时为空。</summary>
        private readonly ReadOnlySpan<byte> _statusMessage;

        /// <summary>业务负载切片，没有时为空。</summary>
        private readonly ReadOnlySpan<byte> _payload;

        /// <summary>
        /// 创建信封视图。只由 <see cref="RpcEnvelopeCodec.TryRead"/> 调用。
        /// </summary>
        /// <param name="callId">调用号。</param>
        /// <param name="method">方法编号。</param>
        /// <param name="kind">信封类型。</param>
        /// <param name="flags">标志位。</param>
        /// <param name="status">结束状态。</param>
        /// <param name="timeoutMilliseconds">相对超时毫秒数。</param>
        /// <param name="statusMessage">状态说明切片，可为空。</param>
        /// <param name="payload">业务负载切片，可为空。</param>
        internal RpcEnvelopeView(
            long callId,
            RpcMethodId method,
            RpcKind kind,
            RpcFlags flags,
            RpcStatus status,
            uint timeoutMilliseconds,
            ReadOnlySpan<byte> statusMessage,
            ReadOnlySpan<byte> payload)
        {
            CallId = callId;
            Method = method;
            Kind = kind;
            Flags = flags;
            Status = status;
            TimeoutMilliseconds = timeoutMilliseconds;
            _statusMessage = statusMessage;
            _payload = payload;
        }

        /// <summary>调用号，必须大于 0。</summary>
        public long CallId { get; }

        /// <summary>方法编号。</summary>
        public RpcMethodId Method { get; }

        /// <summary>信封类型。</summary>
        public RpcKind Kind { get; }

        /// <summary>标志位。</summary>
        public RpcFlags Flags { get; }

        /// <summary>结束状态。</summary>
        public RpcStatus Status { get; }

        /// <summary>相对超时毫秒数，0 表示没有超时。</summary>
        public uint TimeoutMilliseconds { get; }

        /// <summary>请求或响应负载，只在回调期间有效。</summary>
        public ReadOnlySpan<byte> Payload
        {
            get { return _payload; }
        }

        /// <summary>状态说明的 UTF-8 字节，只在回调期间有效。</summary>
        public ReadOnlySpan<byte> StatusMessageUtf8
        {
            get { return _statusMessage; }
        }

        /// <summary>这条请求是否标志了请求流结束。</summary>
        public bool EndStream
        {
            get { return (Flags & RpcFlags.EndStream) != 0; }
        }

        /// <summary>信封是否有效。有效视图的调用号和方法编号都大于 0。</summary>
        public bool IsValid
        {
            get { return CallId > 0 && Method.IsValid; }
        }

        /// <summary>
        /// 把状态说明解码成字符串，供日志和错误回调使用。成功路径不要调用，避免分配。
        /// </summary>
        /// <returns>没有状态说明时返回 null，否则返回 UTF-8 解码后的字符串。</returns>
        public string? GetStatusMessage()
        {
            return _statusMessage.Length == 0 ? null : Encoding.UTF8.GetString(_statusMessage);
        }
    }
}
