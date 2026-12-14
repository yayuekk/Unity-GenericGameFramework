using System;
using System.Net.Sockets;
using System.Threading;
using GameFramework.Logging;
using GameFramework.Threading;

namespace GameFramework.Net
{
    /// <summary>
    /// KCP 客户端通道，位于 Core.Net。在 UDP 之上运行自研 <see cref="KcpCore"/>，提供可靠、
    /// 有序和分片重组的消息传输；业务仍然只按协议号收发，不需要关心丢包和乱序。
    /// <para>
    /// 层：Core.Net 的传输实现。KCP 段由 Core.Net 处理，帧头、校验和与协议号分发复用
    /// <see cref="NetFrameDecoder"/> 和 <see cref="NetDispatcher"/>。
    /// </para>
    /// <para>
    /// 寿命与分配：连接、Socket 和线程启动属于冷路径。连接成功后发送帧从池里取缓冲，
    /// KCP 会话、重传队列和输出缓冲在连接时一次分配；正常收发不分配，消息体缓冲从数组池借还。
    /// </para>
    /// <para>
    /// 线程：<see cref="Connect"/> 可在主拍调用并立即返回；<see cref="Send"/> 任意线程可调用；
    /// 接收线程只做 UDP 收包和 KCP 输入，定时线程负责 KCP 刷新和发送，帧解析仍交给
    /// <see cref="WorkerPool"/>。<see cref="NetChannelBase.Close"/> 任意线程可调用，重复调用是空操作。
    /// </para>
    /// </summary>
    internal sealed class KcpChannel : NetChannelBase, IKcpOutput
    {
        /// <summary>单个定时周期最多从发送队列取出多少帧交给 KCP，避免长时间占住锁。</summary>
        private const int MaxFramesPerTick = 64;

        /// <summary>一次接收循环最多取出多少条完整消息，避免长时间占住接收线程。</summary>
        private const int MaxMessagesPerDrain = 128;

        /// <summary>通道配置，构造时校验，之后只读。</summary>
        private readonly KcpChannelOptions _options;

        /// <summary>保护 KCP 会话、Socket 引用和连接状态的锁。KCP 核心本身不是线程安全的。</summary>
        private readonly object _sync;

        /// <summary>当前 KCP 会话；连接成功前和关闭后为 null。</summary>
        private KcpCore? _kcp;

        /// <summary>当前 UDP Socket；连接成功前和关闭后为 null。</summary>
        private Socket? _socket;

        /// <summary>连接线程，建立 UDP 连接后退出。</summary>
        private Thread? _connectThread;

        /// <summary>接收线程，阻塞读取 UDP 数据报。</summary>
        private Thread? _receiveThread;

        /// <summary>定时线程，按间隔调用 KCP 刷新并发送。</summary>
        private Thread? _tickThread;

        /// <summary>1 表示已经启动过连接，避免重复连接。</summary>
        private int _connectStarted;

        /// <summary>1 表示 KCP 输出发送失败，由定时线程负责关闭通道。</summary>
        private int _outputFailed;

        /// <summary>最近一次 KCP 输出失败的错误对象，关闭通道前读取并清空。</summary>
        private Exception? _outputError;

        /// <summary>
        /// 创建 KCP 客户端通道。构造属于启动期分配，不创建 Socket，也不发起连接。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。通道只读，不释放。</param>
        /// <param name="dispatcher">公共分发器，不得为 null。通道不释放它。</param>
        /// <param name="workers">解析工作线程池，不得为 null。通道不停止它。</param>
        /// <param name="connectionId">通道实例编号，由创建者分配。</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/>、<paramref name="dispatcher"/> 或 <paramref name="workers"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="options"/> 的地址为空或端口越界。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> 的数值参数不在允许范围。</exception>
        public KcpChannel(
            KcpChannelOptions options,
            NetDispatcher dispatcher,
            WorkerPool workers,
            int connectionId = 0)
            : base(
                NetChannelKind.Kcp,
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
            _sync = new object();
        }

        /// <summary>
        /// 启动连接。UDP 没有握手，Socket 连接成功后立即投递
        /// <see cref="NetChannelEventKind.Connected"/>；失败投递 <see cref="NetChannelEventKind.Error"/>。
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
                Name = "GF-KcpConnect-" + ConnectionId,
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
        /// 把一条消息编码后放进发送队列。连接成功后才接受；队列满、KCP 背压或已经关闭时返回 false。
        /// 调用返回后调用方可以释放消息体。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为空。</param>
        /// <returns>成功进入发送队列返回 true。</returns>
        public override bool Send(ushort messageId, ReadOnlySpan<byte> body)
        {
            if (State != NetChannelState.Connected)
            {
                return false;
            }

            return TryEnqueueFrame(messageId, body);
        }

        /// <summary>
        /// 有新帧入队时不需要唤醒：KCP 定时线程每个刷新周期主动从发送队列取帧。
        /// </summary>
        protected override void OnSendEnqueued()
        {
        }

        /// <summary>
        /// 关闭 UDP Socket、停止定时线程并释放 KCP 会话。由基类 <see cref="NetChannelBase.Close"/> 调用一次。
        /// 先从字段摘下会话和 Socket，再在锁外释放，避免与定时线程互相等待。
        /// </summary>
        protected override void OnCloseCore()
        {
            KcpCore? kcp;
            Socket? socket;
            lock (_sync)
            {
                kcp = _kcp;
                _kcp = null;
                socket = _socket;
                _socket = null;
            }

            if (kcp != null)
            {
                kcp.Dispose();
            }

            if (socket != null)
            {
                try
                {
                    socket.Close();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }
            }

            JoinThread(_tickThread);
            JoinThread(_receiveThread);
            JoinThread(_connectThread);
        }

        /// <summary>
        /// KCP 输出回调，在定时线程的刷新过程中调用。把一个 UDP 数据报写到已连接的 Socket。
        /// 发送失败只记录错误并置标志，由定时线程在锁外关闭通道。
        /// </summary>
        /// <param name="buffer">输出缓冲，由 KCP 会话持有。</param>
        /// <param name="offset">数据报起始位置。</param>
        /// <param name="length">数据报字节数。</param>
        void IKcpOutput.OnKcpOutput(byte[] buffer, int offset, int length)
        {
            Socket? socket = _socket;
            if (socket == null || length <= 0)
            {
                return;
            }

            try
            {
                int sent = socket.Send(buffer, offset, length, SocketFlags.None);
                if (sent != length)
                {
                    throw new SocketException((int)SocketError.MessageSize);
                }
            }
            catch (Exception exception)
            {
                if (!IsClosing)
                {
                    Interlocked.Exchange(ref _outputError, exception);
                    Volatile.Write(ref _outputFailed, 1);
                    this.Error(exception);
                }
            }
        }

        /// <summary>
        /// 连接线程主体：创建 UDP Socket、连接服务器、创建 KCP 会话并启动接收与定时线程。
        /// 失败时投递错误并关闭通道。
        /// </summary>
        private void ConnectLoop()
        {
            Socket? socket = null;
            KcpCore? kcp = null;
            try
            {
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect(_options.Host, _options.Port);
                if (IsClosing)
                {
                    socket.Close();
                    return;
                }

                kcp = new KcpCore(_options.Conv, this, _options.Mtu);
                kcp.SetWindowSize(_options.SendWindow, _options.ReceiveWindow);
                kcp.SetNoDelay(
                    _options.NoDelay ? 1 : 0,
                    _options.UpdateIntervalMilliseconds,
                    _options.FastResend,
                    _options.NoCongestionControl);

                lock (_sync)
                {
                    if (IsClosing)
                    {
                        kcp.Dispose();
                        socket.Close();
                        return;
                    }

                    _socket = socket;
                    _kcp = kcp;

                    Thread tick = new Thread(TickLoop)
                    {
                        IsBackground = true,
                        Name = "GF-KcpTick-" + ConnectionId,
                    };
                    _tickThread = tick;
                    tick.Start();

                    Thread receive = new Thread(ReceiveLoop)
                    {
                        IsBackground = true,
                        Name = "GF-KcpReceive-" + ConnectionId,
                    };
                    _receiveThread = receive;
                    receive.Start();

                    SetState(NetChannelState.Connected);
                    PostConnected();
                }
            }
            catch (Exception exception)
            {
                if (kcp != null)
                {
                    kcp.Dispose();
                }

                if (socket != null)
                {
                    try
                    {
                        socket.Close();
                    }
                    catch (Exception closeException)
                    {
                        this.Error(closeException);
                    }
                }

                if (!IsClosing)
                {
                    this.Error(exception);
                    PostError(exception);
                    Close();
                }
            }
        }

        /// <summary>
        /// 定时线程主体：每隔配置的毫秒数把发送队列里的帧交给 KCP，然后刷新 KCP。
        /// KCP 的 ACK、重传和窗口探测都由这次刷新驱动。
        /// </summary>
        private void TickLoop()
        {
            int interval = _options.UpdateIntervalMilliseconds;
            while (!IsClosing)
            {
                try
                {
                    Thread.Sleep(interval);
                }
                catch (ThreadInterruptedException)
                {
                    return;
                }

                if (IsClosing)
                {
                    return;
                }

                bool deadLink;
                lock (_sync)
                {
                    KcpCore? kcp = _kcp;
                    if (kcp == null)
                    {
                        return;
                    }

                    DrainSendQueue(kcp);
                    kcp.Update(unchecked((uint)Environment.TickCount));
                    deadLink = kcp.IsDeadLink;
                }

                if (deadLink)
                {
                    if (!IsClosing)
                    {
                        PostError(new TimeoutException("KCP 重传次数超过上限，连接判定为死亡。"));
                        Close();
                    }

                    return;
                }

                if (Volatile.Read(ref _outputFailed) != 0)
                {
                    Exception? error = Interlocked.Exchange(ref _outputError, null);
                    Volatile.Write(ref _outputFailed, 0);
                    if (!IsClosing)
                    {
                        if (error != null)
                        {
                            PostError(error, "KCP 数据报发送失败，连接关闭。");
                        }

                        Close();
                    }

                    return;
                }
            }
        }

        /// <summary>
        /// 把基类发送队列里的帧交给 KCP。KCP 在发送窗口外排队，这里用待发段数做背压，
        /// 超过两倍发送窗口就留到下一个周期，让上层 <see cref="Send"/> 得到 false。
        /// </summary>
        /// <param name="kcp">当前 KCP 会话，不得为 null。</param>
        private void DrainSendQueue(KcpCore kcp)
        {
            int limit = _options.SendWindow > int.MaxValue / 2 ? int.MaxValue : _options.SendWindow * 2;
            int processed = 0;
            while (processed < MaxFramesPerTick && kcp.WaitSend < limit && TryDequeueSend(out NetSendBuffer? buffer))
            {
                try
                {
                    int result = kcp.Send(new ReadOnlySpan<byte>(buffer!.Buffer, 0, buffer.Length));
                    if (result == 0)
                    {
                        NoteSentFrame(buffer.Length);
                    }
                    else
                    {
                        this.Warning("KCP 消息超过 255 个段或为空，发送被忽略。");
                    }
                }
                finally
                {
                    ReturnSendBuffer(buffer!);
                }

                processed++;
            }
        }

        /// <summary>
        /// 接收线程主体：阻塞读取一个 UDP 数据报，交给 KCP 输入，然后取出已经重组成完整消息的帧
        /// 放进基类接收队列，由工作线程池解析。
        /// </summary>
        private void ReceiveLoop()
        {
            while (!IsClosing)
            {
                NetReceiveBuffer buffer = RentReceiveBufferForReceive(_options.ReceiveBufferSize);
                try
                {
                    int received;
                    try
                    {
                        Socket? socket = _socket;
                        if (socket == null)
                        {
                            return;
                        }

                        received = socket.Receive(buffer.Buffer, 0, buffer.Buffer.Length, SocketFlags.None);
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (SocketException exception)
                    {
                        if (!IsClosing)
                        {
                            this.Error(exception);
                            PostError(exception);
                        }

                        return;
                    }

                    if (received <= 0)
                    {
                        continue;
                    }

                    lock (_sync)
                    {
                        KcpCore? kcp = _kcp;
                        if (kcp == null)
                        {
                            return;
                        }

                        int result = kcp.Input(new ReadOnlySpan<byte>(buffer.Buffer, 0, received));
                        if (result < 0 && !IsClosing)
                        {
                            this.Warning("KCP 数据报格式非法或会话号不匹配，已丢弃。");
                        }
                    }

                    DrainReceivedMessages();
                }
                finally
                {
                    ReturnReceiveBuffer(buffer);
                }
            }

            if (!IsClosing)
            {
                Close();
            }
        }

        /// <summary>
        /// 从 KCP 接收队列取出已经完整重组的消息，放进基类接收队列。
        /// 每条消息拥有一个从池里取的接收缓冲；接纳后所有权转给解析任务。
        /// </summary>
        private void DrainReceivedMessages()
        {
            for (int i = 0; i < MaxMessagesPerDrain; i++)
            {
                NetReceiveBuffer? message = TryReceiveMessage();
                if (message == null)
                {
                    return;
                }

                QueueReceived(message);
            }
        }

        /// <summary>
        /// 尝试从 KCP 取出一条完整消息并复制进接收缓冲。没有完整消息时返回 null。
        /// 返回的缓冲由调用方交给 <see cref="NetChannelBase.QueueReceived"/> 或归还。
        /// </summary>
        /// <returns>装有一条完整消息的接收缓冲；没有完整消息时为 null。</returns>
        private NetReceiveBuffer? TryReceiveMessage()
        {
            lock (_sync)
            {
                KcpCore? kcp = _kcp;
                if (kcp == null)
                {
                    return null;
                }

                int size = kcp.PeekSize();
                if (size < 0)
                {
                    return null;
                }

                NetReceiveBuffer buffer = RentReceiveBufferForReceive(size);
                int received = kcp.Receive(new Span<byte>(buffer.Buffer, 0, size));
                if (received < 0)
                {
                    ReturnReceiveBuffer(buffer);
                    return null;
                }

                buffer.Length = received;
                return buffer;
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

        /// <summary>校验队列容量，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>队列容量。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">队列容量小于等于 0。</exception>
        private static int ValidateQueue(KcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.QueueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 队列容量必须大于 0。");
            }

            return options.QueueCapacity;
        }

        /// <summary>校验接收缓冲、地址、端口、会话号、MTU、窗口和刷新间隔，返回接收缓冲大小。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>接收缓冲大小。</returns>
        /// <exception cref="ArgumentException">地址为空或端口越界。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一数值参数不在允许范围。</exception>
        private static int ValidateReceiveBuffer(KcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (string.IsNullOrEmpty(options.Host))
            {
                throw new ArgumentException("KCP 服务器地址不能为空。", nameof(options));
            }

            if (options.Port <= 0 || options.Port > 65535)
            {
                throw new ArgumentException("KCP 服务器端口必须在 1 到 65535 之间。", nameof(options));
            }

            if (options.Mtu < 50 || options.Mtu > 65507)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP MTU 必须在 50 到 65507 之间。");
            }

            if (options.SendWindow <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 发送窗口必须大于 0。");
            }

            if (options.ReceiveWindow <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 接收窗口必须大于 0。");
            }

            if (options.UpdateIntervalMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 刷新间隔必须大于 0。");
            }

            if (options.FastResend < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 快速重传阈值不能为负数。");
            }

            if (options.ReceiveBufferSize < options.Mtu)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 接收缓冲不能小于 MTU。");
            }

            return options.ReceiveBufferSize;
        }

        /// <summary>校验消息体上限，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>消息体上限。</returns>
        /// <exception cref="ArgumentOutOfRangeException">消息体上限小于等于 0。</exception>
        private static int ValidateMaxBody(KcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.MaxBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 消息体上限必须大于 0。");
            }

            return options.MaxBodyLength;
        }

        /// <summary>校验解析批量，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>解析批量。</returns>
        /// <exception cref="ArgumentOutOfRangeException">解析批量小于等于 0。</exception>
        private static int ValidateParseBatch(KcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.ParseBatchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "KCP 解析批量必须大于 0。");
            }

            return options.ParseBatchSize;
        }

        /// <summary>校验发送优化配置非空并返回，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>压缩和批量配置，不为 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 或其 <c>Tuning</c> 为 null。</exception>
        private static NetChannelTuning ValidateTuning(KcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.Tuning == null)
            {
                throw new ArgumentNullException(nameof(options), "KCP 发送优化配置不能为 null。");
            }

            return options.Tuning;
        }
    }
}
