using GameFramework.Net;
using GameFramework.Threading;

namespace GameFramework.Runtime.Net
{
    /// <summary>
    /// 对上层暴露的网络服务，位于 Runtime。Unity、XLua、Lua 和服务器通过静态类
    /// <see cref="NetService"/> 注册协议号、创建 TCP/KCP/HTTP/WebSocket 通道并读取诊断，不直接接触
    /// <see cref="NetDispatcher"/>、<see cref="WorkerPool"/> 或具体通道类型。
    /// <para>
    /// 实现由 Runtime 组合根在启动期创建并持有。本接口不暴露 Tick、Shutdown 和分发器；
    /// 每拍排空网络消息由组合根驱动，关闭由组合根调用模块的 Shutdown。
    /// </para>
    /// <para>
    /// 线程：注册、注销、创建通道、关闭通道和安装 HTTP 传输只在主拍调用，没有锁。
    /// 通道的 <see cref="INetChannel.Send"/> 可以在任意线程调用；消息处理器和通道监听器仍由主拍回调。
    /// </para>
    /// </summary>
    public interface INetService
    {
        /// <summary>同时存在的通道上限，由组合根在启动期确定，不扩容。</summary>
        int ChannelCapacity { get; }

        /// <summary>当前仍然存在的通道数量，包含正在连接和已经关闭但还没回收的通道。</summary>
        int ChannelCount { get; }

        /// <summary>
        /// 注册一个协议号处理器。冷路径，不分配；协议号为 0、重复注册或处理器表满时返回 false。
        /// 同一个协议号只允许一个处理器，后注册的不会覆盖先注册的。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="handler">处理器，不得为 null。服务不持有所有权，注销后由调用方释放。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        bool RegisterHandler(ushort messageId, INetMessageHandler handler);

        /// <summary>注销一个协议号处理器。冷路径，不分配。</summary>
        /// <param name="messageId">协议号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        bool UnregisterHandler(ushort messageId);

        /// <summary>
        /// 注册一个通道生命周期监听器。冷路径，不分配；重复注册或监听器表满时返回 false。
        /// </summary>
        /// <param name="listener">监听器，不得为 null。服务不持有所有权，注销后由调用方释放。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        bool RegisterListener(INetChannelListener listener);

        /// <summary>注销一个通道生命周期监听器。冷路径，不分配。</summary>
        /// <param name="listener">监听器，不得为 null。</param>
        /// <returns>找到并删除时返回 true。</returns>
        bool UnregisterListener(INetChannelListener listener);

        /// <summary>
        /// 创建一个 TCP 客户端通道并启动连接。立即返回，连接结果通过
        /// <see cref="NetChannelEventKind.Connected"/> 或 <see cref="NetChannelEventKind.Error"/> 通知。
        /// 通道容量已满时返回 null；配置非法时由通道构造抛异常。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。调用方保留所有权，服务只读。</param>
        /// <returns>已开始连接的通道；容量已满时返回 null。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="System.ArgumentException">配置里的地址或端口非法。</exception>
        /// <exception cref="System.ArgumentOutOfRangeException">配置里的数值参数非法。</exception>
        INetChannel? ConnectTcp(TcpChannelOptions options);

        /// <summary>
        /// 创建一个 KCP 客户端通道并启动 UDP 连接。立即返回，Socket 就绪后投递
        /// <see cref="NetChannelEventKind.Connected"/>。通道容量已满时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。调用方保留所有权，服务只读。</param>
        /// <returns>已开始连接的通道；容量已满时返回 null。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="System.ArgumentException">配置里的地址或端口非法。</exception>
        /// <exception cref="System.ArgumentOutOfRangeException">配置里的数值参数非法。</exception>
        INetChannel? ConnectKcp(KcpChannelOptions options);

        /// <summary>
        /// 创建一个 HTTP 通道，创建后即可发送。使用当前安装的 <see cref="IHttpTransport"/>；
        /// 没有安装时使用默认 BCL 传输。通道容量已满时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。调用方保留所有权，服务只读。</param>
        /// <returns>可发送的 HTTP 通道；容量已满时返回 null。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="System.ArgumentException">配置里的地址、协议或请求体类型非法。</exception>
        /// <exception cref="System.ArgumentOutOfRangeException">配置里的数值参数非法。</exception>
        INetChannel? OpenHttp(HttpChannelOptions options);

        /// <summary>
        /// 创建一个 WebSocket 客户端通道并启动握手。立即返回，结果通过
        /// <see cref="NetChannelEventKind.Connected"/> 或 <see cref="NetChannelEventKind.Error"/> 通知。
        /// 通道容量已满时返回 null。二进制消息里承载与 TCP 相同的协议帧。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。调用方保留所有权，服务只读。</param>
        /// <returns>已开始握手的通道；容量已满时返回 null。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="System.ArgumentException">地址不是 ws 或 wss，或子协议非法。</exception>
        /// <exception cref="System.ArgumentOutOfRangeException">配置里的数值参数非法。</exception>
        INetChannel? ConnectWebSocket(WebSocketChannelOptions options);

        /// <summary>
        /// 关闭并释放一个通道，立即从服务里移除。通道已经关闭或不属于本服务时返回 false。
        /// 关闭后仍在分发队列里的消息不会被撤回，主拍仍可能回调对应处理器。
        /// </summary>
        /// <param name="channel">要关闭的通道，不得为 null。本方法接管关闭和释放。</param>
        /// <returns>找到并移除时返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="channel"/> 为 null。</exception>
        bool CloseChannel(INetChannel channel);

        /// <summary>
        /// 安装宿主自己的 HTTP 传输，供之后创建的 HTTP 通道使用。已经创建的通道继续使用旧传输。
        /// 服务不释放安装进来的传输；默认 BCL 传输由服务自己释放。只在启动期调用。
        /// </summary>
        /// <param name="transport">HTTP 传输，不得为 null。调用方保留所有权。</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="transport"/> 为 null。</exception>
        void InstallHttpTransport(IHttpTransport transport);

        /// <summary>拷贝一份网络分发器诊断快照。主拍调用，不分配。</summary>
        /// <returns>调用当下的计数。队列长度是估算值。</returns>
        NetStats CopyStats();
    }
}
