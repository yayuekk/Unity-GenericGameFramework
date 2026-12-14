using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 服务器端一次 RPC 调用的上下文，位于 Core.Net。处理器通过它按调用号发响应、结束调用或查询取消状态；
    /// 上下文是值类型，复制后仍然指向同一次调用，可以在多次回调之间保存。
    /// <para>
    /// 层：Core.Net 的服务器端口视图。业务实现 <see cref="IRpcMethodHandler"/> 时只使用本类型和
    /// <see cref="RpcRequestView"/>，不接触信封或连接。
    /// </para>
    /// <para>
    /// 寿命与分配：结构体，不分配。调用释放后槽位可能被下一次调用复用，上下文里的版本号会拒绝过期写入。
    /// </para>
    /// </summary>
    public readonly struct RpcServerCallContext
    {
        /// <summary>拥有这次调用的服务器，过期检查后由它编码和发送。</summary>
        private readonly RpcServer? _server;

        /// <summary>这次调用对应的服务器内部状态。</summary>
        private readonly RpcServerCall? _call;

        /// <summary>创建上下文时的调用版本；槽位复用后旧上下文写入会被拒绝。</summary>
        private readonly int _version;

        /// <summary>创建调用上下文。只由 <see cref="RpcServer"/> 在派发时调用。</summary>
        /// <param name="server">拥有这次调用的服务器，不得为 null。</param>
        /// <param name="call">服务器内部调用状态，不得为 null。</param>
        /// <param name="version">调用版本号。</param>
        internal RpcServerCallContext(RpcServer server, RpcServerCall call, int version)
        {
            _server = server;
            _call = call;
            _version = version;
        }

        /// <summary>上下文是否指向一次仍然有效的调用。</summary>
        public bool IsValid
        {
            get { return _server != null && _call != null && _call.Version == _version; }
        }

        /// <summary>调用号。</summary>
        public long CallId
        {
            get { return _call == null ? 0 : _call.CallId; }
        }

        /// <summary>收到这条调用的服务器连接编号。</summary>
        public int ConnectionId
        {
            get { return _call == null ? 0 : _call.ConnectionId; }
        }

        /// <summary>方法编号。</summary>
        public RpcMethodId Method
        {
            get { return _call == null ? RpcMethodId.Invalid : _call.Method; }
        }

        /// <summary>调用是否已经被客户端取消、超时或结束。结束后再发响应返回 false。</summary>
        public bool IsCompleted
        {
            get { return _call == null || _call.Version != _version || !_call.Active; }
        }

        /// <summary>
        /// 发送一条响应负载。调用已经结束时返回 false；发送失败时调用会被释放并计入诊断，不会抛异常。
        /// </summary>
        /// <param name="payload">响应负载，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>成功交给传输返回 true。</returns>
        public bool TrySendResponse(ReadOnlySpan<byte> payload)
        {
            if (_server == null || _call == null || _call.Version != _version)
            {
                return false;
            }

            return _server.TrySendResponse(_call, _version, payload);
        }

        /// <summary>
        /// 结束调用并发送最终状态。重复结束返回 false；结束后调用上下文失效。
        /// </summary>
        /// <param name="status">最终状态；成功用 <see cref="RpcStatus.Ok"/>。</param>
        /// <param name="detail">状态说明，可为 null，只在失败时填写。</param>
        /// <returns>结束帧成功交给传输返回 true；调用已经结束或发送失败返回 false。</returns>
        public bool TryComplete(RpcStatus status, string? detail = null)
        {
            if (_server == null || _call == null || _call.Version != _version)
            {
                return false;
            }

            return _server.TryCompleteCall(_call, _version, status, detail);
        }
    }
}
