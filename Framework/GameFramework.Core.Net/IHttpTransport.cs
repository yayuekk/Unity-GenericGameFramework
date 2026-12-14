using System.Threading;
using System.Threading.Tasks;

namespace GameFramework.Net
{
    /// <summary>
    /// HTTP 传输端口，位于 Core.Net。把「发一个请求、拿一个响应」从 <see cref="HttpChannel"/> 里拆出来，
    /// 服务器和独立进程用 BCL 实现，Unity 可以换成 UnityWebRequest 实现。
    /// <para>
    /// 层：Core.Net 的端口接口。Channel 依赖本接口，不依赖 <c>HttpClient</c> 或 <c>UnityEngine</c>；
    /// 具体实现由宿主在启动期注入。
    /// </para>
    /// <para>
    /// 寿命与分配：实现由宿主创建并持有，Channel 不释放。每次请求会创建请求和响应对象，属于冷路径。
    /// </para>
    /// <para>
    /// 线程：<see cref="SendAsync"/> 可能从任意线程调用，实现必须自己保证线程安全。
    /// 返回的响应体数组所有权转给调用方。
    /// </para>
    /// </summary>
    public interface IHttpTransport
    {
        /// <summary>
        /// 发送一次 HTTP 请求并等待完整响应。取消或超时应该抛出 <see cref="System.OperationCanceledException"/>，
        /// 网络失败抛出其它异常；Channel 会把异常转成通道错误事件。
        /// </summary>
        /// <param name="request">请求描述，不得为 null。只在本次调用期间有效，实现不得保存引用。</param>
        /// <param name="cancellationToken">取消凭证，通道关闭或释放时取消。</param>
        /// <returns>响应描述，不得为 null。响应体所有权转给调用方。</returns>
        Task<HttpTransportResponse> SendAsync(HttpTransportRequest request, CancellationToken cancellationToken);
    }
}
