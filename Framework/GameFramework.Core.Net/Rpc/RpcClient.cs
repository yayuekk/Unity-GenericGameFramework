using System;
using System.Buffers;
using System.Collections.Generic;
using GameFramework.Logging;

namespace GameFramework.Net
{
    /// <summary>
    /// 绑定到一条 <see cref="INetChannel"/> 的 RPC 客户端，位于 Core.Net。它把一元、服务器流、客户端流和
    /// 双向流统一成「开始调用 → 发请求 → 收响应 → 结束」的状态机：调用号由本端单调分配，
    /// 服务器按调用号回响应，主拍上的 <see cref="Tick(double)"/> 负责本地超时。
    /// <para>
    /// 层：Core.Net 的客户端原语。Runtime 的 <c>RpcModule</c> 在每个连接上创建一个实例，并把
    /// <see cref="NetProtocol.RpcMessageId"/> 的消息体转给 <see cref="HandleFrame"/>；业务通过
    /// <see cref="IRpcCallListener"/> 收结果，不接触信封。
    /// </para>
    /// <para>
    /// 寿命与分配：调用槽位、空闲栈和活动调用字典在构造时一次分配，属于启动期长生命；
    /// 发送时从 <see cref="ArrayPool{T}.Shared"/> 借缓冲并在 <c>finally</c> 归还，热路径零 GC 分配；
    /// 超时和错误说明字符串只在失败路径分配。客户端不拥有通道，<see cref="Dispose"/> 只清调用，不关闭通道。
    /// </para>
    /// <para>
    /// 线程：<see cref="BeginCall"/>、<see cref="Unary"/>、<see cref="SendRequest"/>、<see cref="SendStream"/>、
    /// <see cref="EndStream"/>、<see cref="Cancel"/>、<see cref="HandleFrame"/>、<see cref="Tick(double)"/>、
    /// <see cref="CopyStats"/> 和 <see cref="Dispose"/> 只在主拍调用；底层的 <see cref="INetChannel.Send"/>
    /// 本身可以在任意线程调用，但本类型的状态机不是线程安全的。
    /// </para>
    /// </summary>
    public sealed class RpcClient : IDisposable
    {
        /// <summary>本客户端绑定的通道，由创建者持有；本类型不关闭也不释放它。</summary>
        private readonly INetChannel _channel;

        /// <summary>方法注册表，用于在发起调用前确认方法已登记；本类型只读。</summary>
        private readonly RpcMethodRegistry _methods;

        /// <summary>调用槽位数组，构造时一次分配，槽位在调用结束后复用。</summary>
        private readonly RpcClientCall[] _calls;

        /// <summary>空闲槽位下标栈，构造时一次分配；栈顶是下一个可用槽位。</summary>
        private readonly int[] _freeSlots;

        /// <summary>调用号到槽位下标的映射，容量在构造时确定，运行期只增删条目。</summary>
        private readonly Dictionary<long, int> _active;

        /// <summary>调用默认超时秒数，0 表示不在本地计时。</summary>
        private readonly double _defaultTimeoutSeconds;

        /// <summary>空闲槽位数量，等于 <see cref="_freeSlots"/> 中有效元素的数量。</summary>
        private int _freeCount;

        /// <summary>下一个调用号，单调递增，进程内不复用；0 保留给无效调用。</summary>
        private long _nextCallId;

        /// <summary>1 表示已经释放，之后不再接受新的调用和帧。</summary>
        private int _disposed;

        /// <summary>已经成功交给通道发送的 RPC 帧数。</summary>
        private long _sentFrames;

        /// <summary>发送失败的 RPC 帧数。</summary>
        private long _sendFailures;

        /// <summary>已经解码并处理的 RPC 帧数。</summary>
        private long _receivedFrames;

        /// <summary>解码失败或字段非法的帧数。</summary>
        private long _malformedFrames;

        /// <summary>找不到对应调用或方法不匹配而丢弃的帧数。</summary>
        private long _droppedFrames;

        /// <summary>已经结束的调用数。</summary>
        private long _completedCalls;

        /// <summary>因为本地超时而结束的调用数。</summary>
        private long _timedOutCalls;

        /// <summary>
        /// 在给定通道上创建 RPC 客户端。构造属于冷路径，一次分配全部调用槽位和字典。
        /// </summary>
        /// <param name="channel">承载 RPC 帧的通道，不得为 null。调用方保留所有权，客户端不关闭也不释放它。</param>
        /// <param name="methods">方法注册表，不得为 null。客户端发起调用前要求方法已经登记。</param>
        /// <param name="options">客户端配置，可为 null；null 时使用默认容量和默认超时。</param>
        /// <exception cref="ArgumentNullException"><paramref name="channel"/> 或 <paramref name="methods"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">容量小于等于 0，或默认超时为负数、NaN、无穷大。</exception>
        public RpcClient(INetChannel channel, RpcMethodRegistry methods, RpcClientOptions? options = null)
        {
            if (channel == null)
            {
                throw new ArgumentNullException(nameof(channel));
            }

            if (methods == null)
            {
                throw new ArgumentNullException(nameof(methods));
            }

            int capacity = options == null ? RpcProtocol.DefaultClientCallCapacity : options.CallCapacity;
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "RPC 客户端调用容量必须大于 0。");
            }

            double defaultTimeout = options == null ? RpcProtocol.DefaultTimeoutSeconds : options.DefaultTimeoutSeconds;
            if (double.IsNaN(defaultTimeout) || double.IsInfinity(defaultTimeout) || defaultTimeout < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "RPC 客户端默认超时必须是非负数。");
            }

            _channel = channel;
            _methods = methods;
            _calls = new RpcClientCall[capacity];
            _freeSlots = new int[capacity];
            for (int i = 0; i < capacity; i++)
            {
                _calls[i] = new RpcClientCall(i);
                _freeSlots[i] = capacity - 1 - i;
            }

            _freeCount = capacity;
            _active = new Dictionary<long, int>(capacity);
            _defaultTimeoutSeconds = defaultTimeout;
            _nextCallId = 1;
        }

        /// <summary>绑定通道的实例编号，由组合根在创建通道时分配，同一进程内不重复。</summary>
        public int ConnectionId
        {
            get { return _channel.ConnectionId; }
        }

        /// <summary>绑定通道的类型。</summary>
        public NetChannelKind Kind
        {
            get { return _channel.Kind; }
        }

        /// <summary>绑定通道当前的状态快照，由通道自己在 IO 线程推进。</summary>
        public NetChannelState ChannelState
        {
            get { return _channel.State; }
        }

        /// <summary>同时存在的调用上限，构造时确定。</summary>
        public int CallCapacity
        {
            get { return _calls.Length; }
        }

        /// <summary>当前仍在进行的调用数。</summary>
        public int ActiveCallCount
        {
            get { return _active.Count; }
        }

        /// <summary>默认超时秒数，0 表示不在本地计时。</summary>
        public double DefaultTimeoutSeconds
        {
            get { return _defaultTimeoutSeconds; }
        }

        /// <summary>是否已经释放，释放后发起调用返回 0，收到的帧直接丢弃。</summary>
        public bool IsDisposed
        {
            get { return System.Threading.Volatile.Read(ref _disposed) != 0; }
        }

        /// <summary>
        /// 开始一次调用并返回调用号，调用方随后用 <see cref="SendRequest"/> 发请求。冷路径，不分配；
        /// 容量满、方法未登记或客户端已释放时返回 0。
        /// </summary>
        /// <param name="method">方法编号，必须是注册表里已登记的方法。</param>
        /// <param name="listener">响应和结束回调，不得为 null。客户端不持有它的所有权。</param>
        /// <param name="options">调用选项；默认结构体表示使用客户端默认超时。</param>
        /// <returns>大于 0 的调用号；没有可用槽位或参数不合法时返回 0。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        public long BeginCall(RpcMethodId method, IRpcCallListener listener, RpcCallOptions options = default)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            if (IsDisposed)
            {
                return 0;
            }

            if (!method.IsValid || !_methods.TryGetPath(method, out _))
            {
                this.Warning("RPC 方法未登记或编号无效，调用被忽略。");
                return 0;
            }

            if (_freeCount == 0)
            {
                this.Warning("RPC 客户端调用槽位已满，调用被忽略。");
                return 0;
            }

            double timeout = options.HasTimeout ? options.TimeoutSeconds : _defaultTimeoutSeconds;
            long callId = _nextCallId;
            _nextCallId = callId >= long.MaxValue ? 1 : callId + 1;

            int slot = _freeSlots[--_freeCount];
            RpcClientCall call = _calls[slot];
            call.CallId = callId;
            call.Method = method;
            call.Listener = listener;
            call.TimeoutSeconds = timeout;
            call.RemainingSeconds = timeout;
            call.TimeoutMilliseconds = ToTimeoutMilliseconds(timeout);
            call.RequestEnded = false;
            call.Completed = false;
            _active.Add(callId, slot);
            return callId;
        }

        /// <summary>
        /// 发起一元调用：开始调用、发送一条请求并标记请求流结束。发送失败会立即回调
        /// <see cref="IRpcCallListener.OnRpcCompleted"/> 并返回 0。热路径，正常路径零分配。
        /// </summary>
        /// <param name="method">方法编号，必须是已登记的方法。</param>
        /// <param name="request">请求负载，可为空；调用方保留所有权。</param>
        /// <param name="listener">响应和结束回调，不得为 null。</param>
        /// <param name="options">调用选项。</param>
        /// <returns>调用号；没有槽位或发送失败时返回 0。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        public long Unary(RpcMethodId method, ReadOnlySpan<byte> request, IRpcCallListener listener, RpcCallOptions options = default)
        {
            long callId = BeginCall(method, listener, options);
            if (callId == 0)
            {
                return 0;
            }

            if (!SendRequest(callId, request, true))
            {
                CompleteLocally(callId, RpcStatus.Unavailable, "发送 RPC 请求失败。");
                return 0;
            }

            return callId;
        }

        /// <summary>
        /// 发送一条请求负载。流式调用用 <paramref name="endStream"/> 标记最后一条；一元调用通常用 false，
        /// 由 <see cref="EndStream"/> 单独结束。未找到调用、已经结束请求流或通道发送失败时返回 false。
        /// </summary>
        /// <param name="callId">调用号。</param>
        /// <param name="payload">请求负载，可为空。</param>
        /// <param name="endStream">是否在这条请求上结束请求流。</param>
        /// <returns>成功交给通道返回 true。</returns>
        public bool SendRequest(long callId, ReadOnlySpan<byte> payload, bool endStream)
        {
            if (IsDisposed || !TryFindCall(callId, out RpcClientCall? call))
            {
                return false;
            }

            if (call!.RequestEnded)
            {
                return false;
            }

            RpcEnvelope envelope = new RpcEnvelope(
                callId,
                call.Method,
                RpcKind.Request,
                endStream ? RpcFlags.EndStream : RpcFlags.None,
                RpcStatus.Ok,
                null,
                call.TimeoutMilliseconds);

            if (!SendEnvelope(envelope, payload))
            {
                return false;
            }

            if (endStream)
            {
                call.RequestEnded = true;
            }

            return true;
        }

        /// <summary>
        /// 发送一条流式请求负载，不带结束标志。未找到调用或发送失败时返回 false。
        /// </summary>
        /// <param name="callId">调用号。</param>
        /// <param name="payload">请求负载，可为空。</param>
        /// <returns>成功交给通道返回 true。</returns>
        public bool SendStream(long callId, ReadOnlySpan<byte> payload)
        {
            return SendRequest(callId, payload, false);
        }

        /// <summary>
        /// 结束请求流，之后不会再发请求但调用还在等服务器响应。已经结束过时返回 true，保持幂等。
        /// 未找到调用或发送失败时返回 false。
        /// </summary>
        /// <param name="callId">调用号。</param>
        /// <returns>请求流已经结束或结束帧发送成功时返回 true。</returns>
        public bool EndStream(long callId)
        {
            if (IsDisposed || !TryFindCall(callId, out RpcClientCall? call))
            {
                return false;
            }

            if (call!.RequestEnded)
            {
                return true;
            }

            RpcEnvelope envelope = new RpcEnvelope(
                callId,
                call.Method,
                RpcKind.HalfClose,
                RpcFlags.None,
                RpcStatus.Ok);
            if (!SendEnvelope(envelope, ReadOnlySpan<byte>.Empty))
            {
                return false;
            }

            call.RequestEnded = true;
            return true;
        }

        /// <summary>
        /// 取消一次调用：尽力通知服务器，然后立即在本端以 <see cref="RpcStatus.Cancelled"/> 结束并回调。
        /// 未找到调用时返回 false。
        /// </summary>
        /// <param name="callId">调用号。</param>
        /// <param name="detail">取消说明，可为 null。只在回调里使用。</param>
        /// <returns>找到并取消时返回 true。</returns>
        public bool Cancel(long callId, string? detail = null)
        {
            if (IsDisposed || !TryFindCall(callId, out RpcClientCall? call))
            {
                return false;
            }

            RpcEnvelope envelope = new RpcEnvelope(
                callId,
                call!.Method,
                RpcKind.Cancel,
                RpcFlags.None,
                RpcStatus.Cancelled,
                detail);
            SendEnvelope(envelope, ReadOnlySpan<byte>.Empty);
            CompleteCall(call, RpcStatus.Cancelled, detail, false);
            return true;
        }

        /// <summary>
        /// 以给定状态结束本客户端上全部未完成的调用，不向对端发送任何帧。传输已经断开时由 Runtime 调用，
        /// 保证监听器一定能收到结束回调，不会永远挂起。回调在主拍线程触发，回调里可以安全地发起新调用。
        /// </summary>
        /// <param name="status">结束状态，通常是 <see cref="RpcStatus.Unavailable"/>。</param>
        /// <param name="detail">状态说明，可为 null。只在回调里使用。</param>
        /// <returns>本次结束的调用数；已经释放时返回 0。</returns>
        public int AbortCalls(RpcStatus status, string? detail = null)
        {
            if (IsDisposed)
            {
                return 0;
            }

            int completed = 0;
            for (int i = 0; i < _calls.Length; i++)
            {
                RpcClientCall call = _calls[i];
                if (call.CallId == 0 || call.Completed)
                {
                    continue;
                }

                CompleteCall(call, status, detail, false);
                completed++;
            }

            return completed;
        }

        /// <summary>
        /// 处理一条已经解码的 RPC 消息体。由 Runtime 的 <c>RpcModule</c> 在主拍调用；同时供服务器自检
        /// 和自定义宿主复用。解码失败只计数并写 Warning，不抛异常。
        /// </summary>
        /// <param name="body">完整的 RPC 消息体，只在本次调用期间有效。</param>
        public void HandleFrame(ReadOnlySpan<byte> body)
        {
            if (IsDisposed)
            {
                return;
            }

            if (!RpcEnvelopeCodec.TryRead(body, out RpcEnvelopeView view))
            {
                _malformedFrames++;
                this.Warning("收到无法解码的 RPC 帧，已丢弃。");
                return;
            }

            _receivedFrames++;
            if (!_active.TryGetValue(view.CallId, out int slot))
            {
                _droppedFrames++;
                return;
            }

            RpcClientCall call = _calls[slot];
            if (call.Method != view.Method)
            {
                _malformedFrames++;
                CompleteCall(call, RpcStatus.Internal, "RPC 响应的方法编号与调用不匹配。", false);
                return;
            }

            switch (view.Kind)
            {
                case RpcKind.Response:
                    call.Listener?.OnRpcMessage(new RpcResponseView(view.CallId, view.Method, view.Payload));
                    break;

                case RpcKind.End:
                    CompleteCall(
                        call,
                        view.Status,
                        view.GetStatusMessage(),
                        view.Status == RpcStatus.DeadlineExceeded);
                    break;

                case RpcKind.Cancel:
                    CompleteCall(call, RpcStatus.Cancelled, view.GetStatusMessage(), false);
                    break;

                default:
                    _malformedFrames++;
                    CompleteCall(call, RpcStatus.Internal, "客户端收到了非法的 RPC 帧类型。", false);
                    break;
            }
        }

        /// <summary>
        /// 推进本地超时计时。由 Runtime 的 <c>RpcModule</c> 每拍在消息派发之后调用；已经释放时是空操作。
        /// 热路径，正常路径零分配。
        /// </summary>
        /// <param name="deltaSeconds">本拍经过的秒数；负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            if (IsDisposed)
            {
                return;
            }

            if (deltaSeconds <= 0 || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds))
            {
                return;
            }

            for (int i = 0; i < _calls.Length; i++)
            {
                RpcClientCall call = _calls[i];
                if (call.CallId == 0 || call.Completed || call.TimeoutSeconds <= 0)
                {
                    continue;
                }

                call.RemainingSeconds -= deltaSeconds;
                if (call.RemainingSeconds > 0)
                {
                    continue;
                }

                RpcEnvelope envelope = new RpcEnvelope(
                    call.CallId,
                    call.Method,
                    RpcKind.Cancel,
                    RpcFlags.None,
                    RpcStatus.DeadlineExceeded,
                    "RPC 调用超时。");
                SendEnvelope(envelope, ReadOnlySpan<byte>.Empty);
                CompleteCall(call, RpcStatus.DeadlineExceeded, "RPC 调用超时。", true);
            }
        }

        /// <summary>拷贝一份客户端诊断快照。主拍调用，不分配。</summary>
        /// <returns>调用当下的计数。</returns>
        public RpcStats CopyStats()
        {
            return new RpcStats(
                _sentFrames,
                _receivedFrames,
                _malformedFrames,
                _droppedFrames,
                _active.Count,
                _completedCalls,
                _timedOutCalls);
        }

        /// <summary>
        /// 释放客户端：清空全部调用槽位，不回调监听器，也不关闭绑定通道。重复调用是空操作。
        /// 调用前应先停止把帧转给本实例；通道由创建者负责关闭。
        /// </summary>
        public void Dispose()
        {
            if (System.Threading.Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            for (int i = 0; i < _calls.Length; i++)
            {
                RpcClientCall call = _calls[i];
                call.CallId = 0;
                call.Method = RpcMethodId.Invalid;
                call.Listener = null;
                call.RequestEnded = false;
                call.Completed = true;
                call.RemainingSeconds = 0;
                call.TimeoutSeconds = 0;
                call.TimeoutMilliseconds = 0;
                _freeSlots[i] = _calls.Length - 1 - i;
            }

            _freeCount = _calls.Length;
            _active.Clear();
        }

        /// <summary>按调用号找活动调用；找不到时写入 null。纯查找。</summary>
        /// <param name="callId">调用号。</param>
        /// <param name="call">找到时为调用对象，否则为 null。</param>
        /// <returns>找到且未结束时返回 true。</returns>
        private bool TryFindCall(long callId, out RpcClientCall? call)
        {
            if (_active.TryGetValue(callId, out int slot))
            {
                RpcClientCall found = _calls[slot];
                if (!found.Completed)
                {
                    call = found;
                    return true;
                }
            }

            call = null;
            return false;
        }

        /// <summary>按调用号在本端结束一次调用，找不到时忽略。</summary>
        /// <param name="callId">调用号。</param>
        /// <param name="status">结束状态。</param>
        /// <param name="detail">状态说明，可为 null。</param>
        private void CompleteLocally(long callId, RpcStatus status, string? detail)
        {
            if (TryFindCall(callId, out RpcClientCall? call))
            {
                CompleteCall(call!, status, detail, false);
            }
        }

        /// <summary>
        /// 结束一次调用：先从活动表移除并归还槽位，再回调监听器。回调里可以安全地发起新调用或取消别的调用。
        /// </summary>
        /// <param name="call">要结束的调用，不得为 null。</param>
        /// <param name="status">结束状态。</param>
        /// <param name="detail">状态说明，可为 null。</param>
        /// <param name="timedOut">是否是本地超时，计入超时统计。</param>
        private void CompleteCall(RpcClientCall call, RpcStatus status, string? detail, bool timedOut)
        {
            if (call.Completed)
            {
                return;
            }

            call.Completed = true;
            _active.Remove(call.CallId);
            _freeSlots[_freeCount++] = call.Slot;
            _completedCalls++;
            if (timedOut)
            {
                _timedOutCalls++;
            }

            long callId = call.CallId;
            RpcMethodId method = call.Method;
            IRpcCallListener? listener = call.Listener;
            call.CallId = 0;
            call.Method = RpcMethodId.Invalid;
            call.Listener = null;
            call.RequestEnded = false;
            call.RemainingSeconds = 0;
            call.TimeoutSeconds = 0;
            call.TimeoutMilliseconds = 0;

            if (listener != null)
            {
                listener.OnRpcCompleted(new RpcCompletion(callId, method, status, detail));
            }
        }

        /// <summary>
        /// 编码并发送一条信封。缓冲从数组池借入并在 finally 归还，通道会在返回前复制帧体。
        /// </summary>
        /// <param name="envelope">信封描述。</param>
        /// <param name="payload">业务负载，可为空。</param>
        /// <returns>成功交给通道返回 true。</returns>
        private bool SendEnvelope(in RpcEnvelope envelope, ReadOnlySpan<byte> payload)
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

                bool sent = _channel.Send(RpcProtocol.MessageId, new ReadOnlySpan<byte>(buffer, 0, written));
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

        /// <summary>把秒数换算成信封里的相对毫秒数，0 保持 0，结果在 1 到 uint.MaxValue 之间。</summary>
        /// <param name="seconds">超时秒数。</param>
        /// <returns>相对毫秒数。</returns>
        private static uint ToTimeoutMilliseconds(double seconds)
        {
            if (seconds <= 0)
            {
                return 0;
            }

            double milliseconds = Math.Ceiling(seconds * 1000.0);
            if (milliseconds <= 1)
            {
                return 1;
            }

            if (milliseconds >= uint.MaxValue)
            {
                return uint.MaxValue;
            }

            return (uint)milliseconds;
        }

        /// <summary>
        /// 客户端内部的一次调用状态。对象在构造时一次创建，槽位复用；结束后字段清零，
        /// 不依赖「新对象默认是 0」。
        /// </summary>
        internal sealed class RpcClientCall
        {
            /// <summary>在 <see cref="_calls"/> 里的槽位下标，结束归还时写回空闲栈。</summary>
            internal readonly int Slot;

            /// <summary>调用号，0 表示空闲。</summary>
            internal long CallId;

            /// <summary>方法编号。</summary>
            internal RpcMethodId Method;

            /// <summary>响应和结束回调，结束后置空。</summary>
            internal IRpcCallListener? Listener;

            /// <summary>本次调用使用的超时秒数，0 表示不计时。</summary>
            internal double TimeoutSeconds;

            /// <summary>剩余超时秒数，每拍递减。</summary>
            internal double RemainingSeconds;

            /// <summary>发给服务器的相对超时毫秒数，0 表示没有。</summary>
            internal uint TimeoutMilliseconds;

            /// <summary>客户端是否已经结束请求流。</summary>
            internal bool RequestEnded;

            /// <summary>调用是否已经结束。</summary>
            internal bool Completed;

            /// <summary>创建调用状态并记录槽位下标。</summary>
            /// <param name="slot">槽位下标。</param>
            internal RpcClientCall(int slot)
            {
                Slot = slot;
            }
        }
    }
}
