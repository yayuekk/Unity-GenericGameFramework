using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Net;
using GameFramework.Runtime.Tick;

namespace GameFramework.Runtime.Net
{
    /// <summary>
    /// RPC 模块，位于 Runtime。把 Core.Net 的 <see cref="RpcClient"/>、<see cref="RpcServer"/> 和
    /// 共享的 <see cref="RpcMethodRegistry"/> 组装成一个网络模块的伴生模块：启动期在
    /// <see cref="INetService"/> 上占用一个协议号，把分配到各连接上的 RPC 帧按连接号转给对应客户端或服务器，
    /// 每拍在消息派发之后推进本地超时并回收已经关闭通道的客户端。
    /// <para>
    /// 层：Runtime 只做组装和生命周期，不复制 RPC 信封、调用状态机或超时算法。
    /// 客户端由本模块创建并持有，关闭时统一释放；通道仍由 <see cref="INetService"/> 持有。
    /// </para>
    /// <para>
    /// 寿命与分配：客户端槽位、客户端字典、方法注册表、服务器处理器表和服务器连接表在构造时一次分配，
    /// 属于启动期长生命；创建客户端和服务器连接属于冷路径；<see cref="OnTick"/> 的转发和超时推进
    /// 正常路径零分配。
    /// </para>
    /// <para>
    /// 线程：构造、创建和关闭客户端、<see cref="OnTick"/>、<see cref="Shutdown"/> 只在主拍调用，没有锁；
    /// <see cref="OnNetMessage"/> 也只在主拍被 <see cref="NetDispatcher"/> 回调。服务器状态机可以由
    /// 服务器会话线程独立调用，不经过本模块的 Tick。
    /// </para>
    /// </summary>
    public sealed class RpcModule : IRpcService, ITickable, INetMessageHandler
    {
        /// <summary>默认同时存在的 RPC 客户端数量。</summary>
        public const int DefaultClientCapacity = 16;

        /// <summary>默认每个客户端的调用槽位数。</summary>
        public const int DefaultClientCallCapacity = RpcProtocol.DefaultClientCallCapacity;

        /// <summary>默认服务器连接数上限。</summary>
        public const int DefaultServerConnectionCapacity = RpcProtocol.DefaultServerConnectionCapacity;

        /// <summary>默认每条服务器连接的调用槽位数。</summary>
        public const int DefaultServerCallCapacity = RpcProtocol.DefaultServerCallCapacity;

        /// <summary>默认服务器方法处理器数量上限。</summary>
        public const int DefaultHandlerCapacity = RpcProtocol.DefaultHandlerCapacity;

        /// <summary>默认方法注册表容量。</summary>
        public const int DefaultMethodCapacity = RpcMethodRegistry.DefaultCapacity;

        /// <summary>承载本模块帧的网络服务。由组合根创建并持有，本模块不释放。</summary>
        private readonly INetService _net;

        /// <summary>客户端和服务器共用的方法注册表。</summary>
        private readonly RpcMethodRegistry _methods;

        /// <summary>服务器状态机，处理服务器侧连接和调用。</summary>
        private readonly RpcServer _server;

        /// <summary>RPC 客户端槽位，按创建顺序保存；关闭后置 null 留空洞供下次复用。</summary>
        private readonly RpcClient?[] _clients;

        /// <summary>连接编号到客户端的映射，和 <see cref="_clients"/> 同步维护。</summary>
        private readonly Dictionary<int, RpcClient> _clientsByConnection;

        /// <summary>创建客户端时使用的默认配置；客户端只读取，不保存引用。</summary>
        private readonly RpcClientOptions _defaultClientOptions;

        /// <summary>当前客户端数量，不含已经回收的槽位。</summary>
        private int _clientCount;

        /// <summary>已经回收的客户端留下的累计发送帧数，供诊断快照与在册客户端相加。</summary>
        private long _retiredSentFrames;

        /// <summary>已经回收的客户端留下的累计接收帧数。</summary>
        private long _retiredReceivedFrames;

        /// <summary>已经回收的客户端留下的累计非法帧数。</summary>
        private long _retiredMalformedFrames;

        /// <summary>已经回收的客户端留下的累计丢弃帧数。</summary>
        private long _retiredDroppedFrames;

        /// <summary>已经回收的客户端留下的累计结束调用数。</summary>
        private long _retiredCompletedCalls;

        /// <summary>已经回收的客户端留下的累计超时调用数。</summary>
        private long _retiredTimedOutCalls;

        /// <summary>是否已经关闭。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建 RPC 模块并占用 RPC 协议号。构造属于启动期分配，一次分配客户端槽位、方法注册表、
        /// 服务器处理器表和连接表；不创建任何客户端。
        /// </summary>
        /// <param name="net">承载 RPC 帧的网络服务，不得为 null。由组合根持有，本模块不释放。</param>
        /// <param name="clientCapacity">同时存在的客户端上限，必须大于 0。</param>
        /// <param name="clientCallCapacity">每个客户端的调用槽位数，必须大于 0。</param>
        /// <param name="defaultTimeoutSeconds">客户端默认超时秒数，必须大于等于 0；0 表示不在本地计时。</param>
        /// <param name="methodCapacity">可登记的方法数量上限，必须大于 0。</param>
        /// <param name="handlerCapacity">服务器方法处理器数量上限，必须大于 0。</param>
        /// <param name="serverConnectionCapacity">服务器连接数上限，必须大于 0。</param>
        /// <param name="serverCallCapacity">每条服务器连接的调用槽位数，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="net"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0，或默认超时为负数、NaN、无穷大。</exception>
        /// <exception cref="InvalidOperationException">RPC 协议号已经被别的处理器占用。</exception>
        public RpcModule(
            INetService net,
            int clientCapacity = DefaultClientCapacity,
            int clientCallCapacity = DefaultClientCallCapacity,
            double defaultTimeoutSeconds = RpcProtocol.DefaultTimeoutSeconds,
            int methodCapacity = DefaultMethodCapacity,
            int handlerCapacity = DefaultHandlerCapacity,
            int serverConnectionCapacity = DefaultServerConnectionCapacity,
            int serverCallCapacity = DefaultServerCallCapacity)
        {
            if (net == null)
            {
                throw new ArgumentNullException(nameof(net));
            }

            if (clientCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(clientCapacity), "RPC 客户端容量必须大于 0。");
            }

            if (clientCallCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(clientCallCapacity), "RPC 客户端调用容量必须大于 0。");
            }

            if (double.IsNaN(defaultTimeoutSeconds) || double.IsInfinity(defaultTimeoutSeconds) || defaultTimeoutSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(defaultTimeoutSeconds), "RPC 默认超时必须是非负数。");
            }

            _net = net;
            _methods = new RpcMethodRegistry(methodCapacity);
            _server = new RpcServer(_methods, handlerCapacity, serverConnectionCapacity, serverCallCapacity);
            _clients = new RpcClient[clientCapacity];
            _clientsByConnection = new Dictionary<int, RpcClient>(clientCapacity);
            _defaultClientOptions = new RpcClientOptions
            {
                CallCapacity = clientCallCapacity,
                DefaultTimeoutSeconds = defaultTimeoutSeconds,
            };

            if (!_net.RegisterHandler(RpcProtocol.MessageId, this))
            {
                _server.Dispose();
                throw new InvalidOperationException(
                    "RPC 协议号 " + RpcProtocol.MessageId + " 已经被别的处理器占用，RPC 模块无法启动。");
            }
        }

        /// <summary>同时存在的 RPC 客户端上限，构造时确定。</summary>
        public int ClientCapacity
        {
            get { return _clients.Length; }
        }

        /// <summary>当前仍然存在的 RPC 客户端数量。</summary>
        public int ClientCount
        {
            get { return _clientCount; }
        }

        /// <summary>是否已经关闭。关闭后创建客户端返回 null，Tick 变成空操作。</summary>
        public bool IsShutdown
        {
            get { return _isShutdown; }
        }

        /// <summary>客户端和服务器共用的方法注册表，本模块持有。</summary>
        public RpcMethodRegistry Methods
        {
            get { return _methods; }
        }

        /// <summary>服务器状态机，本模块持有；服务器宿主用它登记连接和派发帧。</summary>
        public RpcServer Server
        {
            get { return _server; }
        }

        /// <summary>
        /// 按 gRPC 风格路径登记一个方法。冷路径，允许分配；重复登记返回原编号。
        /// 只在启动期调用。
        /// </summary>
        /// <param name="path">方法路径，形如 <c>/package.Service/Method</c>。</param>
        /// <returns>路径对应的稳定方法编号。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        /// <exception cref="ArgumentException">路径格式非法。</exception>
        /// <exception cref="InvalidOperationException">方法容量已满或路径哈希冲突。</exception>
        public RpcMethodId RegisterMethod(string path)
        {
            return _methods.Register(path);
        }

        /// <summary>按路径查询已经登记的方法编号。冷路径，不分配。</summary>
        /// <param name="path">方法路径，不得为 null。</param>
        /// <param name="method">找到时写入编号，否则写入无效编号。</param>
        /// <returns>路径已经登记时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        public bool TryGetMethod(string path, out RpcMethodId method)
        {
            return _methods.TryGetMethodId(path, out method);
        }

        /// <summary>
        /// 为一条网络通道创建 RPC 客户端。客户端不拥有通道；通道容量满、连接重复或模块已关闭时返回 null。
        /// </summary>
        /// <param name="channel">承载 RPC 帧的通道，不得为 null。调用方保留所有权。</param>
        /// <param name="options">客户端配置，可为 null；null 时使用模块默认配置。</param>
        /// <returns>新客户端；没有空槽位或连接重复时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="channel"/> 为 null。</exception>
        public RpcClient? CreateClient(INetChannel channel, RpcClientOptions? options = null)
        {
            if (channel == null)
            {
                throw new ArgumentNullException(nameof(channel));
            }

            if (_isShutdown)
            {
                return null;
            }

            if (_clientsByConnection.ContainsKey(channel.ConnectionId))
            {
                this.Warning("该网络连接已经有 RPC 客户端，重复创建被忽略。");
                return null;
            }

            int slot = FindFreeClientSlot();
            if (slot < 0)
            {
                this.Warning("RPC 客户端容量已满，创建被忽略。");
                return null;
            }

            RpcClient client = new RpcClient(channel, _methods, options ?? _defaultClientOptions);
            _clients[slot] = client;
            _clientsByConnection.Add(client.ConnectionId, client);
            _clientCount++;
            return client;
        }

        /// <summary>
        /// 关闭并移除一个 RPC 客户端，不关闭它绑定的通道。模块已经回收或客户端不属于本模块时返回 false。
        /// </summary>
        /// <param name="client">要关闭的客户端，不得为 null。</param>
        /// <returns>找到并移除时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="client"/> 为 null。</exception>
        public bool CloseClient(RpcClient client)
        {
            if (client == null)
            {
                throw new ArgumentNullException(nameof(client));
            }

            for (int i = 0; i < _clients.Length; i++)
            {
                if (!ReferenceEquals(_clients[i], client))
                {
                    continue;
                }

                RemoveClientAt(i);
                return true;
            }

            return false;
        }

        /// <summary>
        /// 按通道连接编号查找客户端。主拍调用，不分配；找不到时返回 null。
        /// </summary>
        /// <param name="connectionId">通道实例编号。</param>
        /// <returns>对应的客户端，或 null。</returns>
        public RpcClient? FindClient(int connectionId)
        {
            return _clientsByConnection.TryGetValue(connectionId, out RpcClient? client) ? client : null;
        }

        /// <summary>
        /// 为服务器方法注册处理器。冷路径，不分配；方法未登记、重复注册或表满时返回 false。
        /// </summary>
        /// <param name="method">方法编号。</param>
        /// <param name="handler">业务处理器，不得为 null。模块不持有所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        public bool RegisterHandler(RpcMethodId method, IRpcMethodHandler handler)
        {
            return _server.RegisterHandler(method, handler);
        }

        /// <summary>注销一个服务器方法处理器。冷路径，不分配。</summary>
        /// <param name="method">方法编号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        public bool UnregisterHandler(RpcMethodId method)
        {
            return _server.UnregisterHandler(method);
        }

        /// <summary>
        /// 接收网络分发器派发的 RPC 帧。由 <see cref="NetDispatcher"/> 在主拍回调；按连接号转给客户端，
        /// 没有对应客户端时尝试交给服务器状态机。协议号不匹配时直接返回。
        /// </summary>
        /// <param name="message">网络消息视图，只在本次回调期间有效。</param>
        public void OnNetMessage(in NetMessageView message)
        {
            if (message.MessageId != RpcProtocol.MessageId)
            {
                return;
            }

            if (_clientsByConnection.TryGetValue(message.ConnectionId, out RpcClient? client))
            {
                client.HandleFrame(message.Body);
                return;
            }

            _server.OnFrameReceived(message.ConnectionId, message.Body);
        }

        /// <summary>
        /// 每拍推进客户端和服务器超时，并回收通道已经关闭的客户端。由组合根在消息派发之后调用。
        /// 热路径，正常路径零分配；关闭后直接返回。
        /// </summary>
        /// <param name="deltaSeconds">本拍经过的秒数。</param>
        public void OnTick(double deltaSeconds)
        {
            if (_isShutdown)
            {
                return;
            }

            for (int i = 0; i < _clients.Length; i++)
            {
                RpcClient? client = _clients[i];
                if (client == null)
                {
                    continue;
                }

                if (client.IsDisposed || client.ChannelState == NetChannelState.Closed)
                {
                    if (!client.IsDisposed)
                    {
                        client.AbortCalls(RpcStatus.Unavailable, "网络通道已关闭，RPC 调用中断。");
                    }

                    RemoveClientAt(i);
                    continue;
                }

                client.Tick(deltaSeconds);
            }

            _server.Tick(deltaSeconds);
        }

        /// <summary>
        /// 拷贝一份 RPC 诊断快照，汇总所有客户端和服务器状态机。主拍调用，不分配。
        /// </summary>
        /// <returns>调用当下的计数。</returns>
        public RpcStats CopyStats()
        {
            long sentFrames = _retiredSentFrames;
            long receivedFrames = _retiredReceivedFrames;
            long malformedFrames = _retiredMalformedFrames;
            long droppedFrames = _retiredDroppedFrames;
            long completedCalls = _retiredCompletedCalls;
            long timedOutCalls = _retiredTimedOutCalls;
            int activeCalls = 0;

            for (int i = 0; i < _clients.Length; i++)
            {
                RpcClient? client = _clients[i];
                if (client == null)
                {
                    continue;
                }

                RpcStats stats = client.CopyStats();
                sentFrames += stats.SentFrames;
                receivedFrames += stats.ReceivedFrames;
                malformedFrames += stats.MalformedFrames;
                droppedFrames += stats.DroppedFrames;
                completedCalls += stats.CompletedCalls;
                timedOutCalls += stats.TimedOutCalls;
                activeCalls += stats.ActiveCalls;
            }

            RpcStats serverStats = _server.CopyStats();
            sentFrames += serverStats.SentFrames;
            receivedFrames += serverStats.ReceivedFrames;
            malformedFrames += serverStats.MalformedFrames;
            droppedFrames += serverStats.DroppedFrames;
            completedCalls += serverStats.CompletedCalls;
            timedOutCalls += serverStats.TimedOutCalls;
            activeCalls += serverStats.ActiveCalls;

            return new RpcStats(
                sentFrames,
                receivedFrames,
                malformedFrames,
                droppedFrames,
                activeCalls,
                completedCalls,
                timedOutCalls);
        }

        /// <summary>
        /// 关闭模块：释放全部客户端、注销 RPC 协议号、释放服务器状态机。由组合根在停止 Tick 之后、
        /// 关闭网络模块之前调用；重复调用是空操作。客户端绑定的通道由网络模块自己关闭。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            _net.UnregisterHandler(RpcProtocol.MessageId);

            for (int i = 0; i < _clients.Length; i++)
            {
                RemoveClientAt(i);
            }

            _clientsByConnection.Clear();
            _clientCount = 0;
            _server.Dispose();
        }

        /// <summary>找一个空闲客户端槽位；没有空位返回 -1。</summary>
        /// <returns>槽位下标，或 -1。</returns>
        private int FindFreeClientSlot()
        {
            for (int i = 0; i < _clients.Length; i++)
            {
                if (_clients[i] == null)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// 释放指定槽位的客户端并从映射里移除：先结束它上面未完成的调用（回调返回 Cancelled），
        /// 再把它的诊断计数并入模块累计，最后释放实例。调用方保证槽位上有客户端。
        /// </summary>
        /// <param name="slot">槽位下标。</param>
        private void RemoveClientAt(int slot)
        {
            RpcClient? client = _clients[slot];
            if (client == null)
            {
                return;
            }

            _clients[slot] = null;
            _clientsByConnection.Remove(client.ConnectionId);
            _clientCount--;

            try
            {
                client.AbortCalls(RpcStatus.Cancelled, "RPC 客户端已经关闭，调用被取消。");
                RpcStats stats = client.CopyStats();
                _retiredSentFrames += stats.SentFrames;
                _retiredReceivedFrames += stats.ReceivedFrames;
                _retiredMalformedFrames += stats.MalformedFrames;
                _retiredDroppedFrames += stats.DroppedFrames;
                _retiredCompletedCalls += stats.CompletedCalls;
                _retiredTimedOutCalls += stats.TimedOutCalls;
                client.Dispose();
            }
            catch (Exception exception)
            {
                this.Error(exception);
            }
        }
    }
}
