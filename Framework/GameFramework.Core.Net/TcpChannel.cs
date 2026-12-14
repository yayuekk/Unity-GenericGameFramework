using System;
using System.Net.Sockets;
using System.Threading;
using GameFramework.Logging;
using GameFramework.Threading;

namespace GameFramework.Net
{
    /// <summary>
    /// TCP 客户端通道，位于 Core.Net。连接成功后有两条专用 IO 线程：一条阻塞接收、一条等待发送队列；
    /// 收到的字节进入接收队列，由工作线程池解析成帧，再交给 <see cref="NetDispatcher"/> 在主拍派发。
    /// <para>
    /// 层：Core.Net 的传输实现。粘包、半包和校验由 <see cref="NetFrameDecoder"/> 处理，
    /// 业务只按协议号注册处理器，不接触 Socket。
    /// </para>
    /// <para>
    /// 寿命与分配：连接、线程启动和 Socket 创建属于冷路径；成功连接后发送从池里取缓冲，
    /// 正常收发不分配。接收线程和发送线程都是后台线程，通道关闭时回收。
    /// </para>
    /// <para>
    /// 线程：<see cref="Connect"/> 可在主拍调用并立即返回；<see cref="Send"/> 任意线程可调用；
    /// <see cref="NetChannelBase.Close"/> 任意线程可调用，重复调用是空操作。
    /// </para>
    /// </summary>
    internal sealed class TcpChannel : NetChannelBase
    {
        /// <summary>通道配置，构造时校验，之后只读。</summary>
        private readonly TcpChannelOptions _options;

        /// <summary>发送线程唤醒信号。关闭时释放一次，让发送线程退出。</summary>
        private readonly SemaphoreSlim _sendSignal;

        /// <summary>当前 Socket；连接成功前为 null，关闭时置空。</summary>
        private Socket? _socket;

        /// <summary>连接线程，连接完成后退出。</summary>
        private Thread? _connectThread;

        /// <summary>接收线程，连接成功后启动。</summary>
        private Thread? _receiveThread;

        /// <summary>发送线程，连接成功后启动。</summary>
        private Thread? _sendThread;

        /// <summary>1 表示已经启动过连接，避免重复连接。</summary>
        private int _connectStarted;

        /// <summary>
        /// 创建 TCP 客户端通道。构造属于启动期分配，不发起连接。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。通道只读，不释放。</param>
        /// <param name="dispatcher">公共分发器，不得为 null。通道不释放它。</param>
        /// <param name="workers">解析工作线程池，不得为 null。通道不停止它。</param>
        /// <param name="connectionId">通道实例编号，由创建者分配。</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/>、<paramref name="dispatcher"/> 或 <paramref name="workers"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="options"/> 的地址为空或端口越界。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> 的数值参数不在允许范围。</exception>
        public TcpChannel(
            TcpChannelOptions options,
            NetDispatcher dispatcher,
            WorkerPool workers,
            int connectionId = 0)
            : base(
                NetChannelKind.Tcp,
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
            _sendSignal = new SemaphoreSlim(0);
        }

        /// <summary>
        /// 启动连接。立即返回 true 表示连接线程已经启动，结果通过通道事件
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
                Name = "GF-TcpConnect-" + ConnectionId,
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
        /// 把一条消息交给编码和发送队列。连接成功后才接受；开启批量时可能先进入批量缓冲。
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
        /// 关闭 Socket、唤醒发送线程并回收 IO 线程。由基类 <see cref="NetChannelBase.Close"/> 调用一次。
        /// </summary>
        protected override void OnCloseCore()
        {
            Socket? socket = _socket;
            _socket = null;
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

            try
            {
                _sendSignal.Release();
            }
            catch (SemaphoreFullException)
            {
            }

            JoinThread(_receiveThread);
            JoinThread(_sendThread);
            JoinThread(_connectThread);
        }

        /// <summary>
        /// 释放通道资源。先由基类关闭并归还缓冲，再释放发送信号量。
        /// </summary>
        public override void Dispose()
        {
            base.Dispose();
            _sendSignal.Dispose();
        }

        /// <summary>
        /// 连接线程主体：创建 Socket、带超时地连接、启动收发线程。失败时投递错误并关闭通道。
        /// </summary>
        private void ConnectLoop()
        {
            Socket? socket = null;
            try
            {
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
                {
                    NoDelay = _options.NoDelay,
                };

                IAsyncResult result = socket.BeginConnect(_options.Host, _options.Port, null, null);
                bool connected = result.AsyncWaitHandle.WaitOne(_options.ConnectTimeoutMilliseconds);
                if (!connected)
                {
                    socket.Close();
                    throw new TimeoutException("TCP 连接超时：" + _options.Host + ":" + _options.Port);
                }

                socket.EndConnect(result);
                if (IsClosing)
                {
                    socket.Close();
                    return;
                }

                _socket = socket;
                SetState(NetChannelState.Connected);
                PostConnected();

                Thread send = new Thread(SendLoop)
                {
                    IsBackground = true,
                    Name = "GF-TcpSend-" + ConnectionId,
                };
                _sendThread = send;
                send.Start();

                Thread receive = new Thread(ReceiveLoop)
                {
                    IsBackground = true,
                    Name = "GF-TcpReceive-" + ConnectionId,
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
        /// 接收线程主体：每次从池里取一个缓冲，阻塞接收后入队解析；远端关闭或出错时关闭通道。
        /// </summary>
        private void ReceiveLoop()
        {
            Socket? socket = _socket;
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
                    int received = socket.Receive(buffer.Buffer, 0, buffer.Buffer.Length, SocketFlags.None);
                    if (received <= 0)
                    {
                        break;
                    }

                    buffer.Length = received;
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
        /// 发送线程主体：等待信号、成批取出已编码帧并写到 Socket；写失败时投递错误并关闭通道。
        /// </summary>
        private void SendLoop()
        {
            Socket? socket = _socket;
            if (socket == null)
            {
                return;
            }

            while (!IsClosing)
            {
                try
                {
                    _sendSignal.Wait();
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                while (!IsClosing && TryDequeueSend(out NetSendBuffer? buffer))
                {
                    try
                    {
                        SendAll(socket, buffer!.Buffer, buffer.Length);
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

        /// <summary>把一段缓冲全部写进 Socket，处理一次只写出一部分的情况。</summary>
        /// <param name="socket">目标 Socket，不得为 null。</param>
        /// <param name="buffer">发送缓冲，不得为 null。</param>
        /// <param name="length">有效字节数。</param>
        /// <exception cref="SocketException">连接已经断开或写入失败。</exception>
        private static void SendAll(Socket socket, byte[] buffer, int length)
        {
            int offset = 0;
            while (offset < length)
            {
                int sent = socket.Send(buffer, offset, length - offset, SocketFlags.None);
                if (sent <= 0)
                {
                    throw new SocketException((int)SocketError.ConnectionReset);
                }

                offset += sent;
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
        private static int ValidateQueue(TcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.QueueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "TCP 队列容量必须大于 0。");
            }

            return options.QueueCapacity;
        }

        /// <summary>校验接收缓冲大小，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>接收缓冲大小。</returns>
        /// <exception cref="ArgumentOutOfRangeException">接收缓冲小于等于 0。</exception>
        private static int ValidateReceiveBuffer(TcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.ReceiveBufferSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "TCP 接收缓冲必须大于 0。");
            }

            return options.ReceiveBufferSize;
        }

        /// <summary>校验消息体上限、地址、端口和连接超时，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>消息体上限。</returns>
        /// <exception cref="ArgumentException">地址为空或端口越界。</exception>
        /// <exception cref="ArgumentOutOfRangeException">消息体上限或连接超时不在允许范围。</exception>
        private static int ValidateMaxBody(TcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (string.IsNullOrEmpty(options.Host))
            {
                throw new ArgumentException("TCP 服务器地址不能为空。", nameof(options));
            }

            if (options.Port <= 0 || options.Port > 65535)
            {
                throw new ArgumentException("TCP 服务器端口必须在 1 到 65535 之间。", nameof(options));
            }

            if (options.ConnectTimeoutMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "TCP 连接超时必须大于 0。");
            }

            if (options.MaxBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "TCP 消息体上限必须大于 0。");
            }

            return options.MaxBodyLength;
        }

        /// <summary>校验解析批量，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>解析批量。</returns>
        /// <exception cref="ArgumentOutOfRangeException">解析批量小于等于 0。</exception>
        private static int ValidateParseBatch(TcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.ParseBatchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "TCP 解析批量必须大于 0。");
            }

            return options.ParseBatchSize;
        }

        /// <summary>校验发送优化配置非空并返回，供基类构造调用。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>压缩和批量配置，不为 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 或其 <c>Tuning</c> 为 null。</exception>
        private static NetChannelTuning ValidateTuning(TcpChannelOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.Tuning == null)
            {
                throw new ArgumentNullException(nameof(options), "TCP 发送优化配置不能为 null。");
            }

            return options.Tuning;
        }
    }
}
