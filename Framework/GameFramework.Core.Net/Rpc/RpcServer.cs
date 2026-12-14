using System;
using System.Buffers;
using System.Collections.Generic;
using GameFramework.Logging;

namespace GameFramework.Net
{
    /// <summary>
    /// RPC 服务器状态机，位于 Core.Net。它按连接保存活动调用，把客户端请求交给注册的
    /// <see cref="IRpcMethodHandler"/>，按调用号发响应和结束帧，并在客户端取消、连接断开或超时时回收调用。
    /// <para>
    /// 层：Core.Net 的服务器原语。它不拥有 Socket 或会话，收发字节由宿主实现 <see cref="IRpcFrameSender"/>
    /// 并通过 <see cref="OnFrameReceived"/> 交给它；Unity 客户端、服务器工程和自检程序可以复用同一份状态机。
    /// </para>
    /// <para>
    /// 寿命与分配：处理器表、连接表和每个连接预分配的调用槽位在注册和建连时一次分配；
    /// 每条响应从 <see cref="ArrayPool{T}.Shared"/> 借缓冲并在 <c>finally</c> 归还，热路径零 GC 分配；
    /// 错误说明字符串只在失败路径分配。宿主提供的 <see cref="IRpcFrameSender"/> 由宿主持有，服务器不释放。
    /// </para>
    /// <para>
    /// 线程：<see cref="RegisterHandler"/>、<see cref="UnregisterHandler"/>、<see cref="AddConnection"/>、
    /// <see cref="RemoveConnection"/>、<see cref="OnFrameReceived"/>、<see cref="Tick(double)"/>、
    /// <see cref="CopyStats"/> 和 <see cref="Dispose"/> 只在服务器会话线程或主拍调用，本类型没有锁。
    /// 同一个连接上的帧必须按顺序交给本类型。
    /// </para>
    /// </summary>
    public sealed class RpcServer : IDisposable
    {
        /// <summary>方法注册表，服务器用它反查路径写诊断；本类型只读。</summary>
        private readonly RpcMethodRegistry _methods;

        /// <summary>方法编号到业务处理器的表，容量在构造时确定。</summary>
        private readonly Dictionary<int, IRpcMethodHandler> _handlers;

        /// <summary>连接编号到连接状态的表，容量在构造时确定。</summary>
        private readonly Dictionary<int, RpcServerConnection> _connections;

        /// <summary>连接状态列表，和 <see cref="_connections"/> 同步维护，用于按注册顺序无分配遍历。</summary>
        private readonly List<RpcServerConnection> _connectionList;

        /// <summary>每条连接同时存在的调用上限，建连时按这个容量一次分配槽位。</summary>
        private readonly int _callCapacity;

        /// <summary>方法处理器数量上限，构造时确定。</summary>
        private readonly int _handlerCapacity;

        /// <summary>连接数量上限，构造时确定。</summary>
        private readonly int _connectionCapacity;

        /// <summary>1 表示已经释放，之后不再处理帧。</summary>
        private int _disposed;

        /// <summary>已经成功交给宿主发送的 RPC 帧数。</summary>
        private long _sentFrames;

        /// <summary>发送失败的 RPC 帧数。</summary>
        private long _sendFailures;

        /// <summary>已经解码并处理的 RPC 帧数。</summary>
        private long _receivedFrames;

        /// <summary>解码失败或字段非法的帧数。</summary>
        private long _malformedFrames;

        /// <summary>找不到连接或调用而丢弃的帧数。</summary>
        private long _droppedFrames;

        /// <summary>已经结束的调用数。</summary>
        private long _completedCalls;

        /// <summary>因为超时而结束的调用数。</summary>
        private long _timedOutCalls;

        /// <summary>
        /// 创建服务器状态机。构造属于启动期分配，一次确定处理器和连接容量。
        /// </summary>
        /// <param name="methods">方法注册表，不得为 null；客户端和服务器应注册同一份路径。</param>
        /// <param name="handlerCapacity">可注册的方法处理器数量上限，必须大于 0。</param>
        /// <param name="connectionCapacity">可同时保存的连接数上限，必须大于 0。</param>
        /// <param name="callCapacity">每条连接同时存在的调用上限，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="methods"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0。</exception>
        public RpcServer(
            RpcMethodRegistry methods,
            int handlerCapacity = RpcProtocol.DefaultHandlerCapacity,
            int connectionCapacity = RpcProtocol.DefaultServerConnectionCapacity,
            int callCapacity = RpcProtocol.DefaultServerCallCapacity)
        {
            if (methods == null)
            {
                throw new ArgumentNullException(nameof(methods));
            }

            if (handlerCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(handlerCapacity), "RPC 处理器容量必须大于 0。");
            }

            if (connectionCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(connectionCapacity), "RPC 服务器连接容量必须大于 0。");
            }

            if (callCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(callCapacity), "RPC 服务器调用容量必须大于 0。");
            }

            _methods = methods;
            _callCapacity = callCapacity;
            _handlerCapacity = handlerCapacity;
            _connectionCapacity = connectionCapacity;
            _handlers = new Dictionary<int, IRpcMethodHandler>(handlerCapacity);
            _connections = new Dictionary<int, RpcServerConnection>(connectionCapacity);
            _connectionList = new List<RpcServerConnection>(connectionCapacity);
        }

        /// <summary>已经注册的方法处理器数量。</summary>
        public int HandlerCount
        {
            get { return _handlers.Count; }
        }

        /// <summary>当前保存的连接数量。</summary>
        public int ConnectionCount
        {
            get { return _connectionList.Count; }
        }

        /// <summary>是否已经释放，释放后不再处理帧。</summary>
        public bool IsDisposed
        {
            get { return System.Threading.Volatile.Read(ref _disposed) != 0; }
        }

        /// <summary>
        /// 注册一个方法处理器。冷路径，不分配；方法编号无效、重复注册或表满时返回 false。
        /// 只在启动期调用。
        /// </summary>
        /// <param name="method">方法编号，必须是注册表里已登记的方法。</param>
        /// <param name="handler">业务处理器，不得为 null。服务器不持有所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        public bool RegisterHandler(RpcMethodId method, IRpcMethodHandler handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            if (!method.IsValid || !_methods.TryGetPath(method, out _))
            {
                return false;
            }

            if (_handlers.Count >= _handlerCapacity || _handlers.ContainsKey(method.Value))
            {
                return false;
            }

            _handlers.Add(method.Value, handler);
            return true;
        }

        /// <summary>注销一个方法处理器。冷路径，不分配。</summary>
        /// <param name="method">方法编号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        public bool UnregisterHandler(RpcMethodId method)
        {
            return _handlers.Remove(method.Value);
        }

        /// <summary>
        /// 为一条连接登记发送端口并预分配调用槽位。冷路径，会分配；连接已存在或达到容量时返回 false。
        /// </summary>
        /// <param name="connectionId">连接编号，必须大于 0，由宿主分配。</param>
        /// <param name="sender">发送端口，不得为 null。宿主保留所有权，服务器不释放。</param>
        /// <returns>登记成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="sender"/> 为 null。</exception>
        public bool AddConnection(int connectionId, IRpcFrameSender sender)
        {
            if (sender == null)
            {
                throw new ArgumentNullException(nameof(sender));
            }

            if (connectionId <= 0 || IsDisposed || _connections.ContainsKey(connectionId))
            {
                return false;
            }

            if (_connectionList.Count >= _connectionCapacity)
            {
                return false;
            }

            RpcServerConnection connection = new RpcServerConnection(connectionId, sender, _callCapacity);
            _connections.Add(connectionId, connection);
            _connectionList.Add(connection);
            return true;
        }

        /// <summary>
        /// 移除一条连接并释放它的全部调用，不回调处理器。宿主在会话断开时调用；重复移除是空操作。
        /// </summary>
        /// <param name="connectionId">连接编号。</param>
        /// <returns>找到并移除时返回 true。</returns>
        public bool RemoveConnection(int connectionId)
        {
            if (!_connections.TryGetValue(connectionId, out RpcServerConnection? connection))
            {
                return false;
            }

            _connections.Remove(connectionId);
            _connectionList.Remove(connection);
            ReleaseConnectionCalls(connection);
            return true;
        }

        /// <summary>连接是否已经登记。</summary>
        /// <param name="connectionId">连接编号。</param>
        /// <returns>已登记返回 true。</returns>
        public bool HasConnection(int connectionId)
        {
            return _connections.ContainsKey(connectionId);
        }

        /// <summary>
        /// 处理一条已经解码的 RPC 消息体。服务器会话线程或主拍调用；连接编号必须已经通过
        /// <see cref="AddConnection"/> 登记。解码失败只计数并写 Warning，不抛异常。
        /// </summary>
        /// <param name="connectionId">收到帧的连接编号。</param>
        /// <param name="body">完整的 RPC 消息体，只在本次调用期间有效。</param>
        public void OnFrameReceived(int connectionId, ReadOnlySpan<byte> body)
        {
            if (IsDisposed)
            {
                return;
            }

            if (!_connections.TryGetValue(connectionId, out RpcServerConnection? connection))
            {
                _droppedFrames++;
                return;
            }

            if (!RpcEnvelopeCodec.TryRead(body, out RpcEnvelopeView view))
            {
                _malformedFrames++;
                this.Warning("收到无法解码的 RPC 帧，已丢弃。");
                return;
            }

            _receivedFrames++;
            switch (view.Kind)
            {
                case RpcKind.Request:
                    HandleRequest(connection, view);
                    break;

                case RpcKind.HalfClose:
                    HandleHalfClose(connection, view);
                    break;

                case RpcKind.Cancel:
                    HandleCancel(connection, view);
                    break;

                default:
                    _malformedFrames++;
                    this.Warning("RPC 服务器收到了客户端不该发送的帧类型。");
                    break;
            }
        }

        /// <summary>
        /// 推进服务器侧超时。宿主每拍或每个会话循环调用；已经释放时是空操作。
        /// 超时的调用会发结束帧，并以已失效的上下文回调
        /// <see cref="IRpcMethodHandler.OnRpcCanceled"/>。热路径，正常路径零分配。
        /// </summary>
        /// <param name="deltaSeconds">本拍经过的秒数；负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            if (IsDisposed || deltaSeconds <= 0 || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds))
            {
                return;
            }

            for (int connectionIndex = 0; connectionIndex < _connectionList.Count; connectionIndex++)
            {
                RpcServerConnection connection = _connectionList[connectionIndex];
                for (int slot = 0; slot < connection.Calls.Length; slot++)
                {
                    RpcServerCall call = connection.Calls[slot];
                    if (!call.Active || call.TimeoutSeconds <= 0)
                    {
                        continue;
                    }

                    call.RemainingSeconds -= deltaSeconds;
                    if (call.RemainingSeconds > 0)
                    {
                        continue;
                    }

                    _timedOutCalls++;
                    RpcEnvelope end = new RpcEnvelope(
                        call.CallId,
                        call.Method,
                        RpcKind.End,
                        RpcFlags.None,
                        RpcStatus.DeadlineExceeded,
                        "RPC 调用超时。");
                    SendEnvelope(connection, end, ReadOnlySpan<byte>.Empty);

                    int version = call.Version;
                    call.Active = false;
                    NotifyCanceled(call, version);
                    ReleaseCall(connection, call);
                }
            }
        }

        /// <summary>拷贝一份服务器诊断快照。调用方线程读取，不分配。</summary>
        /// <returns>调用当下的计数和活动调用总数。</returns>
        public RpcStats CopyStats()
        {
            int active = 0;
            for (int i = 0; i < _connectionList.Count; i++)
            {
                active += _connectionList[i].Active.Count;
            }

            return new RpcStats(
                _sentFrames,
                _receivedFrames,
                _malformedFrames,
                _droppedFrames,
                active,
                _completedCalls,
                _timedOutCalls);
        }

        /// <summary>
        /// 释放服务器：移除全部连接、清空处理器和调用槽位，不回调处理器。宿主提供的发送端口不释放。
        /// 重复调用是空操作。
        /// </summary>
        public void Dispose()
        {
            if (System.Threading.Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            for (int i = 0; i < _connectionList.Count; i++)
            {
                ReleaseConnectionCalls(_connectionList[i]);
            }

            _connectionList.Clear();
            _connections.Clear();
            _handlers.Clear();
        }

        /// <summary>发送一条响应负载；调用已经失效、编码失败或发送失败时返回 false。</summary>
        /// <param name="call">调用状态。</param>
        /// <param name="version">调用版本。</param>
        /// <param name="payload">响应负载，可为空。</param>
        /// <returns>成功交给传输返回 true。</returns>
        internal bool TrySendResponse(RpcServerCall call, int version, ReadOnlySpan<byte> payload)
        {
            if (!IsCallUsable(call, version))
            {
                return false;
            }

            RpcEnvelope envelope = new RpcEnvelope(
                call.CallId,
                call.Method,
                RpcKind.Response,
                RpcFlags.None,
                RpcStatus.Ok);
            if (!SendEnvelope(call.Connection!, envelope, payload))
            {
                ReleaseCall(call.Connection!, call);
                return false;
            }

            return true;
        }

        /// <summary>结束一次调用并发送最终状态；调用已经失效时返回 false。</summary>
        /// <param name="call">调用状态。</param>
        /// <param name="version">调用版本。</param>
        /// <param name="status">最终状态。</param>
        /// <param name="detail">状态说明，可为 null。</param>
        /// <returns>结束帧成功交给传输返回 true。</returns>
        internal bool TryCompleteCall(RpcServerCall call, int version, RpcStatus status, string? detail)
        {
            if (!IsCallUsable(call, version))
            {
                return false;
            }

            RpcEnvelope envelope = new RpcEnvelope(
                call.CallId,
                call.Method,
                RpcKind.End,
                RpcFlags.None,
                status,
                detail);
            bool sent = SendEnvelope(call.Connection!, envelope, ReadOnlySpan<byte>.Empty);
            call.Active = false;
            ReleaseCall(call.Connection!, call);
            _completedCalls++;
            return sent;
        }

        /// <summary>处理一条请求：查方法、分配调用、回调处理器。</summary>
        /// <param name="connection">收到请求的连接。</param>
        /// <param name="view">解码后的信封视图。</param>
        private void HandleRequest(RpcServerConnection connection, RpcEnvelopeView view)
        {
            if (!TryGetOrCreateCall(connection, view, out RpcServerCall? call))
            {
                return;
            }

            RpcServerCall target = call!;
            if (view.EndStream)
            {
                target.RequestEnded = true;
            }

            IRpcMethodHandler handler = _handlers[target.Method.Value];
            int version = target.Version;
            RpcServerCallContext context = new RpcServerCallContext(this, target, version);
            RpcRequestView request = new RpcRequestView(target.Method, view.Payload, view.EndStream);
            try
            {
                handler.OnRpcRequest(in context, request);
            }
            catch (Exception exception)
            {
                this.Error(exception);
                if (IsCallUsable(target, version))
                {
                    SendEndAndRelease(target, RpcStatus.Internal, exception.Message);
                }
            }
        }

        /// <summary>处理客户端结束请求流。</summary>
        /// <param name="connection">收到帧的连接。</param>
        /// <param name="view">解码后的信封视图。</param>
        private void HandleHalfClose(RpcServerConnection connection, RpcEnvelopeView view)
        {
            if (!connection.Active.TryGetValue(view.CallId, out int slot))
            {
                SendEndWithoutCall(connection, view, RpcStatus.InvalidArgument, "客户端结束了不存在的调用。");
                return;
            }

            RpcServerCall call = connection.Calls[slot];
            if (call.Method != view.Method)
            {
                _malformedFrames++;
                SendEndAndRelease(call, RpcStatus.Internal, "请求流结束帧的方法编号不匹配。");
                return;
            }

            call.RequestEnded = true;
            if (!_handlers.TryGetValue(call.Method.Value, out IRpcMethodHandler? handler))
            {
                SendEndAndRelease(call, RpcStatus.Unimplemented, null);
                return;
            }

            int version = call.Version;
            RpcServerCallContext context = new RpcServerCallContext(this, call, version);
            try
            {
                handler.OnRpcHalfClose(in context);
            }
            catch (Exception exception)
            {
                this.Error(exception);
                if (IsCallUsable(call, version))
                {
                    SendEndAndRelease(call, RpcStatus.Internal, exception.Message);
                }
            }
        }

        /// <summary>处理客户端取消：标记失效、通知处理器并释放调用。</summary>
        /// <param name="connection">收到帧的连接。</param>
        /// <param name="view">解码后的信封视图。</param>
        private void HandleCancel(RpcServerConnection connection, RpcEnvelopeView view)
        {
            if (!connection.Active.TryGetValue(view.CallId, out int slot))
            {
                _droppedFrames++;
                return;
            }

            RpcServerCall call = connection.Calls[slot];
            int version = call.Version;
            call.Active = false;
            NotifyCanceled(call, version);
            ReleaseCall(connection, call);
            _completedCalls++;
        }

        /// <summary>找到已有调用或为新请求分配一个调用槽位；无法处理时直接给客户端回结束帧。</summary>
        /// <param name="connection">收到请求的连接。</param>
        /// <param name="view">解码后的信封视图。</param>
        /// <param name="call">找到或新建的调用状态。</param>
        /// <returns>可以调用处理器时返回 true。</returns>
        private bool TryGetOrCreateCall(RpcServerConnection connection, RpcEnvelopeView view, out RpcServerCall? call)
        {
            call = null;
            if (connection.Active.TryGetValue(view.CallId, out int slot))
            {
                RpcServerCall existing = connection.Calls[slot];
                if (existing.Method != view.Method)
                {
                    _malformedFrames++;
                    SendEndWithoutCall(connection, view, RpcStatus.Internal, "调用号对应的方法编号不一致。");
                    return false;
                }

                call = existing;
                return true;
            }

            if (!_handlers.ContainsKey(view.Method.Value))
            {
                SendEndWithoutCall(connection, view, RpcStatus.Unimplemented, null);
                return false;
            }

            if (connection.FreeCount == 0)
            {
                SendEndWithoutCall(connection, view, RpcStatus.ResourceExhausted, "服务器调用槽位已满。");
                return false;
            }

            int freeSlot = connection.FreeSlots[--connection.FreeCount];
            RpcServerCall created = connection.Calls[freeSlot];
            created.Connection = connection;
            created.ConnectionId = connection.ConnectionId;
            created.CallId = view.CallId;
            created.Method = view.Method;
            created.TimeoutSeconds = view.TimeoutMilliseconds <= 0 ? 0 : view.TimeoutMilliseconds / 1000.0;
            created.RemainingSeconds = created.TimeoutSeconds;
            created.RequestEnded = false;
            created.Active = true;
            created.Version = created.Version == int.MaxValue ? 1 : created.Version + 1;
            connection.Active.Add(view.CallId, freeSlot);
            call = created;
            return true;
        }

        /// <summary>以无效的调用上下文通知处理器取消，异常只写日志。</summary>
        /// <param name="call">已经失效的调用。</param>
        /// <param name="version">调用版本。</param>
        private void NotifyCanceled(RpcServerCall call, int version)
        {
            if (!_handlers.TryGetValue(call.Method.Value, out IRpcMethodHandler? handler))
            {
                return;
            }

            RpcServerCallContext context = new RpcServerCallContext(this, call, version);
            try
            {
                handler.OnRpcCanceled(in context);
            }
            catch (Exception exception)
            {
                this.Error(exception);
            }
        }

        /// <summary>给一条还没有调用状态的帧回结束状态。</summary>
        /// <param name="connection">连接。</param>
        /// <param name="view">原信封视图，提供调用号和方法编号。</param>
        /// <param name="status">结束状态。</param>
        /// <param name="detail">状态说明，可为 null。</param>
        private void SendEndWithoutCall(RpcServerConnection connection, RpcEnvelopeView view, RpcStatus status, string? detail)
        {
            RpcEnvelope end = new RpcEnvelope(
                view.CallId,
                view.Method,
                RpcKind.End,
                RpcFlags.None,
                status,
                detail);
            SendEnvelope(connection, end, ReadOnlySpan<byte>.Empty);
        }

        /// <summary>给已有调用发结束帧并释放槽位。</summary>
        /// <param name="call">调用状态。</param>
        /// <param name="status">结束状态。</param>
        /// <param name="detail">状态说明，可为 null。</param>
        private void SendEndAndRelease(RpcServerCall call, RpcStatus status, string? detail)
        {
            RpcEnvelope end = new RpcEnvelope(
                call.CallId,
                call.Method,
                RpcKind.End,
                RpcFlags.None,
                status,
                detail);
            SendEnvelope(call.Connection!, end, ReadOnlySpan<byte>.Empty);
            call.Active = false;
            ReleaseCall(call.Connection!, call);
            _completedCalls++;
        }

        /// <summary>判断调用是否仍然属于给定版本且没有结束。</summary>
        /// <param name="call">调用状态。</param>
        /// <param name="version">上下文里的版本号。</param>
        /// <returns>可以继续写入时返回 true。</returns>
        private bool IsCallUsable(RpcServerCall call, int version)
        {
            return !IsDisposed && call.Active && call.Version == version && call.CallId != 0;
        }

        /// <summary>把调用移出活动表、归还槽位并清空字段；之后旧上下文按版本号失效。</summary>
        /// <param name="connection">调用所属连接。</param>
        /// <param name="call">调用状态。</param>
        private void ReleaseCall(RpcServerConnection connection, RpcServerCall call)
        {
            if (call.CallId == 0)
            {
                return;
            }

            connection.Active.Remove(call.CallId);
            call.Active = false;
            call.Version = call.Version == int.MaxValue ? 1 : call.Version + 1;
            call.Connection = null;
            call.ConnectionId = 0;
            call.CallId = 0;
            call.Method = RpcMethodId.Invalid;
            call.TimeoutSeconds = 0;
            call.RemainingSeconds = 0;
            call.RequestEnded = false;
            connection.FreeSlots[connection.FreeCount++] = call.Slot;
        }

        /// <summary>释放一条连接上的全部调用；连接关闭时不回调处理器。</summary>
        /// <param name="connection">要释放的连接。</param>
        private void ReleaseConnectionCalls(RpcServerConnection connection)
        {
            for (int i = 0; i < connection.Calls.Length; i++)
            {
                RpcServerCall call = connection.Calls[i];
                if (call.CallId == 0)
                {
                    continue;
                }

                ReleaseCall(connection, call);
            }

            connection.Active.Clear();
        }

        /// <summary>
        /// 编码并通过宿主端口发送一条信封。缓冲从数组池借入并在 finally 归还；
        /// 宿主必须在返回前把帧复制进自己的会话缓冲。
        /// </summary>
        /// <param name="connection">目标连接。</param>
        /// <param name="envelope">信封描述。</param>
        /// <param name="payload">业务负载，可为空。</param>
        /// <returns>宿主接受帧时返回 true。</returns>
        private bool SendEnvelope(RpcServerConnection connection, in RpcEnvelope envelope, ReadOnlySpan<byte> payload)
        {
            int length = RpcEnvelopeCodec.GetEncodedLength(envelope, payload.Length);
            if (length <= 0)
            {
                return false;
            }

            byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                if (!RpcEnvelopeCodec.TryWrite(new Span<byte>(buffer, 0, length), envelope, payload, out int written) ||
                    written != length)
                {
                    return false;
                }

                bool sent = connection.Sender.SendRpcFrame(new ReadOnlySpan<byte>(buffer, 0, written));
                if (sent)
                {
                    _sentFrames++;
                }
                else
                {
                    _sendFailures++;
                }

                return sent;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    /// <summary>
    /// 服务器上一条连接的 RPC 状态，位于 Core.Net。调用槽位在建连时一次分配，
    /// 对象在服务器释放连接前一直持有；调用结束后字段清零并归还空闲栈。
    /// <para>
    /// 寿命与分配：属于服务器冷路径分配；运行期取还槽位和字典查找不分配。
    /// </para>
    /// </summary>
    internal sealed class RpcServerConnection
    {
        /// <summary>连接编号，由宿主分配，进程内不重复。</summary>
        internal readonly int ConnectionId;

        /// <summary>宿主的发送端口，服务器不释放。</summary>
        internal readonly IRpcFrameSender Sender;

        /// <summary>预分配的调用槽位。</summary>
        internal readonly RpcServerCall[] Calls;

        /// <summary>空闲槽位下标栈。</summary>
        internal readonly int[] FreeSlots;

        /// <summary>调用号到槽位的活动表。</summary>
        internal readonly Dictionary<long, int> Active;

        /// <summary>空闲槽位数量。</summary>
        internal int FreeCount;

        /// <summary>
        /// 创建连接状态并一次分配调用槽位、空闲栈和活动表。属于服务器冷路径分配。
        /// </summary>
        /// <param name="connectionId">连接编号。</param>
        /// <param name="sender">发送端口，不得为 null。</param>
        /// <param name="callCapacity">调用槽位上限，必须大于 0。</param>
        internal RpcServerConnection(int connectionId, IRpcFrameSender sender, int callCapacity)
        {
            ConnectionId = connectionId;
            Sender = sender;
            Calls = new RpcServerCall[callCapacity];
            FreeSlots = new int[callCapacity];
            Active = new Dictionary<long, int>(callCapacity);
            for (int i = 0; i < callCapacity; i++)
            {
                Calls[i] = new RpcServerCall(i);
                FreeSlots[i] = callCapacity - 1 - i;
            }

            FreeCount = callCapacity;
        }
    }

    /// <summary>
    /// 服务器内部的一次调用状态，位于 Core.Net。由 <see cref="RpcServer"/> 从连接的空闲槽位取出并清零复用；
    /// 版本号在取用和释放时递增，过期上下文不能把响应写到下一次调用上。
    /// <para>
    /// 寿命与分配：建连时一次创建，运行期只改写字段，不分配。
    /// </para>
    /// </summary>
    internal sealed class RpcServerCall
    {
        /// <summary>槽位下标。</summary>
        internal readonly int Slot;

        /// <summary>所属连接；释放后置空。</summary>
        internal RpcServerConnection? Connection;

        /// <summary>连接编号；释放后置 0。</summary>
        internal int ConnectionId;

        /// <summary>调用号；0 表示空闲。</summary>
        internal long CallId;

        /// <summary>方法编号。</summary>
        internal RpcMethodId Method;

        /// <summary>服务器侧超时秒数，0 表示不计时。</summary>
        internal double TimeoutSeconds;

        /// <summary>剩余超时秒数，每拍递减。</summary>
        internal double RemainingSeconds;

        /// <summary>客户端是否已经结束请求流。</summary>
        internal bool RequestEnded;

        /// <summary>调用是否仍然有效；取消和结束后为 false。</summary>
        internal bool Active;

        /// <summary>调用版本号，取用和释放时递增。</summary>
        internal int Version;

        /// <summary>创建调用状态并记录槽位下标。</summary>
        /// <param name="slot">槽位下标。</param>
        internal RpcServerCall(int slot)
        {
            Slot = slot;
        }
    }
}
