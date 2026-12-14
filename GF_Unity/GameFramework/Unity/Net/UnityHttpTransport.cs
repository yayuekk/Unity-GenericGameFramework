using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GameFramework.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace GameFramework.Unity.Net
{
    /// <summary>
    /// 基于 <see cref="UnityWebRequest"/> 的 HTTP 传输，位于 Unity 层。实现 Core.Net 的
    /// <see cref="IHttpTransport"/> 端口，供 <c>HttpChannel</c> 在 Unity 客户端和 WebGL 平台上
    /// 发请求、收响应；BCL 的 <see cref="System.Net.Http.HttpClient"/> 不进入 Unity 构建。
    /// <para>
    /// 层：Unity 宿主实现。Core.Net 只认端口，不引用 <c>UnityEngine</c>；本类型由
    /// <see cref="GameFramework.Unity.Host.UnityRuntimeBootstrap"/> 在启动期创建并
    /// <c>NetService.InstallHttpTransport</c> 安装，之后创建的 HTTP 通道都使用它。
    /// </para>
    /// <para>
    /// 寿命与分配：构造时创建同步上下文引用和在途请求表，属于启动期长生命分配；每次请求
    /// 创建的请求描述、响应对象、请求体数组、取消源和在途登记属于冷路径，请求结束即不可达。
    /// 响应体在返回前复制成独立数组，所有权转给 <c>HttpChannel</c>。
    /// </para>
    /// <para>
    /// 线程：<see cref="SendAsync"/> 可以从任意线程调用。UnityWebRequest 只能在 Unity 主线程
    /// 创建和释放，所以非主线程调用会先投递到构造时捕获的同步上下文；超时和取消通过
    /// <c>CancelAfter</c> 加 <c>Abort</c> 结束请求。<see cref="Dispose"/> 应在主线程调用，
    /// 非主线程调用会投递到主线程。
    /// </para>
    /// </summary>
    public sealed class UnityHttpTransport : IHttpTransport, IDisposable
    {
        /// <summary>在途请求表的初始容量。HTTP 并发由通道上限控制，这里只是启动期预留。</summary>
        private const int ActiveRequestCapacity = 8;

        /// <summary>构造时捕获的 Unity 主线程同步上下文；为 null 时只能从主线程调用。</summary>
        private readonly SynchronizationContext _mainContext;

        /// <summary>构造时所在线程，之后不再变化；用于判断是否已经在 Unity 主线程。</summary>
        private readonly int _mainThreadId;

        /// <summary>当前在途的 UnityWebRequest。只在 Unity 主线程增删，Dispose 时用来中止。</summary>
        private readonly List<UnityWebRequest> _active;

        /// <summary>1 表示已经释放。释放后的请求直接抛 <see cref="ObjectDisposedException"/>。</summary>
        private int _disposed;

        /// <summary>
        /// 创建传输并捕获当前线程作为 Unity 主线程。必须在 Unity 主线程构造，通常由
        /// <see cref="GameFramework.Unity.Host.UnityRuntimeBootstrap"/> 在启动期调用一次。
        /// 构造属于启动期分配，不发起任何请求。
        /// </summary>
        public UnityHttpTransport()
        {
            _mainThreadId = Environment.CurrentManagedThreadId;
            _mainContext = SynchronizationContext.Current;
            _active = new List<UnityWebRequest>(ActiveRequestCapacity);
        }

        /// <summary>
        /// 发送一次 HTTP 请求并等待完整响应。主线程调用直接在当前线程推进；其它线程先投递到
        /// 构造时捕获的 Unity 同步上下文。取消或超时抛 <see cref="OperationCanceledException"/>，
        /// 没有拿到 HTTP 响应时抛 <see cref="HttpRequestException"/>，响应体超过上限抛
        /// <see cref="InvalidDataException"/>。所有异常都通过返回的任务交给调用方，不写日志。
        /// </summary>
        /// <param name="request">请求描述，不得为 null。只在本次调用期间读取，不保存引用。</param>
        /// <param name="cancellationToken">取消凭证，通道关闭或请求超时时取消。</param>
        /// <returns>响应描述，响应体数组所有权转给调用方。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="request"/> 为 null。</exception>
        /// <exception cref="ObjectDisposedException">传输已经释放。</exception>
        /// <exception cref="InvalidOperationException">非主线程调用，且构造时没有捕获同步上下文。</exception>
        public Task<HttpTransportResponse> SendAsync(
            HttpTransportRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(UnityHttpTransport));
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<HttpTransportResponse>(cancellationToken);
            }

            if (Environment.CurrentManagedThreadId == _mainThreadId)
            {
                return SendOnMainThreadAsync(request, cancellationToken);
            }

            SynchronizationContext context = _mainContext;
            if (context == null)
            {
                throw new InvalidOperationException(
                    "UnityHttpTransport 必须在 Unity 主线程构造，非主线程调用需要主线程同步上下文。");
            }

            PendingRequest pending = new PendingRequest(request, cancellationToken);
            context.Post(StartPendingRequest, pending);
            return pending.Completion.Task;
        }

        /// <summary>
        /// 释放传输：标记释放并中止所有在途请求，让各自的异步方法在 <c>finally</c> 里释放
        /// UnityWebRequest。重复调用是空操作；非主线程调用会先投递到主线程，避免在别人的线程
        /// 上碰 Unity 对象。通道应先关闭，正常关闭顺序里此时已经没有在途请求。
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            if (Environment.CurrentManagedThreadId == _mainThreadId)
            {
                AbortActiveRequests();
                return;
            }

            SynchronizationContext context = _mainContext;
            if (context != null)
            {
                context.Post(AbortActiveRequestsCallback, null);
            }
        }

        /// <summary>
        /// 在 Unity 主线程创建 UnityWebRequest 并等待它完成。超时由 <see cref="CancellationTokenSource"/>
        /// 精确到毫秒，取消回调把 <c>Abort</c> 投递到主线程；<see cref="UnityWebRequest.timeout"/>
        /// 只做秒级兜底。请求对象在 <c>finally</c> 里从在途表移除并释放。
        /// </summary>
        /// <param name="request">请求描述，不得为 null。只在本次调用期间读取。</param>
        /// <param name="cancellationToken">调用方取消凭证。</param>
        /// <returns>响应描述，响应体数组所有权转给调用方。</returns>
        private async Task<HttpTransportResponse> SendOnMainThreadAsync(
            HttpTransportRequest request,
            CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(UnityHttpTransport));
            }

            using CancellationTokenSource timeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(request.TimeoutMilliseconds);

            UnityWebRequest webRequest = null;
            CancellationTokenRegistration abortRegistration = default;
            try
            {
                webRequest = CreateWebRequest(request);
                _active.Add(webRequest);

                // 先启动请求再登记取消：登记时凭证已经取消会立刻回调并 Abort，不会对着没启动的请求中止。
                UnityWebRequestAsyncOperation operation = webRequest.SendWebRequest();
                abortRegistration = timeout.Token.Register(AbortOnCancellation, webRequest);

                await WaitForOperationAsync(operation);

                if (Volatile.Read(ref _disposed) != 0)
                {
                    throw new ObjectDisposedException(nameof(UnityHttpTransport));
                }

                if (timeout.IsCancellationRequested)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    throw new OperationCanceledException("HTTP 请求超时。");
                }

                return BuildResponse(webRequest, request.MaxResponseBodyLength);
            }
            finally
            {
                abortRegistration.Dispose();
                if (webRequest != null)
                {
                    _active.Remove(webRequest);
                    webRequest.Dispose();
                }
            }
        }

        /// <summary>
        /// 构造 <see cref="UnityWebRequest"/>：设置请求方法、空请求体、Content-Type 和秒级兜底超时。
        /// 只在 Unity 主线程调用；请求体和下载处理器由 UnityWebRequest 随请求一起释放。
        /// </summary>
        /// <param name="request">请求描述，不得为 null。本方法只读取。</param>
        /// <returns>已经配置好的请求，由调用方负责释放。</returns>
        private static UnityWebRequest CreateWebRequest(HttpTransportRequest request)
        {
            UnityWebRequest webRequest =
                new UnityWebRequest(request.Endpoint.AbsoluteUri, ToMethodString(request.Method));
            webRequest.downloadHandler = new DownloadHandlerBuffer();
            webRequest.disposeDownloadHandlerOnDispose = true;

            if (!request.Body.IsEmpty)
            {
                webRequest.uploadHandler = new UploadHandlerRaw(request.Body.ToArray());
                webRequest.disposeUploadHandlerOnDispose = true;
            }

            webRequest.SetRequestHeader("Content-Type", request.ContentType);

            // UnityWebRequest.timeout 只接受整数秒；毫秒级超时由 CancelAfter 负责，这里取整到秒兜底。
            long timeoutSeconds = (request.TimeoutMilliseconds + 999L) / 1000L;
            webRequest.timeout = timeoutSeconds > int.MaxValue ? int.MaxValue : (int)timeoutSeconds;
            return webRequest;
        }

        /// <summary>
        /// 等一次 UnityWebRequest 异步操作完成。Unity 2022 的
        /// <see cref="UnityWebRequestAsyncOperation"/> 不实现 <c>GetAwaiter</c>，这里用
        /// <c>completed</c> 事件完成一个任务；续体回到捕获的 Unity 主线程，之后可以安全读取下载处理器。
        /// </summary>
        /// <param name="operation">已经启动的异步操作，不得为 null。</param>
        /// <returns>操作完成时结束的任务。</returns>
        private static Task WaitForOperationAsync(UnityWebRequestAsyncOperation operation)
        {
            OperationCompletion completion = new OperationCompletion();
            if (operation.isDone)
            {
                completion.Complete();
                return completion.Task;
            }

            operation.completed += completion.OnCompleted;
            return completion.Task;
        }

        /// <summary>
        /// 把 UnityWebRequest 的结果转成框架响应。2xx 和 4xx/5xx 都算拿到了 HTTP 响应，
        /// 状态码交给 <c>HttpChannel</c> 判断；没有 HTTP 状态码的连接错误才抛异常。
        /// </summary>
        /// <param name="webRequest">已经完成的请求，不得为 null。</param>
        /// <param name="maxResponseBodyLength">响应体上限，必须大于 0。</param>
        /// <returns>响应描述，响应体数组所有权转给调用方。</returns>
        /// <exception cref="HttpRequestException">没有拿到 HTTP 响应。</exception>
        /// <exception cref="InvalidDataException">状态码或响应体长度非法。</exception>
        private static HttpTransportResponse BuildResponse(
            UnityWebRequest webRequest,
            int maxResponseBodyLength)
        {
            UnityWebRequest.Result result = webRequest.result;
            if (result != UnityWebRequest.Result.Success && result != UnityWebRequest.Result.ProtocolError)
            {
                string message = string.IsNullOrEmpty(webRequest.error)
                    ? "HTTP 请求失败。"
                    : webRequest.error;
                throw new HttpRequestException(message);
            }

            long statusCode = webRequest.responseCode;
            if (statusCode < 100 || statusCode > 599)
            {
                throw new InvalidDataException("HTTP 响应状态码非法。");
            }

            return new HttpTransportResponse((int)statusCode, CopyResponseBody(webRequest, maxResponseBodyLength));
        }

        /// <summary>
        /// 把 Unity 下载处理器里的响应体复制成独立数组。返回的数组完全归调用方所有，不依赖
        /// UnityWebRequest 的生命周期；空响应返回共享的空数组，不分配。
        /// </summary>
        /// <param name="webRequest">已经完成的请求，不得为 null。</param>
        /// <param name="maxResponseBodyLength">响应体上限，必须大于 0。</param>
        /// <returns>响应体副本；没有响应体时返回空数组。</returns>
        /// <exception cref="InvalidDataException">响应体超过配置上限。</exception>
        private static byte[] CopyResponseBody(UnityWebRequest webRequest, int maxResponseBodyLength)
        {
            DownloadHandler handler = webRequest.downloadHandler;
            byte[] data = handler == null ? null : handler.data;
            if (data == null || data.Length == 0)
            {
                return Array.Empty<byte>();
            }

            if (data.Length > maxResponseBodyLength)
            {
                throw new InvalidDataException("HTTP 响应体超过配置上限。");
            }

            byte[] copy = new byte[data.Length];
            Buffer.BlockCopy(data, 0, copy, 0, data.Length);
            return copy;
        }

        /// <summary>
        /// 同步上下文回调：在主线程开始一次后台线程投递的请求，并把结果接回等待方的任务。
        /// 这里用 <c>ContinueWith</c> 接结果，不在主线程阻塞等待。
        /// </summary>
        /// <param name="state">投递时创建的 <see cref="PendingRequest"/>，不得为 null。</param>
        private void StartPendingRequest(object state)
        {
            PendingRequest pending = (PendingRequest)state!;
            Task<HttpTransportResponse> task;
            try
            {
                task = SendOnMainThreadAsync(pending.Request, pending.CancellationToken);
            }
            catch (Exception exception)
            {
                pending.Completion.TrySetException(exception);
                return;
            }

            task.ContinueWith(
                CompletePendingRequest,
                pending,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        /// <summary>
        /// 把主线程请求任务的三种结局转写到等待方的 <see cref="TaskCompletionSource{TResult}"/>。
        /// 可能在主线程或线程池线程执行，只碰任务对象，不碰 Unity API。
        /// </summary>
        /// <param name="task">已经结束的请求任务，不得为 null。</param>
        /// <param name="state">投递时创建的 <see cref="PendingRequest"/>，不得为 null。</param>
        private static void CompletePendingRequest(Task<HttpTransportResponse> task, object state)
        {
            PendingRequest pending = (PendingRequest)state!;
            if (task.IsCanceled)
            {
                pending.Completion.TrySetCanceled(pending.CancellationToken);
            }
            else if (task.IsFaulted)
            {
                pending.Completion.TrySetException(task.Exception!.InnerExceptions);
            }
            else
            {
                pending.Completion.TrySetResult(task.Result);
            }
        }

        /// <summary>
        /// 取消回调：中止对应的 UnityWebRequest。已经在主线程时直接中止，否则投递到主线程，
        /// 避免在取消定时器线程上碰 Unity 对象。
        /// </summary>
        /// <param name="state">要中止的 <see cref="UnityWebRequest"/>，不得为 null。</param>
        private void AbortOnCancellation(object state)
        {
            if (Environment.CurrentManagedThreadId == _mainThreadId)
            {
                AbortRequest(state);
                return;
            }

            SynchronizationContext context = _mainContext;
            if (context != null)
            {
                context.Post(AbortRequest, state);
            }
        }

        /// <summary>主线程回调的版本，用于同步上下文的 <c>Post</c>。</summary>
        /// <param name="state">要中止的 <see cref="UnityWebRequest"/>，不得为 null。</param>
        private void AbortActiveRequestsCallback(object state)
        {
            AbortActiveRequests();
        }

        /// <summary>中止在途请求表里的全部请求并清空登记。只在 Unity 主线程调用。</summary>
        private void AbortActiveRequests()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                _active[i].Abort();
            }

            _active.Clear();
        }

        /// <summary>中止一个请求。只在 Unity 主线程调用，释放仍由请求自己的 <c>finally</c> 负责。</summary>
        /// <param name="state">要中止的 <see cref="UnityWebRequest"/>，不得为 null。</param>
        private static void AbortRequest(object state)
        {
            if (state is UnityWebRequest webRequest)
            {
                webRequest.Abort();
            }
        }

        /// <summary>把框架的请求方法转成 UnityWebRequest 认识的字符串。</summary>
        /// <param name="method">框架请求方法。</param>
        /// <returns>GET、POST、PUT 或 DELETE。</returns>
        private static string ToMethodString(HttpTransportMethod method)
        {
            switch (method)
            {
                case HttpTransportMethod.Get:
                    return "GET";
                case HttpTransportMethod.Put:
                    return "PUT";
                case HttpTransportMethod.Delete:
                    return "DELETE";
                default:
                    return "POST";
            }
        }

        /// <summary>
        /// 一次 UnityWebRequest 异步操作的完成桥。事件回调在主线程触发，只设置任务结果；
        /// 每次请求创建一个，属于冷路径分配。
        /// </summary>
        private sealed class OperationCompletion
        {
            /// <summary>操作完成信号；续体异步调度，不在 Unity 的事件回调里重入业务。</summary>
            private readonly TaskCompletionSource<bool> _completion =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            /// <summary>操作完成时结束的任务，由等待方持有。</summary>
            public Task Task
            {
                get { return _completion.Task; }
            }

            /// <summary>异步操作的完成回调。由 Unity 主线程调用，不分配。</summary>
            /// <param name="operation">已经完成的异步操作；本类只用来触发信号，不读取它。</param>
            public void OnCompleted(AsyncOperation operation)
            {
                _completion.TrySetResult(true);
            }

            /// <summary>操作在登记前就已经完成时直接置位。只在 <see cref="WaitForOperationAsync"/> 里调用。</summary>
            public void Complete()
            {
                _completion.TrySetResult(true);
            }
        }

        /// <summary>
        /// 一次从后台线程投递到主线程的请求。等待方通过 <see cref="Completion"/> 拿到结果，
        /// 投递对象在请求结束后随任务一起不可达，属于冷路径分配。
        /// </summary>
        private sealed class PendingRequest
        {
            /// <summary>请求描述，只在本次调用期间有效。</summary>
            public readonly HttpTransportRequest Request;

            /// <summary>调用方取消凭证，透传给主线程请求。</summary>
            public readonly CancellationToken CancellationToken;

            /// <summary>等待方任务；结果、取消和异常都转写到这里。</summary>
            public readonly TaskCompletionSource<HttpTransportResponse> Completion;

            /// <summary>
            /// 创建一次后台投递的上下文。构造属于冷路径分配。
            /// </summary>
            /// <param name="request">请求描述，不得为 null。本类不持有所有权。</param>
            /// <param name="cancellationToken">调用方取消凭证。</param>
            public PendingRequest(HttpTransportRequest request, CancellationToken cancellationToken)
            {
                Request = request;
                CancellationToken = cancellationToken;
                Completion = new TaskCompletionSource<HttpTransportResponse>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }
}
