using GameFramework.Net;

namespace GameFramework.Runtime.Net
{
    /// <summary>
    /// 对上层暴露的 RPC 服务，位于 Runtime。Unity、XLua、Lua 和服务器通过静态类 <see cref="RpcService"/>
    /// 登记方法路径、为每条网络通道创建 <see cref="RpcClient"/>、注册服务器处理器和读取诊断，
    /// 不直接创建 Core.Net 的 RPC 状态机，也不接触 RPC 信封。
    /// <para>
    /// 实现由 Runtime 组合根在启动期创建并持有。本接口不暴露 Tick、Shutdown 和服务器连接登记；
    /// 每拍推进超时由组合根驱动，服务器连接由服务器宿主通过 <see cref="Server"/> 自己登记。
    /// </para>
    /// <para>
    /// 线程：创建和关闭客户端、登记方法、注册处理器只在主拍调用，没有锁；
    /// <see cref="RpcClient.SendRequest"/> 和 <see cref="RpcClient.SendStream"/> 在客户端状态机上，
    /// 也只能主拍调用。服务器端的 <see cref="RpcServer"/> 方法由服务器会话线程调用。
    /// </para>
    /// </summary>
    public interface IRpcService
    {
        /// <summary>
        /// 方法注册表。客户端和服务器共用同一份，启动期用 <c>/package.Service/Method</c> 路径登记一次；
        /// 上层也可以直接用 <see cref="RpcMethodRegistry"/> 的查询成员。
        /// </summary>
        RpcMethodRegistry Methods { get; }

        /// <summary>同时存在的 RPC 客户端上限，由组合根在启动期确定，不扩容。</summary>
        int ClientCapacity { get; }

        /// <summary>当前仍然存在的 RPC 客户端数量，包含通道已经关闭但还没回收的客户端。</summary>
        int ClientCount { get; }

        /// <summary>
        /// 服务器状态机。服务器宿主用它在会话接受时登记连接、在收到帧时派发；
        /// 客户端业务不使用。实例由模块持有，调用方不得释放。
        /// </summary>
        RpcServer Server { get; }

        /// <summary>
        /// 按 gRPC 风格路径登记一个方法，返回稳定编号。冷路径，允许分配；重复登记返回原编号。
        /// 客户端和服务器要各自登记同一路径才能互通。
        /// </summary>
        /// <param name="path">方法路径，形如 <c>/package.Service/Method</c>。</param>
        /// <returns>路径对应的稳定方法编号。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        /// <exception cref="System.ArgumentException">路径格式非法。</exception>
        /// <exception cref="System.InvalidOperationException">方法容量已满或路径哈希冲突。</exception>
        RpcMethodId RegisterMethod(string path);

        /// <summary>
        /// 按路径查询已经登记的方法编号。冷路径，不分配。
        /// </summary>
        /// <param name="path">方法路径，不得为 null。</param>
        /// <param name="method">找到时写入编号，否则写入无效编号。</param>
        /// <returns>路径已经登记时返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        bool TryGetMethod(string path, out RpcMethodId method);

        /// <summary>
        /// 为一条已经创建的网络通道创建 RPC 客户端。客户端不拥有通道，关闭通道仍由
        /// <see cref="INetService.CloseChannel"/> 负责。通道容量满、同一连接已有客户端或模块已关闭时返回 null。
        /// </summary>
        /// <param name="channel">承载 RPC 帧的通道，不得为 null。调用方保留所有权。</param>
        /// <param name="options">客户端配置，可为 null；null 时使用模块默认的调用容量和超时。</param>
        /// <returns>新客户端；没有空槽位或连接重复时返回 null。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="channel"/> 为 null。</exception>
        RpcClient? CreateClient(INetChannel channel, RpcClientOptions? options = null);

        /// <summary>
        /// 关闭并移除一个 RPC 客户端。客户端不关闭通道；通道进入 Closed 后模块也会自动回收客户端。
        /// </summary>
        /// <param name="client">要关闭的客户端，不得为 null。本方法接管释放。</param>
        /// <returns>找到并移除时返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="client"/> 为 null。</exception>
        bool CloseClient(RpcClient client);

        /// <summary>
        /// 按通道连接编号查找客户端。主拍调用，不分配；找不到时返回 null。
        /// </summary>
        /// <param name="connectionId">通道实例编号。</param>
        /// <returns>对应的客户端，或 null。</returns>
        RpcClient? FindClient(int connectionId);

        /// <summary>
        /// 为服务器方法注册处理器。冷路径，不分配；方法未登记、重复注册或表满时返回 false。
        /// </summary>
        /// <param name="method">方法编号。</param>
        /// <param name="handler">业务处理器，不得为 null。模块不持有所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        bool RegisterHandler(RpcMethodId method, IRpcMethodHandler handler);

        /// <summary>注销一个服务器方法处理器。冷路径，不分配。</summary>
        /// <param name="method">方法编号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        bool UnregisterHandler(RpcMethodId method);

        /// <summary>
        /// 拷贝一份 RPC 诊断快照，汇总所有客户端和服务器状态机。主拍调用，不分配。
        /// </summary>
        /// <returns>调用当下的计数。</returns>
        RpcStats CopyStats();
    }
}
