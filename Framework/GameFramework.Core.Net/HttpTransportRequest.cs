using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 一次 HTTP 请求的只读描述，位于 Core.Net。由 <see cref="HttpChannel"/> 创建并交给
    /// <see cref="IHttpTransport"/>；请求体是已经编码好的协议帧。
    /// <para>
    /// 寿命与分配：冷路径对象，每次请求创建一个。请求体缓冲由 <see cref="HttpChannel"/> 从数组池借入，
    /// 只在 <see cref="IHttpTransport.SendAsync"/> 执行期间有效；传输实现不得保存引用到调用结束之后。
    /// </para>
    /// </summary>
    public sealed class HttpTransportRequest
    {
        /// <summary>
        /// 创建请求描述。只由 <see cref="HttpChannel"/> 调用。
        /// </summary>
        /// <param name="endpoint">目标地址，不得为 null。</param>
        /// <param name="method">请求方法。</param>
        /// <param name="body">已经编码的协议帧，只读，调用结束后失效。</param>
        /// <param name="contentType">请求体类型，不得为空。</param>
        /// <param name="timeoutMilliseconds">本次请求超时毫秒数，必须大于 0。</param>
        /// <param name="maxResponseBodyLength">允许的最大响应体字节数，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="contentType"/> 为空。</exception>
        /// <exception cref="ArgumentOutOfRangeException">数值参数不在允许范围。</exception>
        internal HttpTransportRequest(
            Uri endpoint,
            HttpTransportMethod method,
            ReadOnlyMemory<byte> body,
            string contentType,
            int timeoutMilliseconds,
            int maxResponseBodyLength)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException(nameof(endpoint));
            }

            if (string.IsNullOrEmpty(contentType))
            {
                throw new ArgumentException("HTTP 请求体类型不能为空。", nameof(contentType));
            }

            if (timeoutMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds), "HTTP 超时必须大于 0。");
            }

            if (maxResponseBodyLength <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxResponseBodyLength), "HTTP 响应体上限必须大于 0。");
            }

            Endpoint = endpoint;
            Method = method;
            Body = body;
            ContentType = contentType;
            TimeoutMilliseconds = timeoutMilliseconds;
            MaxResponseBodyLength = maxResponseBodyLength;
        }

        /// <summary>目标地址。</summary>
        public Uri Endpoint { get; }

        /// <summary>请求方法。</summary>
        public HttpTransportMethod Method { get; }

        /// <summary>已经编码的协议帧，只在本请求执行期间有效。</summary>
        public ReadOnlyMemory<byte> Body { get; }

        /// <summary>请求体类型。</summary>
        public string ContentType { get; }

        /// <summary>本次请求超时毫秒数。</summary>
        public int TimeoutMilliseconds { get; }

        /// <summary>允许的最大响应体字节数。</summary>
        public int MaxResponseBodyLength { get; }
    }
}
