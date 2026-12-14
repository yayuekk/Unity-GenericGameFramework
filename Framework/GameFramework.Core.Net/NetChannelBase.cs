using System;
using System.Buffers;
using System.IO;
using System.Threading;
using GameFramework.Logging;
using GameFramework.Threading;

namespace GameFramework.Net
{
    /// <summary>
    /// TCP 和 KCP 通道的公共基类，位于 Core.Net。负责四件公共的事：接收原始字节并入队、
    /// 把解析任务交给工作线程池、按需压缩和批量编码发送帧、把完整帧复制进 <see cref="NetDispatcher"/>。
    /// <para>
    /// 层：Core.Net 的通道骨架。粘包、半包、校验、解压和批量展开由 <see cref="NetFrameDecoder"/> 处理；
    /// Socket 连接、发送线程和 KCP 定时器由具体通道实现。HTTP 不继承本类，因为它没有长连接接收队列。
    /// </para>
    /// <para>
    /// 寿命与分配：接收队列、发送队列、缓冲包装队列、解码器、编码器和批量缓冲在构造时一次分配，
    /// 属于启动期长生命。接收和发送缓冲从 <see cref="ArrayPool{T}.Shared"/> 借入并在通道内复用；
    /// 关闭时归还。解析和编码热路径只做缓冲借还、校验和计算和队列操作，不分配；协议错误时才写日志。
    /// </para>
    /// <para>
    /// 线程：<see cref="Send"/>、<see cref="Flush"/> 和 <see cref="Close"/> 由任意线程调用，
    /// 编码和批量缓冲由一把发送锁串行化；IO 线程调用 <see cref="QueueReceived"/>；
    /// 解析在 <see cref="WorkerPool"/> 的工作线程上执行，同一通道的解析任务最多一个在跑。
    /// </para>
    /// </summary>
    internal abstract class NetChannelBase : INetChannel, INetFrameSink
    {
        /// <summary>通道类型。</summary>
        private readonly NetChannelKind _kind;

        /// <summary>公共消息分发器。</summary>
        private readonly NetDispatcher _dispatcher;

        /// <summary>解析任务提交到的工作线程池。</summary>
        private readonly WorkerPool _workers;

        /// <summary>待解析的原始接收缓冲，IO 线程入队、解析任务出队。</summary>
        private readonly BoundedQueue<NetReceiveBuffer> _receiveQueue;

        /// <summary>待发送的已编码帧，发送方入队、发送线程或 KCP 定时器出队。</summary>
        private readonly BoundedQueue<NetSendBuffer> _sendQueue;

        /// <summary>接收缓冲包装空闲队列，容量为接收队列上限加二，覆盖正在解析和正在接收的包装。</summary>
        private readonly BoundedQueue<NetReceiveBuffer> _receivePool;

        /// <summary>发送缓冲包装空闲队列，容量为发送队列上限加二，覆盖正在发送的包装。</summary>
        private readonly BoundedQueue<NetSendBuffer> _sendPool;

        /// <summary>每次接收最少租用的缓冲大小。</summary>
        private readonly int _receiveBufferSize;

        /// <summary>解析任务每次最多消费多少个原始缓冲，避免一个任务长期占住工作线程。</summary>
        private readonly int _parseBatchSize;

        /// <summary>单条消息体上限。</summary>
        private readonly int _maxBodyLength;

        /// <summary>发送优化配置，构造时校验，之后只读。</summary>
        private readonly NetChannelTuning _tuning;

        /// <summary>帧编码器，压缩缓冲和压缩器状态由发送锁保护。</summary>
        private readonly NetFrameEncoder _encoder;

        /// <summary>批量负载构造器；没有开启批量时为 null。</summary>
        private readonly NetBatchWriter? _batch;

        /// <summary>保护编码器和批量缓冲的发送锁。发送、刷出和关闭会用到。</summary>
        private readonly object _sendSync;

        /// <summary>解析工作项，构造时一次创建，反复投递。</summary>
        private readonly ParseWorkItem _parseWorkItem;

        /// <summary>解码器，解析任务独占访问。</summary>
        private readonly NetFrameDecoder _decoder;

        /// <summary>1 表示解析任务已经提交，避免每个接收缓冲都重复投递。</summary>
        private int _parseScheduled;

        /// <summary>1 表示解析任务正在执行，关闭和释放时等它退出。</summary>
        private int _parseRunning;

        /// <summary>连接编号，由创建者分配，同一进程内不复用。</summary>
        private readonly int _connectionId;

        /// <summary>状态快照，跨线程读写。</summary>
        private int _state;

        /// <summary>1 表示已经请求关闭，重复请求直接返回。</summary>
        private int _closeRequested;

        /// <summary>1 表示断开事件已经投递，避免关闭路径重复通知。</summary>
        private int _disconnectPosted;

        /// <summary>已经收到的字节数。</summary>
        private long _receivedBytes;

        /// <summary>已经发出的字节数。</summary>
        private long _sentBytes;

        /// <summary>已经进入分发队列的帧数。</summary>
        private long _receivedFrames;

        /// <summary>已经交给传输的帧数。</summary>
        private long _sentFrames;

        /// <summary>协议错误次数。</summary>
        private long _decodeErrors;

        /// <summary>校验和不匹配次数。</summary>
        private long _checksumErrors;

        /// <summary>接收队列或分发队列满而丢弃的帧数。</summary>
        private long _droppedMessages;

        /// <summary>已经通过批量帧发出的消息条数。</summary>
        private long _sentBatchedMessages;

        /// <summary>
        /// 创建通道骨架并按容量预分配队列、缓冲包装、解码器、编码器和批量缓冲。构造属于启动期分配。
        /// </summary>
        /// <param name="kind">通道类型。</param>
        /// <param name="connectionId">通道实例编号，由创建者分配。</param>
        /// <param name="dispatcher">公共分发器，不得为 null。本类不释放它。</param>
        /// <param name="workers">解析工作线程池，不得为 null。本类不停止它。</param>
        /// <param name="queueCapacity">接收和发送队列上限，必须大于 0。</param>
        /// <param name="receiveBufferSize">每次接收最少租用的字节数，必须大于 0。</param>
        /// <param name="maxBodyLength">单条消息体上限，必须大于 0。</param>
        /// <param name="parseBatchSize">解析任务每次最多消费的原始缓冲数量，必须大于 0。</param>
        /// <param name="tuning">发送优化配置，不得为 null。通道只读，不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="dispatcher"/>、<paramref name="workers"/> 或 <paramref name="tuning"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一数值参数不在允许范围。</exception>
        protected NetChannelBase(
            NetChannelKind kind,
            int connectionId,
            NetDispatcher dispatcher,
            WorkerPool workers,
            int queueCapacity,
            int receiveBufferSize,
            int maxBodyLength,
            int parseBatchSize,
            NetChannelTuning tuning)
        {
            if (dispatcher == null)
            {
                throw new ArgumentNullException(nameof(dispatcher));
            }

            if (workers == null)
            {
                throw new ArgumentNullException(nameof(workers));
            }

            if (tuning == null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (queueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(queueCapacity), "队列容量必须大于 0。");
            }

            if (receiveBufferSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(receiveBufferSize), "接收缓冲大小必须大于 0。");
            }

            if (maxBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBodyLength), "消息体上限必须大于 0。");
            }

            if (parseBatchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(parseBatchSize), "解析批量必须大于 0。");
            }

            tuning.Validate();
            _kind = kind;
            _connectionId = connectionId;
            _dispatcher = dispatcher;
            _workers = workers;
            _tuning = tuning;
            _receiveQueue = new BoundedQueue<NetReceiveBuffer>(queueCapacity);
            _sendQueue = new BoundedQueue<NetSendBuffer>(queueCapacity);
            _receivePool = new BoundedQueue<NetReceiveBuffer>(queueCapacity + 2);
            _sendPool = new BoundedQueue<NetSendBuffer>(queueCapacity + 2);
            _sendSync = new object();
            _receiveBufferSize = receiveBufferSize;
            _maxBodyLength = maxBodyLength;
            _parseBatchSize = parseBatchSize;
            _parseWorkItem = new ParseWorkItem(this);
            _encoder = new NetFrameEncoder(tuning, maxBodyLength);
            _batch = tuning.EnableBatching ? new NetBatchWriter(tuning.MaxBatchBytes) : null;
            _decoder = new NetFrameDecoder(
                maxBodyLength,
                Math.Max(receiveBufferSize, 4096),
                tuning.ResolveDecompressor(),
                Math.Max(maxBodyLength, tuning.MaxBatchBytes));
            _state = (int)NetChannelState.Created;
        }

        /// <summary>通道类型。</summary>
        public NetChannelKind Kind
        {
            get { return _kind; }
        }

        /// <summary>当前状态快照，由通道自己在 IO 线程上推进。</summary>
        public NetChannelState State
        {
            get { return (NetChannelState)Volatile.Read(ref _state); }
        }

        /// <summary>通道实例编号。</summary>
        public int ConnectionId
        {
            get { return _connectionId; }
        }

        /// <summary>单条消息体上限。</summary>
        protected int MaxBodyLength
        {
            get { return _maxBodyLength; }
        }

        /// <summary>公共分发器，派生通道投递消息和事件时使用。</summary>
        protected NetDispatcher Dispatcher
        {
            get { return _dispatcher; }
        }

        /// <summary>是否已经请求关闭。派生通道的线程用它决定何时退出。</summary>
        protected bool IsClosing
        {
            get { return Volatile.Read(ref _closeRequested) != 0; }
        }

        /// <summary>
        /// 按协议号发送一条消息。TCP 通道放进发送队列或批量缓冲，KCP 通道放进 KCP 发送队列。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0，也不能是批量帧保留号。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权。</param>
        /// <returns>成功进入通道发送队列或批量缓冲返回 true。</returns>
        public abstract bool Send(ushort messageId, ReadOnlySpan<byte> body);

        /// <summary>
        /// 把当前批量缓冲里的消息立即编码成一个帧放进发送队列。没有开启批量或缓冲为空时是空操作。
        /// 任意线程可调用；已经关闭时直接返回。
        /// </summary>
        public void Flush()
        {
            if (IsClosing)
            {
                return;
            }

            lock (_sendSync)
            {
                if (IsClosing)
                {
                    return;
                }

                FlushBatchLocked();
            }
        }

        /// <summary>
        /// 发送一条消息：开启批量时先攒进批量缓冲，攒满或达到上限就刷出；否则直接编码成帧入队。
        /// 派生通道的 <see cref="Send"/> 直接调用它。帧超过通道上限、队列满或已经关闭时返回 false。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0，也不能是批量帧保留号。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权。</param>
        /// <returns>成功进入发送队列或批量缓冲返回 true。</returns>
        protected bool TryEnqueueFrame(ushort messageId, ReadOnlySpan<byte> body)
        {
            if (IsClosing || messageId == NetProtocol.InvalidMessageId)
            {
                return false;
            }

            if (messageId == NetProtocol.BatchMessageId)
            {
                this.Warning("协议号 65535 保留给批量帧，本次发送被忽略。");
                return false;
            }

            if (body.Length > _maxBodyLength)
            {
                this.Warning("网络消息体超过通道上限，本次发送被忽略。");
                Interlocked.Increment(ref _droppedMessages);
                return false;
            }

            lock (_sendSync)
            {
                if (IsClosing)
                {
                    return false;
                }

                NetBatchWriter? batch = _batch;
                if (batch != null)
                {
                    if (batch.TryAppend(messageId, body))
                    {
                        FlushIfBatchFullLocked(batch);
                        return true;
                    }

                    FlushBatchLocked();
                    if (batch.TryAppend(messageId, body))
                    {
                        FlushIfBatchFullLocked(batch);
                        return true;
                    }

                    // 单条消息就超过批量上限，退化成单独发一个帧。
                }

                return EncodeAndEnqueueLocked(messageId, body);
            }
        }

        /// <summary>从发送队列取一条已编码帧。发送线程和 KCP 定时器调用。</summary>
        /// <param name="buffer">取到的发送缓冲；队列为空时为 null。</param>
        /// <returns>取到返回 true。</returns>
        protected bool TryDequeueSend(out NetSendBuffer? buffer)
        {
            return _sendQueue.TryDequeue(out buffer);
        }

        /// <summary>
        /// 把发送缓冲放回空闲队列，缓冲本身保留供下次复用。
        /// 空闲队列已满时只把底层数组归还数组池，包装对象交给 GC，正常负载下不会走到这里。
        /// </summary>
        /// <param name="buffer">要归还的发送缓冲，不得为 null。</param>
        protected void ReturnSendBuffer(NetSendBuffer buffer)
        {
            if (!_sendPool.TryEnqueue(buffer))
            {
                ReturnSendArray(buffer);
            }
        }

        /// <summary>
        /// 把 IO 线程收到的原始字节放入接收队列，并请求解析。队列满或已经关闭时直接归还缓冲并计数。
        /// 解析任务已经在排队时不会重复提交。
        /// </summary>
        /// <param name="buffer">原始接收缓冲，不得为 null。接纳后所有权转给解析任务。</param>
        protected void QueueReceived(NetReceiveBuffer buffer)
        {
            if (IsClosing || !_receiveQueue.TryEnqueue(buffer))
            {
                Interlocked.Increment(ref _droppedMessages);
                ReturnReceiveBuffer(buffer);
                return;
            }

            RequestParse();
        }

        /// <summary>记录本线程从传输收到多少字节。</summary>
        /// <param name="count">本次接收的字节数，必须大于等于 0。</param>
        protected void NoteReceivedBytes(int count)
        {
            if (count > 0)
            {
                Interlocked.Add(ref _receivedBytes, count);
            }
        }

        /// <summary>记录一帧已经交给传输，并累计字节数。由派生通道在真正发出后调用。</summary>
        /// <param name="count">本次发出的字节数，必须大于等于 0。</param>
        protected void NoteSentFrame(int count)
        {
            Interlocked.Increment(ref _sentFrames);
            if (count > 0)
            {
                Interlocked.Add(ref _sentBytes, count);
            }
        }

        /// <summary>记录一次协议错误。</summary>
        protected void NoteDecodeError()
        {
            Interlocked.Increment(ref _decodeErrors);
        }

        /// <summary>
        /// 派生通道在这里唤醒自己的发送方：TCP 释放发送信号量，KCP 不需要额外动作。
        /// 由基类在持发送锁时调用，实现里不要反向获取发送锁。
        /// </summary>
        protected abstract void OnSendEnqueued();

        /// <summary>推进状态快照，只允许从 Created 或 Connecting 向 Connected、Closing、Faulted 前进。</summary>
        /// <param name="state">新状态。</param>
        protected void SetState(NetChannelState state)
        {
            Volatile.Write(ref _state, (int)state);
        }

        /// <summary>投递连接成功事件。连接线程调用。</summary>
        protected void PostConnected()
        {
            _dispatcher.PostChannelEvent(NetChannelEventKind.Connected, _kind, _connectionId);
        }

        /// <summary>投递错误事件。连接、收发或协议错误时调用；已经释放的分发器会直接丢弃。</summary>
        /// <param name="exception">错误对象，不得为 null。分发器只保存引用。</param>
        /// <param name="detail">补充说明，可为 null。</param>
        protected void PostError(Exception exception, string? detail = null)
        {
            _dispatcher.PostChannelEvent(NetChannelEventKind.Error, _kind, _connectionId, exception, detail);
        }

        /// <summary>
        /// 关闭通道：停止接收、清空发送队列、投递断开事件。重复调用是空操作。
        /// 派生通道在 <see cref="OnCloseCore"/> 里关闭 Socket 并回收线程。
        /// </summary>
        public void Close()
        {
            if (Interlocked.Exchange(ref _closeRequested, 1) != 0)
            {
                return;
            }

            SetState(NetChannelState.Closing);
            try
            {
                OnCloseCore();
            }
            catch (Exception exception)
            {
                this.Error(exception);
            }

            DrainReceiveQueue();
            lock (_sendSync)
            {
                if (_batch != null)
                {
                    _batch.Reset();
                }

                DrainSendQueue();
            }

            SetState(NetChannelState.Closed);
            if (Interlocked.Exchange(ref _disconnectPosted, 1) == 0)
            {
                _dispatcher.PostChannelEvent(NetChannelEventKind.Disconnected, _kind, _connectionId);
            }
        }

        /// <summary>
        /// 拷贝一份通道诊断快照。任意线程可调用，不分配。队列长度是并发下的估算值。
        /// </summary>
        /// <returns>调用当下的计数。</returns>
        public NetChannelStats CopyStats()
        {
            return new NetChannelStats(
                _kind,
                State,
                _connectionId,
                Interlocked.Read(ref _receivedBytes),
                Interlocked.Read(ref _sentBytes),
                Interlocked.Read(ref _receivedFrames),
                Interlocked.Read(ref _sentFrames),
                Interlocked.Read(ref _decodeErrors),
                Interlocked.Read(ref _checksumErrors),
                Interlocked.Read(ref _droppedMessages),
                _receiveQueue.ApproximateCount,
                _sendQueue.ApproximateCount,
                _encoder.CompressedFrames,
                _decoder.CompressedFrames,
                Interlocked.Read(ref _sentBatchedMessages),
                _decoder.BatchedMessages);
        }

        /// <summary>
        /// 接收一个完整帧：复制进分发队列。解析任务调用，帧内容只在本次调用期间有效。
        /// </summary>
        /// <param name="messageId">协议号，已经排除 0 和批量帧保留号。</param>
        /// <param name="body">消息体，只在本次调用期间有效。</param>
        public void OnFrame(ushort messageId, ReadOnlySpan<byte> body)
        {
            if (IsClosing)
            {
                return;
            }

            if (_dispatcher.TryPostMessage(_kind, _connectionId, messageId, body))
            {
                Interlocked.Increment(ref _receivedFrames);
            }
            else
            {
                Interlocked.Increment(ref _droppedMessages);
            }
        }

        /// <summary>
        /// 释放通道：先关闭，再等解析任务退出，最后归还所有缓冲、编码器和解码器。重复调用是空操作。
        /// 调用前最好确保工作线程池已经停止或没有排队的解析任务。
        /// </summary>
        public virtual void Dispose()
        {
            Close();

            SpinWait wait = new SpinWait();
            for (int i = 0; i < 2000 && Volatile.Read(ref _parseRunning) != 0; i++)
            {
                wait.SpinOnce();
            }

            DrainReceiveQueue();
            lock (_sendSync)
            {
                DrainSendQueue();
            }

            while (_receivePool.TryDequeue(out NetReceiveBuffer? receive))
            {
                ReturnReceiveArray(receive!);
            }

            while (_sendPool.TryDequeue(out NetSendBuffer? send))
            {
                ReturnSendArray(send!);
            }

            _batch?.Dispose();
            _encoder.Dispose();
            _decoder.Dispose();
        }

        /// <summary>
        /// 派生通道在这里关闭 Socket、信号量和线程。由 <see cref="Close"/> 调用一次，
        /// 实现必须跳过等待当前线程自己，避免自连接关闭死锁。
        /// </summary>
        protected abstract void OnCloseCore();

        /// <summary>批量帧达到条数或字节上限时立即刷出，避免主拍再等一拍。</summary>
        /// <param name="batch">当前批量构造器，不得为 null。</param>
        private void FlushIfBatchFullLocked(NetBatchWriter batch)
        {
            if (batch.Count >= _tuning.MaxBatchMessages || batch.PayloadLength >= _tuning.MaxBatchBytes)
            {
                FlushBatchLocked();
            }
        }

        /// <summary>
        /// 把当前批量缓冲编码成一个帧入队，然后清空缓冲。持发送锁调用；
        /// 缓冲为空时是空操作。编码或入队失败只计数并丢弃本批。
        /// </summary>
        private void FlushBatchLocked()
        {
            NetBatchWriter? batch = _batch;
            if (batch == null || batch.IsEmpty)
            {
                return;
            }

            int messages = batch.Count;
            ReadOnlySpan<byte> payload = batch.Finish();
            int size = _encoder.MaxEncodedLength(payload.Length, true);
            NetSendBuffer buffer = RentSendBuffer(size);
            bool enqueued = false;
            try
            {
                Span<byte> target = new Span<byte>(buffer.Buffer, 0, size);
                if (!_encoder.TryEncodeBatch(payload, target, out int written))
                {
                    Interlocked.Increment(ref _droppedMessages);
                    return;
                }

                buffer.Length = written;
                if (!_sendQueue.TryEnqueue(buffer))
                {
                    Interlocked.Increment(ref _droppedMessages);
                    return;
                }

                enqueued = true;
                Interlocked.Add(ref _sentBatchedMessages, messages);
                OnSendEnqueued();
            }
            finally
            {
                if (!enqueued)
                {
                    ReturnSendBuffer(buffer);
                }

                batch.Reset();
            }
        }

        /// <summary>
        /// 把一条消息编码成帧并入队。持发送锁调用；编码或入队失败只计数并归还缓冲。
        /// </summary>
        /// <param name="messageId">协议号，调用方已排除 0 和保留号。</param>
        /// <param name="body">消息体，调用方已校验长度。</param>
        /// <returns>成功入队返回 true。</returns>
        private bool EncodeAndEnqueueLocked(ushort messageId, ReadOnlySpan<byte> body)
        {
            int size = _encoder.MaxEncodedLength(body.Length);
            NetSendBuffer buffer = RentSendBuffer(size);
            bool enqueued = false;
            try
            {
                Span<byte> target = new Span<byte>(buffer.Buffer, 0, size);
                if (!_encoder.TryEncodeMessage(messageId, body, target, out int written))
                {
                    Interlocked.Increment(ref _droppedMessages);
                    return false;
                }

                buffer.Length = written;
                if (!_sendQueue.TryEnqueue(buffer))
                {
                    Interlocked.Increment(ref _droppedMessages);
                    return false;
                }

                enqueued = true;
                OnSendEnqueued();
                return true;
            }
            finally
            {
                if (!enqueued)
                {
                    ReturnSendBuffer(buffer);
                }
            }
        }

        /// <summary>请求一次解析。已经在排队或正在执行时直接返回。</summary>
        private void RequestParse()
        {
            if (Interlocked.CompareExchange(ref _parseScheduled, 1, 0) != 0)
            {
                return;
            }

            if (_workers.TryEnqueue(_parseWorkItem))
            {
                return;
            }

            // 工作线程池满或已经停止时，在投递方线程就地解析，保证数据不丢。
            Interlocked.Exchange(ref _parseScheduled, 0);
            ParseLoop();
        }

        /// <summary>
        /// 解析循环：批量消费原始接收缓冲，喂给解码器。处理完一批后释放排队标记；
        /// 如果期间又有新数据到达，继续下一批，避免丢唤醒。
        /// </summary>
        private void ParseLoop()
        {
            if (Interlocked.Exchange(ref _parseRunning, 1) != 0)
            {
                // 已有解析任务在跑。它结束时会重新检查队列，这里只需保证不丢掉这次唤醒。
                Interlocked.Exchange(ref _parseScheduled, 0);
                return;
            }

            try
            {
                while (true)
                {
                    int processed = 0;
                    while (processed < _parseBatchSize && _receiveQueue.TryDequeue(out NetReceiveBuffer? raw))
                    {
                        processed++;
                        try
                        {
                            if (IsClosing)
                            {
                                continue;
                            }

                            NoteReceivedBytes(raw!.Length);
                            NetDecodeStatus status = _decoder.Feed(
                                new ReadOnlySpan<byte>(raw.Buffer, 0, raw.Length),
                                this);
                            if (status == NetDecodeStatus.ChecksumError)
                            {
                                Interlocked.Increment(ref _checksumErrors);
                                this.Warning("网络消息校验和不匹配，该帧已丢弃。");
                            }
                            else if (status == NetDecodeStatus.ProtocolError)
                            {
                                NoteDecodeError();
                                PostError(new InvalidDataException("网络消息帧格式非法，连接关闭。"));
                                SetState(NetChannelState.Faulted);
                                Close();
                            }
                        }
                        catch (Exception exception)
                        {
                            NoteDecodeError();
                            PostError(exception);
                            SetState(NetChannelState.Faulted);
                            Close();
                        }
                        finally
                        {
                            ReturnReceiveBuffer(raw!);
                        }
                    }

                    Interlocked.Exchange(ref _parseScheduled, 0);
                    if (IsClosing || _receiveQueue.ApproximateCount == 0)
                    {
                        return;
                    }

                    if (Interlocked.CompareExchange(ref _parseScheduled, 1, 0) != 0)
                    {
                        return;
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _parseRunning, 0);
                if (!IsClosing && _receiveQueue.ApproximateCount > 0)
                {
                    RequestParse();
                }
            }
        }

        /// <summary>从空闲队列取一个接收缓冲包装；容量不够时向数组池借更大的缓冲。</summary>
        /// <param name="minimumSize">本次至少需要的字节数。</param>
        /// <returns>可写入的接收缓冲。</returns>
        private NetReceiveBuffer RentReceiveBuffer(int minimumSize)
        {
            NetReceiveBuffer buffer = _receivePool.TryDequeue(out NetReceiveBuffer? pooled)
                ? pooled!
                : new NetReceiveBuffer();

            int size = Math.Max(minimumSize, _receiveBufferSize);
            if (buffer.Buffer.Length < size)
            {
                ReturnReceiveArray(buffer);
                buffer.Buffer = ArrayPool<byte>.Shared.Rent(size);
            }

            buffer.Length = 0;
            return buffer;
        }

        /// <summary>
        /// 把接收缓冲包装放回空闲队列，缓冲本身保留复用。派生通道的接收线程和解析线程调用。
        /// 空闲队列已满时只把底层数组归还数组池，包装对象交给 GC，正常负载下不会走到这里。
        /// </summary>
        /// <param name="buffer">要归还的接收缓冲，不得为 null。</param>
        protected void ReturnReceiveBuffer(NetReceiveBuffer buffer)
        {
            if (!_receivePool.TryEnqueue(buffer))
            {
                ReturnReceiveArray(buffer);
            }
        }

        /// <summary>按至少指定大小租一个接收缓冲，供派生通道的接收线程使用。</summary>
        /// <param name="minimumSize">本次接收至少需要的字节数。</param>
        /// <returns>可写入的接收缓冲。</returns>
        protected NetReceiveBuffer RentReceiveBufferForReceive(int minimumSize)
        {
            return RentReceiveBuffer(minimumSize);
        }

        /// <summary>清空接收队列并归还全部原始缓冲。</summary>
        private void DrainReceiveQueue()
        {
            while (_receiveQueue.TryDequeue(out NetReceiveBuffer? buffer))
            {
                ReturnReceiveBuffer(buffer!);
            }
        }

        /// <summary>清空发送队列并归还全部发送缓冲。调用方必须持有发送锁。</summary>
        private void DrainSendQueue()
        {
            while (_sendQueue.TryDequeue(out NetSendBuffer? buffer))
            {
                ReturnSendBuffer(buffer!);
            }
        }

        /// <summary>从空闲队列取一个发送缓冲包装；容量不够时向数组池借更大的缓冲。</summary>
        /// <param name="minimumSize">本次帧长度。</param>
        /// <returns>可写入的发送缓冲。</returns>
        private NetSendBuffer RentSendBuffer(int minimumSize)
        {
            NetSendBuffer buffer = _sendPool.TryDequeue(out NetSendBuffer? pooled)
                ? pooled!
                : new NetSendBuffer();

            if (buffer.Buffer.Length < minimumSize)
            {
                ReturnSendArray(buffer);
                buffer.Buffer = ArrayPool<byte>.Shared.Rent(minimumSize);
            }

            buffer.Length = 0;
            return buffer;
        }

        /// <summary>把缓冲归还数组池并置空。只在包装被替换或通道释放时调用。</summary>
        /// <param name="buffer">接收缓冲，不得为 null。</param>
        private static void ReturnReceiveArray(NetReceiveBuffer buffer)
        {
            byte[] array = buffer.Buffer;
            buffer.Buffer = Array.Empty<byte>();
            if (array.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(array);
            }
        }

        /// <summary>把缓冲归还数组池并置空。只在包装被替换或通道释放时调用。</summary>
        /// <param name="buffer">发送缓冲，不得为 null。</param>
        private static void ReturnSendArray(NetSendBuffer buffer)
        {
            byte[] array = buffer.Buffer;
            buffer.Buffer = Array.Empty<byte>();
            if (array.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(array);
            }
        }

        /// <summary>
        /// 解析工作项。一个通道只有一个实例，反复投递不产生委托和闭包。
        /// </summary>
        private sealed class ParseWorkItem : IWorkItem
        {
            /// <summary>所属通道。</summary>
            private readonly NetChannelBase _channel;

            /// <summary>创建工作项。只在通道构造时调用。</summary>
            /// <param name="channel">所属通道，不得为 null。</param>
            internal ParseWorkItem(NetChannelBase channel)
            {
                _channel = channel;
            }

            /// <summary>在工作线程上执行一轮解析。</summary>
            public void Execute()
            {
                _channel.ParseLoop();
            }
        }
    }
}
