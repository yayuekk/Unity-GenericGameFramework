using System;
using System.Buffers;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GameFramework.Logging;

namespace GameFramework.Net
{
    /// <summary>
    /// HTTP 通道，位于 Core.Net。每次 <see cref="Send"/> 把一个协议帧作为请求体发出，响应体
    /// 用同一套帧格式解码，再按协议号交给 <see cref="NetDispatcher"/>。HTTP 没有长连接，
    /// 所以不继承 <see cref="NetChannelBase"/>，也不需要接收队列。
    /// <para>
    /// 层：Core.Net 的传输实现。请求/响应对象属于冷路径，传输细节交给 <see cref="IHttpTransport"/>；
    /// 帧头、校验和与协议号分发和 TCP、KCP 共用。
    /// </para>
    /// <para>
    /// 寿命与分配：通道和取消源在构造时创建，属于启动期长生命。每次请求创建一个请求对象、
    /// 一个响应对象和一个帧缓冲；帧缓冲从数组池借入，请求结束后归还。响应由传输实现分配，
    /// 解析完即不可达。HTTP 是冷路径，不要求零分配。
    /// </para>
    /// <para>
    /// 线程：<see cref="Send"/> 任意线程可调用，不阻塞；请求在传输实现的异步调用里完成，
    /// <c>ConfigureAwait(false)</c> 让响应解析不回到 Unity 主线程。业务处理器仍由主拍
    /// <see cref="NetDispatcher.Drain"/> 回调。<see cref="Close"/> 任意线程可调用。
    /// </para>
    /// </summary>
    public sealed class HttpChannel : INetChannel, INetFrameSink
    {
        /// <summary>通道配置，构造时校验，之后只读。</summary>
        private readonly HttpChannelOptions _options;

        /// <summary>HTTP 传输端口，由宿主注入；通道不释放它。</summary>
        private readonly IHttpTransport _transport;

        /// <summary>公共分发器；通道不释放它。</summary>
        private readonly NetDispatcher _dispatcher;

        /// <summary>已经解析好的目标地址。</summary>
        private readonly Uri _endpoint;

        /// <summary>通道关闭时取消所有在途请求；最后一个在途请求结束后释放。</summary>
        private readonly CancellationTokenSource _lifetime;

        /// <summary>通道实例编号。</summary>
        private readonly int _connectionId;

        /// <summary>压缩和批量配置；HTTP 只使用压缩部分。</summary>
        private readonly NetChannelTuning _tuning;

        /// <summary>帧编码器，压缩缓冲由 <see cref="_encodeSync"/> 保护。</summary>
        private readonly NetFrameEncoder _encoder;

        /// <summary>保护帧编码器和压缩缓冲的锁，因为 Send 可以来自任意线程。</summary>
        private readonly object _encodeSync;

        /// <summary>状态快照，跨线程读写。</summary>
        private int _state;

        /// <summary>1 表示已经请求关闭。</summary>
        private int _closing;

        /// <summary>当前在途请求数。</summary>
        private int _inflight;

        /// <summary>1 表示已经请求释放，用于等最后一个在途请求结束后释放取消源。</summary>
        private int _disposeRequested;

        /// <summary>1 表示取消源已经释放。</summary>
        private int _lifetimeDisposed;

        /// <summary>已经收到的响应体字节数。</summary>
        private long _receivedBytes;

        /// <summary>已经发出的请求帧字节数。</summary>
        private long _sentBytes;

        /// <summary>已经解码并进入分发队列的帧数。</summary>
        private long _receivedFrames;

        /// <summary>已经成功拿到响应的请求帧数。</summary>
        private long _sentFrames;

        /// <summary>协议错误次数。</summary>
        private long _decodeErrors;

        /// <summary>校验和不匹配次数。</summary>
        private long _checksumErrors;

        /// <summary>因为并发上限、分发队列满或解析失败而丢弃的帧数。</summary>
        private long _droppedMessages;

        /// <summary>已经收到并成功解压的响应帧数。</summary>
        private long _receivedCompressedFrames;

        /// <summary>已经从批量帧里展开出的响应消息条数。</summary>
        private long _receivedBatchedMessages;

        /// <summary>
        /// 创建 HTTP 通道。构造属于启动期分配，不发起请求。通道创建后立即处于
        /// <see cref="NetChannelState.Connected"/>，表示可以发送。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。通道只读，不释放。</param>
        /// <param name="transport">HTTP 传输，不得为 null。通道不释放它，由宿主释放。</param>
        /// <param name="dispatcher">公共分发器，不得为 null。通道不释放它。</param>
        /// <param name="connectionId">通道实例编号，由创建者分配。</param>
        /// <exception cref="ArgumentNullException">任一引用参数为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="options"/> 的地址、方法或类型非法。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> 的数值参数不在允许范围。</exception>
        public HttpChannel(
            HttpChannelOptions options,
            IHttpTransport transport,
            NetDispatcher dispatcher,
            int connectionId = 0)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (transport == null)
            {
                throw new ArgumentNullException(nameof(transport));
            }

            if (dispatcher == null)
            {
                throw new ArgumentNullException(nameof(dispatcher));
            }

            _options = options;
            _transport = transport;
            _dispatcher = dispatcher;
            _connectionId = connectionId;
            _endpoint = ValidateEndpoint(options);
            ValidateNumbers(options);
            if (options.Tuning == null)
            {
                throw new ArgumentNullException(nameof(options), "HTTP 发送优化配置不能为 null。");
            }

            options.Tuning.Validate();
            _tuning = options.Tuning;
            _encoder = new NetFrameEncoder(options.Tuning, options.MaxBodyLength);
            _encodeSync = new object();
            _lifetime = new CancellationTokenSource();
            _state = (int)NetChannelState.Connected;
        }

        /// <summary>通道类型，固定为 <see cref="NetChannelKind.Http"/>。</summary>
        public NetChannelKind Kind
        {
            get { return NetChannelKind.Http; }
        }

        /// <summary>当前状态快照。HTTP 通道创建后即为 Connected，关闭后为 Closed。</summary>
        public NetChannelState State
        {
            get { return (NetChannelState)Volatile.Read(ref _state); }
        }

        /// <summary>通道实例编号。</summary>
        public int ConnectionId
        {
            get { return _connectionId; }
        }

        /// <summary>
        /// 把一条消息编码成协议帧，作为 HTTP 请求体发到配置的地址。不等待响应，立即返回。
        /// 未就绪、在途请求达到上限、协议号为 0、消息体超过上限或已经关闭时返回 false。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>请求已经交给传输返回 true。</returns>
        public bool Send(ushort messageId, ReadOnlySpan<byte> body)
        {
            if (Volatile.Read(ref _closing) != 0 || messageId == NetProtocol.InvalidMessageId)
            {
                return false;
            }

            if (body.Length > _options.MaxBodyLength)
            {
                Interlocked.Increment(ref _droppedMessages);
                this.Warning("HTTP 消息体超过通道上限，本次发送被忽略。");
                return false;
            }

            if (Interlocked.Increment(ref _inflight) > _options.MaxConcurrentRequests)
            {
                Interlocked.Decrement(ref _inflight);
                Interlocked.Increment(ref _droppedMessages);
                return false;
            }

            byte[] frame;
            int frameLength;
            lock (_encodeSync)
            {
                int size = _encoder.MaxEncodedLength(body.Length);
                frame = ArrayPool<byte>.Shared.Rent(size);
                if (!_encoder.TryEncodeMessage(messageId, body, new Span<byte>(frame, 0, size), out frameLength))
                {
                    ArrayPool<byte>.Shared.Return(frame);
                    Interlocked.Decrement(ref _inflight);
                    return false;
                }
            }

            CancellationToken token;
            try
            {
                token = _lifetime.Token;
            }
            catch (ObjectDisposedException)
            {
                ArrayPool<byte>.Shared.Return(frame);
                Interlocked.Decrement(ref _inflight);
                return false;
            }

            // 异步方法内部捕获全部异常，不产生未观察的 Task；帧缓冲在 finally 里归还。
            _ = SendRequestAsync(frame, frameLength, token);
            return true;
        }

        /// <summary>
        /// HTTP 每次请求就是一个帧，没有批量缓冲，调用是空操作。
        /// </summary>
        public void Flush()
        {
        }

        /// <summary>
        /// 请求关闭通道，取消所有在途请求，并投递断开事件。重复调用是空操作。
        /// 在途请求的帧缓冲仍由各自的 <c>finally</c> 归还。
        /// </summary>
        public void Close()
        {
            if (Interlocked.Exchange(ref _closing, 1) != 0)
            {
                return;
            }

            Volatile.Write(ref _state, (int)NetChannelState.Closing);
            try
            {
                _lifetime.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            Volatile.Write(ref _state, (int)NetChannelState.Closed);
            _dispatcher.PostChannelEvent(NetChannelEventKind.Disconnected, NetChannelKind.Http, _connectionId);
        }

        /// <summary>
        /// 关闭通道并在没有在途请求后释放取消源。重复调用是空操作。
        /// 在途请求结束时也会尝试释放取消源，避免和 Dispose 竞争；编码器在编码锁内释放，
        /// 会等正在编码的 <see cref="Send"/> 完成后再归还压缩缓冲。
        /// </summary>
        public void Dispose()
        {
            Close();
            Interlocked.Exchange(ref _disposeRequested, 1);
            TryDisposeLifetime();
            lock (_encodeSync)
            {
                _encoder.Dispose();
            }
        }

        /// <summary>拷贝一份通道诊断快照。任意线程可调用，不分配。</summary>
        /// <returns>调用当下的计数。</returns>
        public NetChannelStats CopyStats()
        {
            return new NetChannelStats(
                NetChannelKind.Http,
                State,
                _connectionId,
                Interlocked.Read(ref _receivedBytes),
                Interlocked.Read(ref _sentBytes),
                Interlocked.Read(ref _receivedFrames),
                Interlocked.Read(ref _sentFrames),
                Interlocked.Read(ref _decodeErrors),
                Interlocked.Read(ref _checksumErrors),
                Interlocked.Read(ref _droppedMessages),
                0,
                Volatile.Read(ref _inflight),
                _encoder.CompressedFrames,
                Interlocked.Read(ref _receivedCompressedFrames),
                0,
                Interlocked.Read(ref _receivedBatchedMessages));
        }

        /// <summary>
        /// 接收解码器解出的一条完整帧，立即投递到分发队列。响应解析线程调用，不回调业务。
        /// </summary>
        /// <param name="messageId">协议号，已经排除 0。</param>
        /// <param name="body">消息体，只在本次调用期间有效。</param>
        public void OnFrame(ushort messageId, ReadOnlySpan<byte> body)
        {
            if (Volatile.Read(ref _closing) != 0)
            {
                return;
            }

            if (_dispatcher.TryPostMessage(NetChannelKind.Http, _connectionId, messageId, body))
            {
                Interlocked.Increment(ref _receivedFrames);
            }
            else
            {
                Interlocked.Increment(ref _droppedMessages);
            }
        }

        /// <summary>
        /// 发送请求并解析响应。所有异常在这里转成通道错误事件，不向调用方冒泡。
        /// 帧缓冲在 finally 里归还数组池，在途计数减少后尝试释放取消源。
        /// </summary>
        /// <param name="frame">编码好的帧缓冲，所有权归本方法。</param>
        /// <param name="frameLength">帧有效字节数。</param>
        /// <param name="cancellationToken">通道级取消凭证。</param>
        private async Task SendRequestAsync(byte[] frame, int frameLength, CancellationToken cancellationToken)
        {
            try
            {
                HttpTransportRequest request = new HttpTransportRequest(
                    _endpoint,
                    _options.Method,
                    new ReadOnlyMemory<byte>(frame, 0, frameLength),
                    _options.ContentType,
                    _options.TimeoutMilliseconds,
                    _options.MaxResponseBodyLength);

                HttpTransportResponse response = await _transport
                    .SendAsync(request, cancellationToken)
                    .ConfigureAwait(false);

                if (Volatile.Read(ref _closing) != 0)
                {
                    return;
                }

                Interlocked.Increment(ref _sentFrames);
                Interlocked.Add(ref _sentBytes, frameLength);
                HandleResponse(response);
            }
            catch (OperationCanceledException)
            {
                if (Volatile.Read(ref _closing) == 0)
                {
                    Interlocked.Increment(ref _droppedMessages);
                    PostError(new TimeoutException("HTTP 请求超时或被取消。"));
                }
            }
            catch (Exception exception)
            {
                if (Volatile.Read(ref _closing) == 0)
                {
                    Interlocked.Increment(ref _droppedMessages);
                    PostError(exception);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(frame);
                Interlocked.Decrement(ref _inflight);
                TryDisposeLifetime();
            }
        }

        /// <summary>
        /// 检查状态码并解码响应体。2xx 之外只上报错误；响应体必须是完整的协议帧，
        /// 尾部残留半帧按协议错误处理。
        /// </summary>
        /// <param name="response">传输返回的响应，不得为 null。</param>
        private void HandleResponse(HttpTransportResponse response)
        {
            byte[] body = response.Body;
            Interlocked.Add(ref _receivedBytes, body.Length);
            if (response.StatusCode < 200 || response.StatusCode > 299)
            {
                Interlocked.Increment(ref _droppedMessages);
                PostError(new HttpRequestException("HTTP 状态码 " + response.StatusCode + "。"));
                return;
            }

            if (body.Length == 0)
            {
                Interlocked.Increment(ref _decodeErrors);
                PostError(new InvalidDataException("HTTP 响应没有协议帧。"));
                return;
            }

            NetFrameDecoder decoder = new NetFrameDecoder(
                _options.MaxBodyLength,
                Math.Max(NetProtocol.HeaderLength, Math.Min(body.Length, 4096)),
                _tuning.ResolveDecompressor(),
                Math.Max(_options.MaxBodyLength, _tuning.MaxBatchBytes));
            try
            {
                NetDecodeStatus status = decoder.Feed(new ReadOnlySpan<byte>(body), this);
                Interlocked.Add(ref _receivedCompressedFrames, decoder.CompressedFrames);
                Interlocked.Add(ref _receivedBatchedMessages, decoder.BatchedMessages);
                if (status == NetDecodeStatus.ProtocolError)
                {
                    Interlocked.Increment(ref _decodeErrors);
                    PostError(new InvalidDataException("HTTP 响应帧格式非法。"));
                    return;
                }

                if (status == NetDecodeStatus.ChecksumError)
                {
                    Interlocked.Increment(ref _checksumErrors);
                }

                if (decoder.BufferedLength > 0)
                {
                    Interlocked.Increment(ref _decodeErrors);
                    PostError(new InvalidDataException("HTTP 响应包含不完整的帧。"));
                }
            }
            finally
            {
                decoder.Dispose();
            }
        }

        /// <summary>投递一次 HTTP 通道错误事件。分发器已经释放时直接丢弃。</summary>
        /// <param name="exception">错误对象，不得为 null。</param>
        private void PostError(Exception exception)
        {
            _dispatcher.PostChannelEvent(
                NetChannelEventKind.Error,
                NetChannelKind.Http,
                _connectionId,
                exception,
                null);
        }

        /// <summary>没有在途请求且已经调用 Dispose 时，释放取消源一次。</summary>
        private void TryDisposeLifetime()
        {
            if (Volatile.Read(ref _disposeRequested) == 0 || Volatile.Read(ref _inflight) != 0)
            {
                return;
            }

            if (Interlocked.Exchange(ref _lifetimeDisposed, 1) == 0)
            {
                _lifetime.Dispose();
            }
        }

        /// <summary>校验并解析完整请求地址。只接受绝对的 http 或 https 地址。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>解析后的地址。</returns>
        /// <exception cref="ArgumentException">地址为空、不是绝对地址或协议不是 http/https。</exception>
        private static Uri ValidateEndpoint(HttpChannelOptions options)
        {
            if (string.IsNullOrEmpty(options.Url))
            {
                throw new ArgumentException("HTTP 地址不能为空。", nameof(options));
            }

            if (!Uri.TryCreate(options.Url, UriKind.Absolute, out Uri? endpoint))
            {
                throw new ArgumentException("HTTP 地址必须是绝对地址。", nameof(options));
            }

            if (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            {
                throw new ArgumentException("HTTP 地址只支持 http 或 https。", nameof(options));
            }

            return endpoint;
        }

        /// <summary>校验超时、并发上限、消息体上限和响应体上限。</summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <exception cref="ArgumentException">请求体类型为空。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一数值参数不在允许范围。</exception>
        private static void ValidateNumbers(HttpChannelOptions options)
        {
            if (string.IsNullOrEmpty(options.ContentType))
            {
                throw new ArgumentException("HTTP 请求体类型不能为空。", nameof(options));
            }

            if (options.TimeoutMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "HTTP 超时必须大于 0。");
            }

            if (options.MaxConcurrentRequests <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "HTTP 并发上限必须大于 0。");
            }

            if (options.MaxBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "HTTP 消息体上限必须大于 0。");
            }

            if (options.MaxResponseBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "HTTP 响应体上限必须大于 0。");
            }
        }
    }
}
