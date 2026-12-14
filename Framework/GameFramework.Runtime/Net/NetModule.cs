using System;
using GameFramework.Logging;
using GameFramework.Net;
using GameFramework.Runtime.Tick;
using GameFramework.Threading;

namespace GameFramework.Runtime.Net
{
    /// <summary>
    /// 网络模块，位于 Runtime。把 Core.Net 的分发器、工作线程池和四个通道实现组装成
    /// 一个每拍排空的模块：IO 线程接收，工作线程解析成帧，<see cref="OnTick"/> 在主拍按协议号
    /// 回调业务并回收已经关闭的通道。
    /// <para>
    /// 层：Runtime 只做组装和生命周期，不复制帧解析、校验和、TCP 粘包或 KCP 重传算法。
    /// 通道实例由本模块创建并持有，关闭时统一释放。
    /// </para>
    /// <para>
    /// 寿命与分配：通道槽位、分发器队列、处理器表和监听器表在构造时一次分配，属于启动期长生命。
    /// 通道创建和 HTTP 传输属于冷路径；<see cref="OnTick"/> 的派发热路径不分配。默认 BCL HTTP
    /// 传输在第一次创建 HTTP 通道时才构造，模块自己释放；宿主安装的传输由宿主持有。
    /// </para>
    /// <para>
    /// 线程：构造、注册、创建通道、<see cref="OnTick"/>、<see cref="Shutdown"/> 只在主拍调用，没有锁。
    /// 通道自己的 IO 线程和解析任务不在本模块里回调业务；它们只把消息放进分发器。
    /// </para>
    /// </summary>
    public sealed class NetModule : INetService, ITickable
    {
        /// <summary>默认通道槽位数量。</summary>
        public const int DefaultChannelCapacity = 32;

        /// <summary>默认待派发消息队列容量。</summary>
        public const int DefaultMessageCapacity = 1024;

        /// <summary>默认待派发事件队列容量。</summary>
        public const int DefaultEventCapacity = 64;

        /// <summary>默认协议号处理器数量上限。</summary>
        public const int DefaultHandlerCapacity = 128;

        /// <summary>默认通道生命周期监听器数量上限。</summary>
        public const int DefaultListenerCapacity = 8;

        /// <summary>默认每拍最多派发的消息条数。</summary>
        public const int DefaultMaxMessagesPerTick = 1024;

        /// <summary>默认每拍最多派发的通道事件条数。</summary>
        public const int DefaultMaxEventsPerTick = 64;

        /// <summary>公共分发器和消息对象池。由本模块创建并持有，关闭时释放。</summary>
        private readonly NetDispatcher _dispatcher;

        /// <summary>解析工作线程池。由组合根创建并持有，本模块只使用，不停止它。</summary>
        private readonly WorkerPool _workers;

        /// <summary>通道槽位，按创建顺序保存；关闭后置 null 留空洞供下次复用。</summary>
        private readonly INetChannel?[] _channels;

        /// <summary>每拍最多派发的消息条数，构造时确定。</summary>
        private readonly int _maxMessagesPerTick;

        /// <summary>每拍最多派发的通道事件条数，构造时确定。</summary>
        private readonly int _maxEventsPerTick;

        /// <summary>当前通道数量，不含已经回收的槽位。</summary>
        private int _channelCount;

        /// <summary>下一个通道编号，单调递增，进程内不复用。</summary>
        private int _nextConnectionId;

        /// <summary>当前安装的 HTTP 传输；没有安装且没创建过 HTTP 通道时为 null。</summary>
        private IHttpTransport? _httpTransport;

        /// <summary>1 表示当前 HTTP 传输是模块创建的默认 BCL 传输，关闭时由模块释放。</summary>
        private bool _ownsHttpTransport;

        /// <summary>是否已经关闭。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建网络模块并一次分配队列、处理器表、监听器表和通道槽位。构造属于启动期分配，
        /// 不创建任何通道，也不创建默认 HTTP 传输。
        /// </summary>
        /// <param name="workers">解析工作线程池，不得为 null。由组合根持有，本模块不停止它。</param>
        /// <param name="channelCapacity">通道槽位上限，必须大于 0。</param>
        /// <param name="messageCapacity">待派发消息队列容量，必须大于 0。</param>
        /// <param name="eventCapacity">待派发事件队列容量，必须大于 0。</param>
        /// <param name="handlerCapacity">协议号处理器数量上限，必须大于 0。</param>
        /// <param name="listenerCapacity">通道监听器数量上限，必须大于 0。</param>
        /// <param name="maxMessagesPerTick">每拍最多派发的消息条数，必须大于 0。</param>
        /// <param name="maxEventsPerTick">每拍最多派发的通道事件条数，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="workers"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量或上限小于等于 0。</exception>
        public NetModule(
            WorkerPool workers,
            int channelCapacity = DefaultChannelCapacity,
            int messageCapacity = DefaultMessageCapacity,
            int eventCapacity = DefaultEventCapacity,
            int handlerCapacity = DefaultHandlerCapacity,
            int listenerCapacity = DefaultListenerCapacity,
            int maxMessagesPerTick = DefaultMaxMessagesPerTick,
            int maxEventsPerTick = DefaultMaxEventsPerTick)
        {
            if (workers == null)
            {
                throw new ArgumentNullException(nameof(workers));
            }

            if (channelCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(channelCapacity), "网络通道容量必须大于 0。");
            }

            if (messageCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(messageCapacity), "网络消息队列容量必须大于 0。");
            }

            if (eventCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(eventCapacity), "网络事件队列容量必须大于 0。");
            }

            if (handlerCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(handlerCapacity), "网络处理器容量必须大于 0。");
            }

            if (listenerCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(listenerCapacity), "网络监听器容量必须大于 0。");
            }

            if (maxMessagesPerTick <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxMessagesPerTick), "每拍消息上限必须大于 0。");
            }

            if (maxEventsPerTick <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxEventsPerTick), "每拍事件上限必须大于 0。");
            }

            _workers = workers;
            _dispatcher = new NetDispatcher(messageCapacity, eventCapacity, handlerCapacity, listenerCapacity);
            _channels = new INetChannel[channelCapacity];
            _maxMessagesPerTick = maxMessagesPerTick;
            _maxEventsPerTick = maxEventsPerTick;
            _nextConnectionId = 1;
        }

        /// <summary>同时存在的通道上限，构造时确定。</summary>
        public int ChannelCapacity
        {
            get { return _channels.Length; }
        }

        /// <summary>当前仍然存在的通道数量，包含正在连接和已经关闭但还没回收的通道。</summary>
        public int ChannelCount
        {
            get { return _channelCount; }
        }

        /// <summary>是否已经关闭。关闭后 Tick 变成空操作，创建通道返回 null。</summary>
        public bool IsShutdown
        {
            get { return _isShutdown; }
        }

        /// <summary>
        /// 注册一个协议号处理器。冷路径，不分配；协议号为 0、重复注册或处理器表满时返回 false。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="handler">处理器，不得为 null。模块不持有所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        public bool RegisterHandler(ushort messageId, INetMessageHandler handler)
        {
            return _dispatcher.RegisterHandler(messageId, handler);
        }

        /// <summary>注销一个协议号处理器。冷路径，不分配。</summary>
        /// <param name="messageId">协议号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        public bool UnregisterHandler(ushort messageId)
        {
            return _dispatcher.UnregisterHandler(messageId);
        }

        /// <summary>注册一个通道生命周期监听器。冷路径，不分配。</summary>
        /// <param name="listener">监听器，不得为 null。模块不持有所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        public bool RegisterListener(INetChannelListener listener)
        {
            return _dispatcher.RegisterListener(listener);
        }

        /// <summary>注销一个通道生命周期监听器。冷路径，不分配。</summary>
        /// <param name="listener">监听器，不得为 null。</param>
        /// <returns>找到并删除时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        public bool UnregisterListener(INetChannelListener listener)
        {
            return _dispatcher.UnregisterListener(listener);
        }

        /// <summary>
        /// 创建一个 TCP 客户端通道并启动连接。通道容量已满或模块已经关闭时返回 null。
        /// 连接结果通过通道事件通知，不在本方法里等待。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。模块只读。</param>
        /// <returns>已开始连接的通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        public INetChannel? ConnectTcp(TcpChannelOptions options)
        {
            if (_isShutdown)
            {
                return null;
            }

            int slot = FindFreeSlot();
            if (slot < 0)
            {
                this.Warning("网络通道容量已满，TCP 通道创建被忽略。");
                return null;
            }

            TcpChannel channel = new TcpChannel(options, _dispatcher, _workers, NextConnectionId());
            if (!channel.Connect())
            {
                channel.Dispose();
                return null;
            }

            _channels[slot] = channel;
            _channelCount++;
            return channel;
        }

        /// <summary>
        /// 创建一个 KCP 客户端通道并启动 UDP 连接。通道容量已满或模块已经关闭时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。模块只读。</param>
        /// <returns>已开始连接的通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        public INetChannel? ConnectKcp(KcpChannelOptions options)
        {
            if (_isShutdown)
            {
                return null;
            }

            int slot = FindFreeSlot();
            if (slot < 0)
            {
                this.Warning("网络通道容量已满，KCP 通道创建被忽略。");
                return null;
            }

            KcpChannel channel = new KcpChannel(options, _dispatcher, _workers, NextConnectionId());
            if (!channel.Connect())
            {
                channel.Dispose();
                return null;
            }

            _channels[slot] = channel;
            _channelCount++;
            return channel;
        }

        /// <summary>
        /// 创建一个 HTTP 通道，创建后即可发送。没有安装传输时使用默认 BCL 传输，并在模块关闭时释放它。
        /// 通道容量已满或模块已经关闭时返回 null。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。模块只读。</param>
        /// <returns>可发送的 HTTP 通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        public INetChannel? OpenHttp(HttpChannelOptions options)
        {
            if (_isShutdown)
            {
                return null;
            }

            int slot = FindFreeSlot();
            if (slot < 0)
            {
                this.Warning("网络通道容量已满，HTTP 通道创建被忽略。");
                return null;
            }

            IHttpTransport transport = EnsureHttpTransport();
            HttpChannel channel = new HttpChannel(options, transport, _dispatcher, NextConnectionId());
            _channels[slot] = channel;
            _channelCount++;
            return channel;
        }

        /// <summary>
        /// 创建一个 WebSocket 客户端通道并启动握手。通道容量已满或模块已经关闭时返回 null。
        /// 握手结果通过通道事件通知，不在本方法里等待。
        /// </summary>
        /// <param name="options">通道配置，不得为 null。模块只读。</param>
        /// <returns>已开始握手的通道；没有空槽位时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        public INetChannel? ConnectWebSocket(WebSocketChannelOptions options)
        {
            if (_isShutdown)
            {
                return null;
            }

            int slot = FindFreeSlot();
            if (slot < 0)
            {
                this.Warning("网络通道容量已满，WebSocket 通道创建被忽略。");
                return null;
            }

            WebSocketChannel channel = new WebSocketChannel(options, _dispatcher, _workers, NextConnectionId());
            if (!channel.Connect())
            {
                channel.Dispose();
                return null;
            }

            _channels[slot] = channel;
            _channelCount++;
            return channel;
        }

        /// <summary>
        /// 关闭并释放一个通道，立即从模块里移除。通道不属于本模块或已经移除时返回 false。
        /// </summary>
        /// <param name="channel">要关闭的通道，不得为 null。本方法接管关闭和释放。</param>
        /// <returns>找到并移除时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="channel"/> 为 null。</exception>
        public bool CloseChannel(INetChannel channel)
        {
            if (channel == null)
            {
                throw new ArgumentNullException(nameof(channel));
            }

            for (int i = 0; i < _channels.Length; i++)
            {
                if (!ReferenceEquals(_channels[i], channel))
                {
                    continue;
                }

                _channels[i] = null;
                _channelCount--;
                try
                {
                    channel.Close();
                    channel.Dispose();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// 安装宿主自己的 HTTP 传输，供之后创建的 HTTP 通道使用。服务不释放安装进来的传输；
        /// 如果当前用的是模块创建的默认传输，会先释放它。模块关闭后调用抛异常。
        /// </summary>
        /// <param name="transport">HTTP 传输，不得为 null。调用方保留所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="transport"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">模块已经关闭。</exception>
        public void InstallHttpTransport(IHttpTransport transport)
        {
            if (transport == null)
            {
                throw new ArgumentNullException(nameof(transport));
            }

            if (_isShutdown)
            {
                throw new InvalidOperationException("网络模块已经关闭，不能再安装 HTTP 传输。");
            }

            ReleaseOwnedHttpTransport();
            _httpTransport = transport;
        }

        /// <summary>拷贝一份网络分发器诊断快照。主拍调用，不分配。</summary>
        /// <returns>调用当下的计数。</returns>
        public NetStats CopyStats()
        {
            return _dispatcher.CopyStats();
        }

        /// <summary>
        /// 每拍排空消息和通道事件，刷出开启了批量的通道，然后回收已经进入 Closed 的通道。
        /// 热路径，派发正常时零分配。模块关闭后直接返回。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量秒数，网络派发不使用。</param>
        public void OnTick(double deltaSeconds)
        {
            if (_isShutdown)
            {
                return;
            }

            _dispatcher.Drain(_maxMessagesPerTick, _maxEventsPerTick);
            FlushChannels();
            ReapClosedChannels();
        }

        /// <summary>
        /// 让每个通道把批量缓冲刷成一个帧。放在派发之后，业务处理器本拍发出的消息
        /// 能在同一拍进入发送队列，最多只多等一个主拍。没有开启批量时每个通道都是空操作。
        /// </summary>
        private void FlushChannels()
        {
            for (int i = 0; i < _channels.Length; i++)
            {
                INetChannel? channel = _channels[i];
                if (channel == null)
                {
                    continue;
                }

                try
                {
                    channel.Flush();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }
            }
        }

        /// <summary>
        /// 关闭模块：关闭并释放所有通道、清空并释放分发器、释放模块自己创建的默认 HTTP 传输。
        /// 由组合根在停止 Tick 和工作线程之后调用一次；重复调用是空操作。
        /// 宿主安装的 HTTP 传输不在这里释放。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            for (int i = 0; i < _channels.Length; i++)
            {
                INetChannel? channel = _channels[i];
                _channels[i] = null;
                if (channel != null)
                {
                    try
                    {
                        channel.Close();
                        channel.Dispose();
                    }
                    catch (Exception exception)
                    {
                        this.Error(exception);
                    }
                }
            }

            _channelCount = 0;
            _dispatcher.Clear();
            _dispatcher.Dispose();
            ReleaseOwnedHttpTransport();
            _httpTransport = null;
        }

        /// <summary>找一个空槽位；没有空位返回 -1。</summary>
        /// <returns>槽位下标，或 -1。</returns>
        private int FindFreeSlot()
        {
            for (int i = 0; i < _channels.Length; i++)
            {
                if (_channels[i] == null)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>分配下一个通道编号。只在主拍调用，不需要原子操作。</summary>
        /// <returns>新的通道编号。</returns>
        private int NextConnectionId()
        {
            int id = _nextConnectionId;
            _nextConnectionId = id == int.MaxValue ? 1 : id + 1;
            return id;
        }

        /// <summary>
        /// 取当前 HTTP 传输；没有时创建默认 BCL 传输并标记为模块所有。
        /// 默认传输在第一次创建 HTTP 通道时才构造，属于冷路径。
        /// </summary>
        /// <returns>可用的 HTTP 传输，不为 null。</returns>
        private IHttpTransport EnsureHttpTransport()
        {
            if (_httpTransport == null)
            {
                _httpTransport = new BclHttpTransport();
                _ownsHttpTransport = true;
            }

            return _httpTransport;
        }

        /// <summary>释放模块自己创建的默认 HTTP 传输；宿主安装的传输不动。</summary>
        private void ReleaseOwnedHttpTransport()
        {
            if (!_ownsHttpTransport)
            {
                return;
            }

            _ownsHttpTransport = false;
            if (_httpTransport is IDisposable disposable)
            {
                try
                {
                    disposable.Dispose();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }
            }
        }

        /// <summary>回收已经进入 Closed 的通道，释放 Socket、线程、KCP 会话和缓冲。</summary>
        private void ReapClosedChannels()
        {
            for (int i = 0; i < _channels.Length; i++)
            {
                INetChannel? channel = _channels[i];
                if (channel == null || channel.State != NetChannelState.Closed)
                {
                    continue;
                }

                _channels[i] = null;
                _channelCount--;
                try
                {
                    channel.Dispose();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }
            }
        }
    }
}
