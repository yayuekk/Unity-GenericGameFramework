using System;
using System.Buffers;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace GameFramework.Net
{
    /// <summary>
    /// 基于 BCL <see cref="HttpClient"/> 的默认 HTTP 传输，位于 Core.Net。服务器和独立进程直接使用；
    /// Unity WebGL 等不支持 HttpClient 的平台由宿主提供自己的 <see cref="IHttpTransport"/>。
    /// <para>
    /// 寿命与分配：构造时创建一个 <see cref="HttpClient"/> 和一个处理器，属于启动期长生命；
    /// 请求、响应和响应体数组属于冷路径。内部读响应体时从数组池借 8 KiB 缓冲，读完立即归还。
    /// </para>
    /// <para>
    /// 线程：<see cref="SendAsync"/> 任意线程可调用，<see cref="HttpClient"/> 本身线程安全；
    /// <see cref="Dispose"/> 后不再接受请求。
    /// </para>
    /// </summary>
    public sealed class BclHttpTransport : IHttpTransport, IDisposable
    {
        /// <summary>读取响应体时使用的临时缓冲大小。</summary>
        private const int ReadBufferSize = 8 * 1024;

        /// <summary>共享的 HttpClient，构造时创建，Dispose 时释放。</summary>
        private readonly HttpClient _client;

        /// <summary>1 表示已经释放。</summary>
        private int _disposed;

        /// <summary>
        /// 创建默认传输。使用关闭 Cookie 的默认处理器，请求超时由每次请求的取消凭证控制。
        /// 构造属于启动期分配。
        /// </summary>
        public BclHttpTransport()
            : this(new HttpClientHandler { UseCookies = false, UseProxy = false })
        {
        }

        /// <summary>
        /// 使用宿主提供的处理器创建传输。处理器由本对象接管并在释放时一起释放。
        /// </summary>
        /// <param name="handler">HTTP 处理器，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        public BclHttpTransport(HttpMessageHandler handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            _client = new HttpClient(handler, true)
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
        }

        /// <summary>
        /// 发送一次请求并读完响应体。非 2xx 状态也正常返回，由 <see cref="HttpChannel"/> 决定是否上报错误。
        /// 超时或取消抛 <see cref="OperationCanceledException"/>，响应体超过上限抛 <see cref="InvalidDataException"/>。
        /// </summary>
        /// <param name="request">请求描述，不得为 null。</param>
        /// <param name="cancellationToken">取消凭证。</param>
        /// <returns>响应描述，响应体数组所有权转给调用方。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="request"/> 为 null。</exception>
        /// <exception cref="ObjectDisposedException">传输已经释放。</exception>
        public async Task<HttpTransportResponse> SendAsync(
            HttpTransportRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(BclHttpTransport));
            }

            using HttpRequestMessage message = new HttpRequestMessage(ToHttpMethod(request.Method), request.Endpoint);
            if (!request.Body.IsEmpty)
            {
                byte[] content = request.Body.ToArray();
                ByteArrayContent body = new ByteArrayContent(content);
                if (MediaTypeHeaderValue.TryParse(request.ContentType, out MediaTypeHeaderValue? mediaType))
                {
                    body.Headers.ContentType = mediaType;
                }

                message.Content = body;
            }

            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(request.TimeoutMilliseconds);

            using HttpResponseMessage response = await _client
                .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);

            long? contentLength = response.Content.Headers.ContentLength;
            if (contentLength.HasValue && contentLength.Value > request.MaxResponseBodyLength)
            {
                throw new InvalidDataException("HTTP 响应体超过配置上限。");
            }

            byte[] bodyBytes;
            using (Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            {
                bodyBytes = await ReadBodyAsync(stream, contentLength, request.MaxResponseBodyLength, timeout.Token)
                    .ConfigureAwait(false);
            }

            return new HttpTransportResponse((int)response.StatusCode, bodyBytes);
        }

        /// <summary>释放 HttpClient 和处理器。重复调用是空操作。</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _client.Dispose();
        }

        /// <summary>
        /// 从响应流读取完整消息体，超过上限立即抛异常。读取缓冲从数组池借入，返回时归还。
        /// </summary>
        /// <param name="stream">响应流，不得为 null。本方法不释放它。</param>
        /// <param name="contentLength">Content-Length；未知时为 null，只用于预分配容量。</param>
        /// <param name="maxLength">允许的最大字节数，必须大于 0。</param>
        /// <param name="cancellationToken">取消凭证。</param>
        /// <returns>响应体数组，所有权转给调用方。</returns>
        /// <exception cref="InvalidDataException">响应体超过上限。</exception>
        private static async Task<byte[]> ReadBodyAsync(
            Stream stream,
            long? contentLength,
            int maxLength,
            CancellationToken cancellationToken)
        {
            int capacity = contentLength.HasValue && contentLength.Value > 0
                ? (int)Math.Min(contentLength.Value, maxLength)
                : 256;
            using MemoryStream memory = new MemoryStream(capacity);
            byte[] buffer = ArrayPool<byte>.Shared.Rent(ReadBufferSize);
            try
            {
                int total = 0;
                while (true)
                {
                    int read = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }

                    total += read;
                    if (total > maxLength)
                    {
                        throw new InvalidDataException("HTTP 响应体超过配置上限。");
                    }

                    memory.Write(buffer, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            return memory.ToArray();
        }

        /// <summary>把框架的请求方法转成 BCL 的 <see cref="HttpMethod"/>。</summary>
        /// <param name="method">框架请求方法。</param>
        /// <returns>BCL 请求方法。</returns>
        private static HttpMethod ToHttpMethod(HttpTransportMethod method)
        {
            switch (method)
            {
                case HttpTransportMethod.Get:
                    return HttpMethod.Get;
                case HttpTransportMethod.Put:
                    return HttpMethod.Put;
                case HttpTransportMethod.Delete:
                    return HttpMethod.Delete;
                default:
                    return HttpMethod.Post;
            }
        }
    }
}
