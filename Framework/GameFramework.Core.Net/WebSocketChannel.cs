using System;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using GameFramework.Logging;
using GameFramework.Threading;

namespace GameFramework.Net
{
    /// <summary>
    /// WebSocket 客户端通道，位于 Core.Net。用 BCL <see cref="ClientWebSocket"/> 完成握手，
    /// 之后有两条专用 IO 线程：一条接收二进制消息，一条把已编码协议帧写成二进制消息。
    /// 收到的字节进入接收队列，由工作线程池按与 TCP 相同的 <see cref="NetFrameDecoder"/> 还原成帧。
    /// <para>
    /// 层：Core.Net 的传输实现。一条 WebSocket 二进制消息可以包含一个或多个协议帧，
    /// 半个协议帧也可以跨消息拼接；文本帧视为协议错误并关闭通道。业务只按协议号注册处理器。
    /// </para>
    /// <para>
    /// 寿命与分配：握手、线程和 <see cref="ClientWebSocket"/> 属于冷路径。
    /// 通道自己的收发循环只租用基类缓冲；<c>SendAsync</c> / <c>ReceiveAsync</c> 内部是否分配由 BCL 决定。
    /// </para>
    /// <para>
    /// 线程：<see cref="Connect"/> 可在主拍调用并立即返回；<see cref="Send"/> 任意线程可调用；
    /// <see cref="NetChannelBase.Close"/> 任意线程可调用，重复调用是空操作。
    /// WebGL 没有 <see cref="ClientWebSocket"/>，连接线程会投递错误并关闭。
    /// </para>
    /// </summary>
    internal sealed class WebSocketChannel : NetChannelBase
    {
        /// <summary>通道配置，构造时校验，之后只读。</summary>
        private readonly WebSocketChannelOptions _options;

        /// <summary>已经校验过的绝对地址。构造时解析一次，连接线程只读。</summary>
        private readonly Uri _uri;

        /// <summary>发送线程唤醒信号。关闭时释放一次，让发送线程退出。</summary>
        private readonly SemaphoreSlim _sendSignal;

        /// <summary>收发取消源。关闭时取消，用来打断阻塞中的握手和收发。通道释放时释放。</summary>
        private readonly CancellationTokenSource _lifetime;

        /// <summary>当前套接字；握手成功前为 null，关闭时中止。</summary>
        private ClientWebSocket? _socket;

        /// <summary>连接线程，握手完成后退出。</summary>
        private Thread? _connectThread;

        /// <summary>接收线程，握手成功后启动。</summary>
        private Thread? _receiveThread;

        /// <summary>发送线程，握手成功后启动。</summary>
        private Thread? _sendThread;

        /// <summary>1 表示已经启动过连接，避免重复连接。</summary>
        private int _connectStarted;

        /// <summary>
        /// 创建 WebSocket 客户端通道。构造属于冷路径分配，不发起握手。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。通道只读，不释放。</param>
        /// <param name="dispatcher">公共分发器，不得为 null。通道不释放它。</param>
        /// <param name="workers">解析工作线程池，不得为 null。通道不停止它。</param>
        /// <param name="connectionId">通道实例编号，由创建者分配。</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/>、<paramref name="dispatcher"/> 或 <paramref name="workers"/> 为 null。</exception>
        /// <exception cref="ArgumentException">地址不是 <c>ws</c> 或 <c>wss</c> 的绝对 URI，或子协议含空白。</exception>
        /// <exception cref="ArgumentOutOfRangeException">数值参数不在允许范围。</exception>
        public WebSocketChannel(
            WebSocketChannelOptions options,
            NetDispatcher dispatcher,
            WorkerPool workers,
            int connectionId = 0)
            : base(
                NetChannelKind.WebSocket,
                connectionId,
                dispatcher,
                workers,
                ValidateQueue(options),
                ValidateReceiveBuffer(options),
                ValidateMaxBody(options),
                ValidateParseBatch(options),
                ValidateTuning(options))
        {
            _options = options;
            _uri = CreateUri(options.Url);
            _sendSignal = new SemaphoreSlim(0);
            _lifetime = new CancellationTokenSource();
        }

        /// <summary>
        /// 启动握手。立即返回 true 表示连接线程已经启动，结果通过通道事件
        /// <see cref="NetChannelEventKind.Connected"/> 或 <see cref="NetChannelEventKind.Error"/> 通知。
        /// 已经连接、正在连接或已经关闭时返回 false。
        /// </summary>
        /// <returns>连接线程成功启动返回 true。</returns>
        public bool Connect()
        {
            if (State != NetChannelState.Created)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _connectStarted, 1, 0) != 0)
            {
                return false;
            }

            SetState(NetChannelState.Connecting);
            Thread thread = new Thread(ConnectLoop)
            {
                IsBackground = true,
                Name = "GF-WsConnect-" + ConnectionId,
            };
            _connectThread = thread;
            try
            {
                thread.Start();
                return true;
            }
            catch (Exception exception)
            {
                this.Error(exception);
                PostError(exception);
                Close();
                return false;
            }
        }

        /// <summary>
        /// 把一条消息交给编码和发送队列。握手成功后才接受；开启批量时可能先进入批量缓冲。
        /// 队列满或已经关闭时返回 false。调用返回后调用方可以释放消息体。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为空。</param>
        /// <returns>成功进入发送队列或批量缓冲返回 true。</returns>
        public override bool Send(ushort messageId, ReadOnlySpan<byte> body)
        {
            if (State != NetChannelState.Connected)
            {
                return false;
            }

            return TryEnqueueFrame(messageId, body);
        }

        /// <summary>
        /// 有新帧入队时唤醒发送线程。由基类在持发送锁时调用；信号量已经释放时忽略。
        /// </summary>
        protected override void OnSendEnqueued()
        {
            try
            {
                _sendSignal.Release();
            }
            catch (SemaphoreFullException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        /// <summary>
        /// 取消收发、中止套接字并回收 IO 线程。由基类 <see cref="NetChannelBase.Close"/> 调用一次。
        /// </summary>
        protected override void OnCloseCore()
        {
            try
            {
                _lifetime.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            ClientWebSocket? socket = _socket;
            if (socket != null)
            {
                try
                {
                    socket.Abort();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }
            }

            try
            {
                _sendSignal.Release();
            }
            catch (SemaphoreFullException)
            {
            }
            catch (ObjectDisposedException)
            {
            }

            JoinThread(_receiveThread);
            JoinThread(_sendThread);
            JoinThread(_connectThread);
        }

        /// <summary>
        /// 释放通道资源。先由基类关闭并归还缓冲，再释放套接字、取消源和发送信号量。
        /// </summary>
        public override void Dispose()
        {
            base.Dispose();
            ClientWebSocket? socket = _socket;
            _socket = null;
            if (socket != null)
            {
                socket.Dispose();
            }

            _lifetime.Dispose();
            _sendSignal.Dispose();
        }

        /// <summary>
        /// 连接线程主体：创建套接字、带超时地握手、启动收发线程。失败时投递错误并关闭通道。
        /// </summary>
        private void ConnectLoop()
        {
            ClientWebSocket? socket = null;
            try
            {
                socket = new ClientWebSocket();
                if (_options.KeepAliveIntervalMilliseconds == 0)
                {
                    socket.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan;
                }
                else
                {
                    socket.Options.KeepAliveInterval = TimeSpan.FromMilliseconds(_options.KeepAliveIntervalMilliseconds);
                }

                if (!string.IsNullOrEmpty(_options.SubProtocol))
                {
                    socket.Options.AddSubProtocol(_options.SubProtocol);
                }

                using (CancellationTokenSource connectTimeout = new CancellationTokenSource(_options.ConnectTimeoutMilliseconds))
                using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, connectTimeout.Token))
                {
                    socket.ConnectAsync(_uri, linked.Token).GetAwaiter().GetResult();
                }

                if (IsClosing)
                {
                    socket.Abort();
                    socket.Dispose();
                    return;
                }

                _socket = socket;
                socket = null;
                SetState(NetChannelState.Connected);
                PostConnected();

                Thread send = new Thread(SendLoop)
                {
                    IsBackground = true,
                    Name = "GF-WsSend-" + ConnectionId,
                };
                _sendThread = send;
                send.Start();

                Thread receive = new Thread(ReceiveLoop)
                {
                    IsBackground = true,
                    Name = "GF-WsReceive-" + ConnectionId,
                };
                _receiveThread = receive;
                receive.Start();
            }
            catch (Exception exception)
            {
                if (socket != null)
                {
                    try
                    {
                        socket.Abort();
                        socket.Dispose();
                    }
                    catch (Exception closeException)
                    {
                        this.Error(closeException);
                    }
                }

                if (!IsClosing)
                {
                    Exception reported = exception;
                    if (exception is OperationCanceledException && !_lifetime.IsCancellationRequested)
                    {
                        reported = new TimeoutException("WebSocket 连接超时：" + _options.Url);
                    }

                    this.Error(reported);
                    PostError(reported);
                    Close();
                }
            }
        }

        /// <summary>
        /// 接收线程主体：把二进制消息的每个片段放进接收队列；文本帧、远端关闭或出错时结束通道。
        /// </summary>
        private void ReceiveLoop()
        {
            ClientWebSocket? socket = _socket;
            if (socket == null)
            {
                return;
            }

            while (!IsClosing)
            {
                NetReceiveBuffer buffer = RentReceiveBufferForReceive(_options.ReceiveBufferSize);
                bool handedOff = false;
                try
                {
                    ArraySegment<byte> segment = new ArraySegment<byte>(buffer.Buffer, 0, buffer.Buffer.Length);
                    WebSocketReceiveResult result = socket.ReceiveAsync(segment, _lifetime.Token).GetAwaiter().GetResult();
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }

                    if (result.MessageType != WebSocketMessageType.Binary)
                    {
                        if (!IsClosing)
                        {
                            PostError(new InvalidDataException("WebSocket 收到文本帧，通道只接受二进制协议帧。"));
                        }

                        break;
                    }

                    if (result.Count <= 0)
                    {
                        continue;
                    }

                    buffer.Length = result.Count;
                    NoteReceivedBytes(result.Count);
                    QueueReceived(buffer);
                    handedOff = true;
                }
                catch (Exception exception)
                {
                    if (!IsClosing)
                    {
                        this.Error(exception);
                        PostError(exception);
                    }

                    break;
                }
                finally
                {
                    if (!handedOff)
                    {
                        ReturnReceiveBuffer(buffer);
                    }
                }
            }

            if (!IsClosing)
            {
                Close();
            }
        }

        /// <summary>
        /// 发送线程主体：等待信号、取出已编码帧，每帧作为一条二进制 WebSocket 消息发出。
        /// 写失败时投递错误并关闭通道。
        /// </summary>
        private void SendLoop()
        {
            ClientWebSocket? socket = _socket;
            if (socket == null)
            {
                return;
            }

            while (!IsClosing)
            {
                try
                {
                    _sendSignal.Wait(_lifetime.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                while (!IsClosing && TryDequeueSend(out NetSendBuffer? buffer))
                {
                    try
                    {
                        ArraySegment<byte> segment = new ArraySegment<byte>(buffer!.Buffer, 0, buffer.Length);
                        socket.SendAsync(segment, WebSocketMessageType.Binary, true, _lifetime.Token).GetAwaiter().GetResult();
                        NoteSentFrame(buffer.Length);
                    }
                    catch (Exception exception)
                    {
                        if (!IsClosing)
                        {
                            this.Error(exception);
                            PostError(exception);
                        }

                        Close();
                        return;
                    }
                    finally
                    {
                        ReturnSendBuffer(buffer!);
                    }
                }
            }
        }

        /// <summary>等待一条 IO 线程退出；当前线程自己或线程为空时直接返回。</summary>
        /// <param name="thread">要等待的线程，可为 null。</param>
        private void JoinThread(Thread? thread)
        {
            if (thread == null || ReferenceEquals(thread, Thread.CurrentThread))
            {
                return;
            }

            try
            {
                thread.Join(1000);
            }
            catch (ThreadStateException)
            {
            }
        }

        /// <summary>校验配置对象非空并返回队列容量，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>队列容量。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">队列容量小于等于 0。</exception>
        private static int ValidateQueue(WebSocketChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.QueueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "WebSocket 队列容量必须大于 0。");
            }

            return options.QueueCapacity;
        }

        /// <summary>校验接收缓冲大小，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>接收缓冲大小。</returns>
        /// <exception cref="ArgumentOutOfRangeException">接收缓冲小于等于 0。</exception>
        private static int ValidateReceiveBuffer(WebSocketChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.ReceiveBufferSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "WebSocket 接收缓冲必须大于 0。");
            }

            return options.ReceiveBufferSize;
        }

        /// <summary>校验消息体上限、地址、超时、保活和子协议，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>消息体上限。</returns>
        /// <exception cref="ArgumentException">地址或子协议非法。</exception>
        /// <exception cref="ArgumentOutOfRangeException">消息体上限、握手超时或保活间隔不在允许范围。</exception>
        private static int ValidateMaxBody(WebSocketChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            CreateUri(options.Url);
            if (!string.IsNullOrEmpty(options.SubProtocol))
            {
                string protocol = options.SubProtocol;
                for (int i = 0; i < protocol.Length; i++)
                {
                    char ch = protocol[i];
                    if (char.IsWhiteSpace(ch) || ch == ',')
                    {
                        throw new ArgumentException("WebSocket 子协议不能包含空白或逗号。", nameof(options));
                    }
                }
            }

            if (options.ConnectTimeoutMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "WebSocket 连接超时必须大于 0。");
            }

            if (options.KeepAliveIntervalMilliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "WebSocket 保活间隔不能为负数。");
            }

            if (options.MaxBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "WebSocket 消息体上限必须大于 0。");
            }

            return options.MaxBodyLength;
        }

        /// <summary>校验解析批量，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>解析批量。</returns>
        /// <exception cref="ArgumentOutOfRangeException">解析批量小于等于 0。</exception>
        private static int ValidateParseBatch(WebSocketChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.ParseBatchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "WebSocket 解析批量必须大于 0。");
            }

            return options.ParseBatchSize;
        }

        /// <summary>校验发送优化配置非空并返回，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>压缩和批量配置，不为 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 或其 <c>Tuning</c> 为 null。</exception>
        private static NetChannelTuning ValidateTuning(WebSocketChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.Tuning == null)
            {
                throw new ArgumentNullException(nameof(options), "WebSocket 发送优化配置不能为 null。");
            }

            return options.Tuning;
        }

        /// <summary>把地址解析成绝对的 <c>ws</c> 或 <c>wss</c> URI。</summary>
        /// <param name="url">调用方传入的地址。</param>
        /// <returns>绝对 URI。</returns>
        /// <exception cref="ArgumentException">地址为空、不是绝对 URI，或方案不是 ws / wss。</exception>
        private static Uri CreateUri(string url)
        {
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            {
                throw new ArgumentException("WebSocket 地址必须是绝对 URI。", nameof(url));
            }

            if (!string.Equals(uri.Scheme, "ws", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, "wss", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("WebSocket 地址的方案必须是 ws 或 wss。", nameof(url));
            }

            if (string.IsNullOrEmpty(uri.Host))
            {
                throw new ArgumentException("WebSocket 地址缺少主机名。", nameof(url));
            }

            return uri;
        }
    }
}
