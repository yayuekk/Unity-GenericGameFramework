using System;
using GameFramework.Net;

namespace GameFramework.Runtime.Net
{
    /// <summary>
    /// RPC 模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器通过本类型登记方法路径、
    /// 为网络通道创建 RPC 客户端、注册服务器处理器和读取诊断，不持有 <see cref="RpcModule"/>，
    /// 也不直接创建 Core.Net 的 RPC 状态机。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入；
    /// 每拍由组合根在消息派发之后调用模块的 <c>OnTick</c>，本类型不驱动 RPC，也不暴露 Tick。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，
    /// 不释放模块。所有成员只做一次转发，登记方法和创建客户端是冷路径。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁；服务器宿主的会话线程直接调用 <see cref="Server"/> 的状态机。</para>
    /// </summary>
    public static class RpcService
    {
        /// <summary>已装入的 RPC 服务。为 null 表示组合根还没初始化。</summary>
        private static IRpcService? _service;

        /// <summary>是否已装入 RPC 服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>客户端和服务器共用的方法注册表。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static RpcMethodRegistry Methods
        {
            get { return CurrentOrThrow.Methods; }
        }

        /// <summary>同时存在的 RPC 客户端上限，由组合根在启动期确定。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int ClientCapacity
        {
            get { return CurrentOrThrow.ClientCapacity; }
        }

        /// <summary>当前仍然存在的 RPC 客户端数量。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int ClientCount
        {
            get { return CurrentOrThrow.ClientCount; }
        }

        /// <summary>服务器状态机。服务器宿主用它登记连接和派发帧；客户端业务不使用。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static RpcServer Server
        {
            get { return CurrentOrThrow.Server; }
        }

        /// <summary>按 gRPC 风格路径登记一个方法并返回稳定编号。冷路径，允许分配。</summary>
        /// <param name="path">方法路径，形如 <c>/package.Service/Method</c>。</param>
        /// <returns>路径对应的稳定方法编号。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        /// <exception cref="ArgumentException">路径格式非法。</exception>
        /// <exception cref="InvalidOperationException">组合根还没初始化，或方法容量已满、路径哈希冲突。</exception>
        public static RpcMethodId RegisterMethod(string path)
        {
            return CurrentOrThrow.RegisterMethod(path);
        }

        /// <summary>按路径查询已经登记的方法编号。冷路径，不分配。</summary>
        /// <param name="path">方法路径，不得为 null。</param>
        /// <param name="method">找到时写入编号，否则写入无效编号。</param>
        /// <returns>路径已经登记时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool TryGetMethod(string path, out RpcMethodId method)
        {
            return CurrentOrThrow.TryGetMethod(path, out method);
        }

        /// <summary>为一条网络通道创建 RPC 客户端。客户端不拥有通道。</summary>
        /// <param name="channel">承载 RPC 帧的通道，不得为 null。</param>
        /// <param name="options">客户端配置，可为 null；null 时使用模块默认配置。</param>
        /// <returns>新客户端；没有空槽位、连接重复或模块已关闭时返回 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="channel"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static RpcClient? CreateClient(INetChannel channel, RpcClientOptions? options = null)
        {
            return CurrentOrThrow.CreateClient(channel, options);
        }

        /// <summary>关闭并移除一个 RPC 客户端，不关闭它绑定的通道。</summary>
        /// <param name="client">要关闭的客户端，不得为 null。</param>
        /// <returns>找到并移除时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="client"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool CloseClient(RpcClient client)
        {
            return CurrentOrThrow.CloseClient(client);
        }

        /// <summary>按通道连接编号查找客户端。主拍调用，不分配。</summary>
        /// <param name="connectionId">通道实例编号。</param>
        /// <returns>对应的客户端，或 null。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static RpcClient? FindClient(int connectionId)
        {
            return CurrentOrThrow.FindClient(connectionId);
        }

        /// <summary>为服务器方法注册处理器。冷路径，不分配。</summary>
        /// <param name="method">方法编号。</param>
        /// <param name="handler">业务处理器，不得为 null。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool RegisterHandler(RpcMethodId method, IRpcMethodHandler handler)
        {
            return CurrentOrThrow.RegisterHandler(method, handler);
        }

        /// <summary>注销一个服务器方法处理器。冷路径，不分配。</summary>
        /// <param name="method">方法编号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool UnregisterHandler(RpcMethodId method)
        {
            return CurrentOrThrow.UnregisterHandler(method);
        }

        /// <summary>拷贝一份 RPC 诊断快照，汇总所有客户端和服务器。主拍调用，不分配。</summary>
        /// <returns>调用当下的计数。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static RpcStats CopyStats()
        {
            return CurrentOrThrow.CopyStats();
        }

        /// <summary>
        /// 装入 RPC 服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">RPC 服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IRpcService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("RPC 服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下 RPC 服务。只由组合根在停止 Tick、关闭模块之后调用；只清引用，不释放实例。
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
        internal static bool IsCompatible(IRpcService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static IRpcService CurrentOrThrow
        {
            get
            {
                IRpcService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "RPC 服务未初始化：Runtime 组合根先调用 RpcService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
