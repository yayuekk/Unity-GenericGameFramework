using System;
using GameFramework.Net;

namespace GameFramework.Runtime.Net
{
    /// <summary>
    /// 网络模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器通过本类型注册协议号、
    /// 创建 TCP/KCP/HTTP/WebSocket 通道和读取诊断，不持有 <see cref="NetModule"/>，也不直接创建通道实现。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入；
    /// 每拍由组合根调用模块的 <c>OnTick</c>，本类型不驱动网络，也不暴露 Tick。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，
    /// 不释放模块。所有成员只做一次转发，注册和创建通道是冷路径。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁；通道的 Send 可以在任意线程调用。</para>
    /// </summary>
    public static class NetService
    {
        /// <summary>已装入的网络服务。为 null 表示组合根还没初始化。</summary>
        private static INetService? _service;

        /// <summary>是否已装入网络服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>同时存在的通道上限，由组合根在启动期确定。</summary>
        public static int ChannelCapacity
        {
            get { return CurrentOrThrow.ChannelCapacity; }
        }

        /// <summary>当前仍然存在的通道数量。</summary>
        public static int ChannelCount
        {
            get { return CurrentOrThrow.ChannelCount; }
        }

        /// <summary>
        /// 注册一个协议号处理器。冷路径，不分配；协议号为 0、重复注册或处理器表满时返回 false。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="handler">处理器，不得为 null。本类型不持有所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool RegisterHandler(ushort messageId, INetMessageHandler handler)
        {
            return CurrentOrThrow.RegisterHandler(messageId, handler);
        }

        /// <summary>注销一个协议号处理器。冷路径，不分配。</summary>
        /// <param name="messageId">协议号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool UnregisterHandler(ushort messageId)
        {
            return CurrentOrThrow.UnregisterHandler(messageId);
        }

        /// <summary>注册一个通道生命周期监听器。冷路径，不分配。</summary>
        /// <param name="listener">监听器，不得为 null。本类型不持有所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool RegisterListener(INetChannelListener listener)
        {
            return CurrentOrThrow.RegisterListener(listener);
        }

        /// <summary>注销一个通道生命周期监听器。冷路径，不分配。</summary>
        /// <param name="listener">监听器，不得为 null。</param>
        /// <returns>找到并删除时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool UnregisterListener(INetChannelListener listener)
        {
            return CurrentOrThrow.UnregisterListener(listener);
        }

        /// <summary>
        /// 创建并启动一个 TCP 客户端通道，立即返回。连接结果通过通道事件通知。
        /// 通道容量已满时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>已开始连接的通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static INetChannel? ConnectTcp(TcpChannelOptions options)
        {
            return CurrentOrThrow.ConnectTcp(options);
        }

        /// <summary>
        /// 创建并启动一个 KCP 客户端通道，立即返回。Socket 就绪后通过通道事件通知。
        /// 通道容量已满时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>已开始连接的通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static INetChannel? ConnectKcp(KcpChannelOptions options)
        {
            return CurrentOrThrow.ConnectKcp(options);
        }

        /// <summary>
        /// 创建一个 HTTP 通道，创建后即可发送。没有安装传输时使用默认 BCL 传输。
        /// 通道容量已满时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>可发送的 HTTP 通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static INetChannel? OpenHttp(HttpChannelOptions options)
        {
            return CurrentOrThrow.OpenHttp(options);
        }

        /// <summary>
        /// 创建并启动一个 WebSocket 客户端通道，立即返回。握手结果通过通道事件通知。
        /// 通道容量已满时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。</param>
        /// <returns>已开始握手的通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="ArgumentException">地址不是 ws 或 wss，或子协议非法。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static INetChannel? ConnectWebSocket(WebSocketChannelOptions options)
        {
            return CurrentOrThrow.ConnectWebSocket(options);
        }

        /// <summary>关闭并释放一个通道，立即从服务里移除。</summary>
        /// <param name="channel">要关闭的通道，不得为 null。本方法接管关闭和释放。</param>
        /// <returns>找到并移除时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="channel"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool CloseChannel(INetChannel channel)
        {
            return CurrentOrThrow.CloseChannel(channel);
        }

        /// <summary>安装宿主自己的 HTTP 传输，供之后创建的 HTTP 通道使用。只在启动期调用。</summary>
        /// <param name="transport">HTTP 传输，不得为 null。调用方保留所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="transport"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>，或网络模块已经关闭。</exception>
        public static void InstallHttpTransport(IHttpTransport transport)
        {
            CurrentOrThrow.InstallHttpTransport(transport);
        }

        /// <summary>拷贝一份网络分发器诊断快照。主拍调用，不分配。</summary>
        /// <returns>调用当下的计数。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static NetStats CopyStats()
        {
            return CurrentOrThrow.CopyStats();
        }

        /// <summary>
        /// 装入网络服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">网络服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(INetService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("网络服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下网络服务。只由组合根在停止 Tick、关闭模块之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(INetService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static INetService CurrentOrThrow
        {
            get
            {
                INetService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "网络服务未初始化：Runtime 组合根先调用 NetService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
