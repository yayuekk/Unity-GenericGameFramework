namespace GameFramework.Net
{
    /// <summary>
    /// HTTP 请求方法，位于 Core.Net。只列框架需要的四种，避免把传输层的
    /// <c>System.Net.Http.HttpMethod</c> 暴露给 Core 的公开面。
    /// </summary>
    public enum HttpTransportMethod : byte
    {
        /// <summary>GET，通常不带消息体。</summary>
        Get = 0,

        /// <summary>POST，默认方法，消息帧放在请求体里。</summary>
        Post = 1,

        /// <summary>PUT。</summary>
        Put = 2,

        /// <summary>DELETE。</summary>
        Delete = 3,
    }
}
