using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 一次 HTTP 响应的只读描述，位于 Core.Net。由 <see cref="IHttpTransport"/> 实现创建并返回，
    /// <see cref="HttpChannel"/> 在同一个异步方法里解析完响应体。
    /// <para>
    /// 寿命与分配：冷路径对象，每次请求创建一个。响应体数组的所有权转给 <see cref="HttpChannel"/>；
    /// 通道只读取，不归还数组池，传输实现每次响应提供独立数组。
    /// </para>
    /// </summary>
    public sealed class HttpTransportResponse
    {
        /// <summary>
        /// 创建响应描述。由传输实现调用。
        /// </summary>
        /// <param name="statusCode">HTTP 状态码，100 到 599。</param>
        /// <param name="body">响应体，不得为 null。所有权转给调用方。</param>
        /// <exception cref="ArgumentNullException"><paramref name="body"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="statusCode"/> 不在 100 到 599。</exception>
        public HttpTransportResponse(int statusCode, byte[] body)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            if (statusCode < 100 || statusCode > 599)
            {
                throw new ArgumentOutOfRangeException(nameof(statusCode), "HTTP 状态码必须在 100 到 599 之间。");
            }

            StatusCode = statusCode;
            Body = body;
        }

        /// <summary>HTTP 状态码。</summary>
        public int StatusCode { get; }

        /// <summary>响应体，所有权转给读取方。</summary>
        public byte[] Body { get; }

        /// <summary>响应体有效字节数，等于 <see cref="Body"/> 的长度。</summary>
        public int BodyLength
        {
            get { return Body.Length; }
        }
    }
}
