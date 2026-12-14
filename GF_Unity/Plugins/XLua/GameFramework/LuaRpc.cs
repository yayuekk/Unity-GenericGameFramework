using System;
using GameFramework.Logging;
using GameFramework.Net;
using GameFramework.Runtime.Net;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的 RPC 入口，位于 XLua 层。方法路径在注册表里换成 32 位编号，Lua 侧始终只写路径字符串；
    /// 请求和响应用字节数组传递，服务器端上下文用 <see cref="LuaRpcContext"/> 包装。
    /// <para>
    /// 职责：登记方法、创建和关闭客户端、一元/流式调用、注册服务器方法处理器。不创建 RPC 模块，
    /// 也不驱动帧派发和超时；这些都归 Runtime 的 RPC 模块。
    /// </para>
    /// <para>
    /// 寿命与分配：客户端包装由 Lua 持有，关闭时归还底层客户端；调用回调持有 <c>LuaFunction</c> 引用，
    /// 调用结束一次后释放。方法路径解析、建客户端和负载复制属于冷路径。线程：只允许 Unity 主线程调用。
    /// </para>
    /// </summary>
    public static class LuaRpc
    {
        /// <summary>客户端容量，由组合根在启动期确定。</summary>
        public static int ClientCapacity
        {
            get { return RpcService.ClientCapacity; }
        }

        /// <summary>当前客户端数量。</summary>
        public static int ClientCount
        {
            get { return RpcService.ClientCount; }
        }

        /// <summary>按路径登记 RPC 方法。方法路径形如 <c>/package.Service/Method</c>。</summary>
        /// <param name="path">方法路径，不得为 null 或空白。</param>
        /// <returns>登记成功或已经存在返回 true；路径非法返回 false。</returns>
        public static bool RegisterMethod(string path)
        {
            try
            {
                return RpcService.RegisterMethod(path).IsValid;
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>按路径查询已登记的方法编号。</summary>
        /// <param name="path">方法路径。</param>
        /// <returns>32 位方法编号；未登记时返回 0。</returns>
        public static int GetMethodId(string path)
        {
            return RpcService.TryGetMethod(path, out RpcMethodId method) ? method.Value : 0;
        }

        /// <summary>按路径注册服务器方法处理器。方法必须已经登记。</summary>
        /// <param name="path">方法路径。</param>
        /// <param name="handler">
        /// Lua 回调，参数依次为事件类型（0 请求、1 半关闭、2 取消）、负载字节数组、请求是否结束流、调用上下文。
        /// 不得为 null。
        /// </param>
        /// <returns>注销凭证；方法未登记或注册失败时返回 null，回调引用已经释放。</returns>
        public static LuaRpcHandler RegisterHandler(string path, LuaFunction handler)
        {
            if (handler == null)
            {
                Log.Warning("LuaRpc.RegisterHandler 忽略空回调。");
                return null;
            }

            if (!RpcService.TryGetMethod(path, out RpcMethodId method))
            {
                Log.Warning("LuaRpc.RegisterHandler 方法未登记：" + path);
                LuaBridge.Release(ref handler);
                return null;
            }

            LuaRpcHandler adapter = new LuaRpcHandler(method, handler);
            try
            {
                if (!RpcService.RegisterHandler(method, adapter))
                {
                    adapter.Dispose();
                    return null;
                }

                return adapter;
            }
            catch (Exception exception)
            {
                adapter.Dispose();
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>在已经连接的网络通道上创建 RPC 客户端。通道必须由 <see cref="LuaNet"/> 创建。</summary>
        /// <param name="channel">网络通道包装，不得为 null。</param>
        /// <returns>客户端包装；通道为空、没有可用槽位或创建失败时返回 null。</returns>
        public static LuaRpcClient CreateClient(LuaNetChannel channel)
        {
            if (channel == null || channel.Inner == null)
            {
                Log.Warning("LuaRpc.CreateClient 收到空通道。");
                return null;
            }

            try
            {
                RpcClient client = RpcService.CreateClient(channel.Inner);
                return client == null ? null : new LuaRpcClient(client);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>关闭客户端并释放调用槽位。</summary>
        /// <param name="client">客户端包装，可为 null。</param>
        /// <returns>找到并关闭返回 true。</returns>
        public static bool CloseClient(LuaRpcClient client)
        {
            if (client == null)
            {
                return false;
            }

            client.Dispose();
            return true;
        }
    }

    /// <summary>
    /// Lua 持有的 RPC 客户端，位于 XLua 层。只暴露一元调用和流式调用入口，方法用路径字符串指定。
    /// <para>
    /// 寿命：由 <see cref="LuaRpc.CreateClient"/> 创建并交给 Lua；<see cref="Dispose"/> 从 Runtime 注销并释放客户端。
    /// 释放后调用返回 null 或 false。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public sealed class LuaRpcClient : IDisposable
    {
        /// <summary>底层客户端。释放后为 null。</summary>
        private RpcClient _client;

        /// <summary>创建包装。只由 <see cref="LuaRpc"/> 调用。</summary>
        /// <param name="client">底层客户端，不得为 null，本类型取得所有权。</param>
        internal LuaRpcClient(RpcClient client)
        {
            _client = client;
        }

        /// <summary>绑定通道的实例编号。</summary>
        public int ConnectionId
        {
            get { return _client == null ? 0 : _client.ConnectionId; }
        }

        /// <summary>
        /// 绑定通道状态的整数值，与 C# <see cref="NetChannelState"/> 的取值一致；没有通道时为 Closed。
        /// 枚举在 xLua 里是 userdata，转成整数后 Lua 才能比较。
        /// </summary>
        public int ChannelState
        {
            get { return _client == null ? (int)NetChannelState.Closed : (int)_client.ChannelState; }
        }

        /// <summary>当前仍在进行的调用数。</summary>
        public int ActiveCallCount
        {
            get { return _client == null ? 0 : _client.ActiveCallCount; }
        }

        /// <summary>同时存在的调用上限。</summary>
        public int CallCapacity
        {
            get { return _client == null ? 0 : _client.CallCapacity; }
        }

        /// <summary>是否已经关闭。</summary>
        public bool IsClosed
        {
            get { return _client == null || _client.IsDisposed; }
        }

        /// <summary>发起一元调用：发送一条请求并等待服务器结束响应。</summary>
        /// <param name="path">已登记的方法路径。</param>
        /// <param name="request">请求负载，可为 null 表示空负载。</param>
        /// <param name="onMessage">响应回调，参数为负载字节数组，不得为 null。</param>
        /// <param name="onCompleted">
        /// 结束回调，参数为状态码和说明文本，不得为 null。在调用结束前一直持有 Lua 引用。
        /// </param>
        /// <returns>调用包装；方法未登记、槽位已满或发送失败时返回 null。</returns>
        public LuaRpcCall Unary(string path, byte[] request, LuaFunction onMessage, LuaFunction onCompleted)
        {
            RpcClient client = _client;
            if (client == null)
            {
                LuaBridge.Release(ref onMessage);
                LuaBridge.Release(ref onCompleted);
                return null;
            }

            if (onMessage == null || onCompleted == null)
            {
                Log.Warning("LuaRpcClient.Unary 需要响应和结束两个回调。");
                LuaBridge.Release(ref onMessage);
                LuaBridge.Release(ref onCompleted);
                return null;
            }

            if (!RpcService.TryGetMethod(path, out RpcMethodId method))
            {
                Log.Warning("LuaRpcClient.Unary 方法未登记：" + path);
                LuaBridge.Release(ref onMessage);
                LuaBridge.Release(ref onCompleted);
                return null;
            }

            LuaRpcCallListener listener = new LuaRpcCallListener(onMessage, onCompleted);
            long callId;
            try
            {
                callId = request == null
                    ? client.Unary(method, ReadOnlySpan<byte>.Empty, listener)
                    : client.Unary(method, new ReadOnlySpan<byte>(request), listener);
            }
            catch (Exception exception)
            {
                listener.Dispose();
                Log.Error(exception);
                return null;
            }

            if (callId == 0)
            {
                listener.Dispose();
                return null;
            }

            return new LuaRpcCall(this, callId);
        }

        /// <summary>发送一条流式请求负载，不带结束标志。</summary>
        /// <param name="callId">调用号。</param>
        /// <param name="payload">负载，可为 null 表示空负载。</param>
        /// <returns>成功交给通道返回 true。</returns>
        public bool SendStream(long callId, byte[] payload)
        {
            RpcClient client = _client;
            if (client == null)
            {
                return false;
            }

            return payload == null
                ? client.SendStream(callId, ReadOnlySpan<byte>.Empty)
                : client.SendStream(callId, new ReadOnlySpan<byte>(payload));
        }

        /// <summary>结束请求流，之后只等服务器响应。</summary>
        /// <param name="callId">调用号。</param>
        /// <returns>请求流已经结束或结束帧发送成功返回 true。</returns>
        public bool EndStream(long callId)
        {
            return _client != null && _client.EndStream(callId);
        }

        /// <summary>取消一次调用，本端立即以取消状态结束。</summary>
        /// <param name="callId">调用号。</param>
        /// <param name="detail">取消说明，可为 null。</param>
        /// <returns>找到并取消返回 true。</returns>
        public bool Cancel(long callId, string detail = null)
        {
            return _client != null && _client.Cancel(callId, detail);
        }

        /// <summary>从 Runtime 注销并释放客户端。重复调用是空操作。</summary>
        public void Dispose()
        {
            RpcClient client = _client;
            _client = null;
            if (client == null)
            {
                return;
            }

            try
            {
                RpcService.CloseClient(client);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }
    }

    /// <summary>
    /// Lua 持有的一次 RPC 调用，位于 XLua 层。只保存调用号和创建它的客户端，不保存监听器。
    /// <para>寿命：随调用结束失效；客户端释放后所有方法返回 false。</para>
    /// <para>线程：只允许 Unity 主线程调用。</para>
    /// </summary>
    public sealed class LuaRpcCall
    {
        /// <summary>创建调用的客户端；客户端释放后仍保留引用但方法返回 false。</summary>
        private readonly LuaRpcClient _client;

        /// <summary>创建调用包装。</summary>
        /// <param name="client">创建调用的客户端，不得为 null。</param>
        /// <param name="callId">调用号，必须大于 0。</param>
        internal LuaRpcCall(LuaRpcClient client, long callId)
        {
            _client = client;
            CallId = callId;
        }

        /// <summary>调用号，同一客户端内唯一。</summary>
        public long CallId { get; }

        /// <summary>发送一条流式请求负载。</summary>
        /// <param name="payload">负载，可为 null。</param>
        /// <returns>成功交给通道返回 true。</returns>
        public bool SendStream(byte[] payload)
        {
            return _client.SendStream(CallId, payload);
        }

        /// <summary>结束请求流。</summary>
        /// <returns>请求流已经结束或结束帧发送成功返回 true。</returns>
        public bool EndStream()
        {
            return _client.EndStream(CallId);
        }

        /// <summary>取消这次调用。</summary>
        /// <param name="detail">取消说明，可为 null。</param>
        /// <returns>找到并取消返回 true。</returns>
        public bool Cancel(string detail = null)
        {
            return _client.Cancel(CallId, detail);
        }
    }

    /// <summary>
    /// RPC 客户端调用的 Lua 回调适配器，位于 XLua 层，实现 <see cref="IRpcCallListener"/>。
    /// <para>
    /// 寿命：一次调用一个实例；收到结束回调或调用方取消失败时释放两个 Lua 引用。
    /// 响应负载跨到 Lua 前复制成字节数组。
    /// </para>
    /// <para>线程：只在主拍回调，没有锁。</para>
    /// </summary>
    internal sealed class LuaRpcCallListener : IRpcCallListener, IDisposable
    {
        /// <summary>响应回调参数数组，一次调用内复用。</summary>
        private readonly object[] _messageArgs;

        /// <summary>结束回调参数数组，一次调用内复用。</summary>
        private readonly object[] _completedArgs;

        /// <summary>响应回调；结束或释放后为 null。</summary>
        private LuaFunction _onMessage;

        /// <summary>结束回调；结束时为 null。</summary>
        private LuaFunction _onCompleted;

        /// <summary>创建监听器。</summary>
        /// <param name="onMessage">响应回调，不得为 null，本类型取得所有权。</param>
        /// <param name="onCompleted">结束回调，不得为 null，本类型取得所有权。</param>
        public LuaRpcCallListener(LuaFunction onMessage, LuaFunction onCompleted)
        {
            _onMessage = onMessage;
            _onCompleted = onCompleted;
            _messageArgs = new object[1];
            _completedArgs = new object[2];
        }

        /// <summary>收到一条响应：复制负载后调用 Lua(字节数组)。</summary>
        /// <param name="message">响应视图，只在回调期间有效。</param>
        public void OnRpcMessage(in RpcResponseView message)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _onMessage;
            if (handler == null)
            {
                return;
            }

            _messageArgs[0] = message.Payload.ToArray();
            handler.Call(_messageArgs);
        }

        /// <summary>调用结束：调用 Lua(状态码, 说明文本) 并释放两个引用。</summary>
        /// <param name="completion">结束信息，可安全读取。</param>
        public void OnRpcCompleted(in RpcCompletion completion)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _onCompleted;
            try
            {
                if (handler != null)
                {
                    _completedArgs[0] = (int)completion.Status;
                    _completedArgs[1] = completion.Detail;
                    handler.Call(_completedArgs);
                }
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>释放两个 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _onMessage);
            LuaBridge.Release(ref _onCompleted);
        }
    }

    /// <summary>
    /// Lua 注册的服务器方法处理器，位于 XLua 层，实现 <see cref="IRpcMethodHandler"/>。
    /// <para>
    /// 寿命：由 <see cref="LuaRpc.RegisterHandler"/> 创建；<see cref="Cancel"/> 注销并释放 Lua 引用。
    /// 每次回调新建一个上下文包装，属于冷路径。
    /// </para>
    /// <para>线程：只在服务器派发线程回调，Unity 客户端用法下就是主拍。</para>
    /// </summary>
    public sealed class LuaRpcHandler : IRpcMethodHandler, IDisposable
    {
        /// <summary>注册的方法编号。</summary>
        private readonly RpcMethodId _method;

        /// <summary>回调参数数组，处理多条请求时复用。</summary>
        private readonly object[] _args;

        /// <summary>Lua 回调；注销后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建处理器。</summary>
        /// <param name="method">方法编号，必须有效。</param>
        /// <param name="handler">Lua 回调，不得为 null，本类型取得所有权。</param>
        internal LuaRpcHandler(RpcMethodId method, LuaFunction handler)
        {
            _method = method;
            _handler = handler;
            _args = new object[4];
        }

        /// <summary>收到的请求：调用 Lua(0, 负载, 是否结束流, 上下文)。</summary>
        /// <param name="context">调用上下文。</param>
        /// <param name="request">请求视图，负载只在本次回调期间有效。</param>
        void IRpcMethodHandler.OnRpcRequest(in RpcServerCallContext context, RpcRequestView request)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return;
            }

            _args[0] = 0;
            _args[1] = request.Payload.ToArray();
            _args[2] = request.EndStream;
            _args[3] = new LuaRpcContext(context);
            handler.Call(_args);
        }

        /// <summary>客户端半关闭：调用 Lua(1, null, false, 上下文)。</summary>
        /// <param name="context">调用上下文。</param>
        void IRpcMethodHandler.OnRpcHalfClose(in RpcServerCallContext context)
        {
            InvokeWithoutPayload(1, context);
        }

        /// <summary>调用被取消：调用 Lua(2, null, false, 上下文)，之后不会再收到该调用的回调。</summary>
        /// <param name="context">已经失效的调用上下文。</param>
        void IRpcMethodHandler.OnRpcCanceled(in RpcServerCallContext context)
        {
            InvokeWithoutPayload(2, context);
        }

        /// <summary>半关闭和取消共用的无负载回调。</summary>
        /// <param name="kind">事件类型：1 半关闭，2 取消。</param>
        /// <param name="context">调用上下文。</param>
        private void InvokeWithoutPayload(int kind, in RpcServerCallContext context)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return;
            }

            _args[0] = kind;
            _args[1] = null;
            _args[2] = false;
            _args[3] = new LuaRpcContext(context);
            handler.Call(_args);
        }

        /// <summary>注销处理器并释放 Lua 引用。重复调用是空操作。</summary>
        public void Cancel()
        {
            if (_handler == null)
            {
                return;
            }

            RpcService.UnregisterHandler(_method);
            Dispose();
        }

        /// <summary>只释放 Lua 回调引用，不注销处理器；由 <see cref="Cancel"/> 和注册失败路径调用。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>
    /// Lua 可读的服务器调用上下文，位于 XLua 层。包装 <see cref="RpcServerCallContext"/> 值类型，
    /// 让 Lua 能按调用号发响应和结束调用。
    /// <para>
    /// 寿命：只在一次方法回调期间有效；调用结束后 <see cref="IsCompleted"/> 为 true，发送返回 false。
    /// 线程：只在服务器派发线程使用，不做跨线程同步。
    /// </para>
    /// </summary>
    public sealed class LuaRpcContext
    {
        /// <summary>底层上下文，值类型副本；过期写入由服务器版本号拒绝。</summary>
        private readonly RpcServerCallContext _context;

        /// <summary>创建包装。</summary>
        /// <param name="context">服务器调用上下文。</param>
        internal LuaRpcContext(RpcServerCallContext context)
        {
            _context = context;
        }

        /// <summary>调用号。</summary>
        public long CallId
        {
            get { return _context.CallId; }
        }

        /// <summary>服务器连接编号。</summary>
        public int ConnectionId
        {
            get { return _context.ConnectionId; }
        }

        /// <summary>上下文是否仍然指向一次有效调用。</summary>
        public bool IsValid
        {
            get { return _context.IsValid; }
        }

        /// <summary>调用是否已经结束。</summary>
        public bool IsCompleted
        {
            get { return _context.IsCompleted; }
        }

        /// <summary>发送一条响应负载。</summary>
        /// <param name="payload">负载，可为 null 表示空负载。</param>
        /// <returns>成功交给传输返回 true。</returns>
        public bool TrySendResponse(byte[] payload)
        {
            return payload == null
                ? _context.TrySendResponse(ReadOnlySpan<byte>.Empty)
                : _context.TrySendResponse(new ReadOnlySpan<byte>(payload));
        }

        /// <summary>结束调用并发送最终状态。成功后上下文失效。</summary>
        /// <param name="status">最终状态码，通常传 <see cref="RpcStatus.Ok"/> 的整数值 0。</param>
        /// <param name="detail">状态说明，失败时填写，可为 null。</param>
        /// <returns>结束帧成功交给传输返回 true。</returns>
        public bool TryComplete(int status, string detail = null)
        {
            return _context.TryComplete((RpcStatus)status, detail);
        }
    }
}
