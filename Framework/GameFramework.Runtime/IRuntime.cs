using GameFramework.Runtime.Async;
using GameFramework.Runtime.Diagnostics;
using GameFramework.Runtime.Event;
using GameFramework.Runtime.Host;
using GameFramework.Runtime.Net;
using GameFramework.Runtime.Pool;
using GameFramework.Runtime.Save;
using GameFramework.Runtime.Tag;
using GameFramework.Runtime.Time;

namespace GameFramework.Runtime
{
    /// <summary>
    /// Runtime 组合根契约，位于 Runtime。启动流程创建一份实现，构造时把模块装入
    /// <see cref="TimeService"/>、<see cref="DiagnosticsService"/>、<see cref="PoolService"/>、
    /// <see cref="AsyncService"/>、<see cref="EventService"/>、<see cref="TagService"/>、
    /// <see cref="NetService"/>、<see cref="RpcService"/> 和 <see cref="SaveService"/>；之后所有层直接使用这九个静态类，
    /// 取到的是同一份服务，不再各自 <c>new</c> 模块。
    /// <para>
    /// 层：只有 Runtime 的组合根实现本接口。Core 原语、Unity 层、XLua 层和服务端都不实现它。
    /// </para>
    /// <para>
    /// 寿命：由宿主在启动期创建并持有，退出时先停 Tick、再调用 <see cref="GameRuntime.Shutdown"/>，
    /// 最后由创建者释放。静态类不接管所有权。
    /// </para>
    /// <para>
    /// 线程：只允许主拍创建、驱动和释放，内部不加锁。
    /// </para>
    /// </summary>
    public interface IRuntime
    {
        /// <summary>
        /// 宿主端口集合：主线程判断与投递、暂停/焦点/退出状态、持久化与临时路径。
        /// 组合根启动期注入一次，之后只读；没有注入时是 Runtime 的单线程默认组合。
        /// </summary>
        IRuntimeHost Host { get; }

        /// <summary>时间服务：整分、整点、整天事件和固定间隔计时器。实例由组合根持有，只读。</summary>
        ITimeService Time { get; }

        /// <summary>性能服务：压力等级、预算系数和历史统计。实例由组合根持有，只读。</summary>
        IDiagnosticsService Diagnostics { get; }

        /// <summary>异步服务：延迟、下一拍、组合等待和取消作用域。实例由组合根持有，只读。</summary>
        IAsyncService Async { get; }

        /// <summary>
        /// 对象池服务：取还对象、注册池、预热、查询信息和销毁池。实例由组合根持有，只读。
        /// 与静态类 <see cref="PoolService"/> 转发的是同一份实例。
        /// </summary>
        IPoolService Pool { get; }

        /// <summary>
        /// 事件服务：订阅、瞬发、权重队列、延迟、条件和 owner 失效自动移除。实例由组合根持有，只读。
        /// 与静态类 <see cref="EventService"/> 转发的是同一份实例。
        /// </summary>
        IEventService Event { get; }

        /// <summary>
        /// 标签服务：点分标签名注册、字符串到句柄查询、名字和父子关系读取。实例由组合根持有，只读。
        /// 与静态类 <see cref="TagService"/> 转发的是同一份实例。标签模块不做每拍工作。
        /// </summary>
        ITagService Tag { get; }

        /// <summary>
        /// 存档服务：槽位读写、分节编解码器登记、槽位列表和停后台前的刷盘。实例由组合根持有，只读；
        /// 与静态类 <see cref="SaveService"/> 转发的是同一份实例。存档模块不做每拍工作。
        /// </summary>
        ISaveService Save { get; }

        /// <summary>
        /// 网络服务：协议号注册、TCP/KCP/HTTP 通道创建和分发器诊断。实例由组合根持有，只读。
        /// 与静态类 <see cref="NetService"/> 转发的是同一份实例；消息在主拍派发。
        /// </summary>
        INetService Net { get; }

        /// <summary>
        /// RPC 服务：gRPC 风格方法登记、按通道创建 RPC 客户端、服务器处理器注册和诊断。
        /// 实例由组合根持有，只读；与静态类 <see cref="RpcService"/> 转发的是同一份实例。
        /// RPC 帧复用 <see cref="GameFramework.Net.NetProtocol.RpcMessageId"/>，和原始消息通信并存。
        /// </summary>
        IRpcService Rpc { get; }

        /// <summary>
        /// 推进一拍，增量读自宿主时钟。由宿主的每一拍调用；业务不调用，也不通过门面转发。
        /// </summary>
        void Tick();

        /// <summary>
        /// 用调用方给出的增量推进一拍，UTC 仍读自宿主时钟。Unity 宿主每帧传
        /// <c>UnityEngine.Time.deltaTime</c>，暂停时传 0。
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数。负数、NaN 和无穷大按 0 处理。</param>
        void Tick(double deltaSeconds);

        /// <summary>
        /// 拷贝工作线程池和任务图的诊断快照。主拍调用，不分配。
        /// 业务提交作业不走这里，仍用 <see cref="AsyncService"/>。
        /// </summary>
        /// <returns>调用当下的计数。队列长度是估算。</returns>
        ThreadingStats CopyThreadingStats();

        /// <summary>
        /// 拷贝工作线程的等待分布和执行分布。主拍调用，不分配。
        /// 数组由调用方准备，长度至少 <see cref="GameFramework.Threading.WorkerPool.TimingBucketCount"/>。
        /// </summary>
        /// <param name="waitBuckets">等待次数。调用方持有，本方法只写入。</param>
        /// <param name="executeBuckets">执行次数。调用方持有，本方法只写入。</param>
        void CopyThreadingTiming(int[] waitBuckets, int[] executeBuckets);
    }
}
