using System;
using GameFramework.Diagnostics;
using GameFramework.Event;
using GameFramework.Pool;
using GameFramework.Runtime.Async;
using GameFramework.Runtime.Diagnostics;
using GameFramework.Runtime.Event;
using GameFramework.Runtime.Host;
using GameFramework.Runtime.Net;
using GameFramework.Runtime.Pool;
using GameFramework.Runtime.Save;
using GameFramework.Runtime.Tag;
using GameFramework.Runtime.Tick;
using GameFramework.Runtime.Time;
using GameFramework.Threading;
using GameFramework.Time;

namespace GameFramework.Runtime
{
    /// <summary>
    /// Runtime 组合根实现，位于 Runtime。启动期一次创建所有模块并装配：时间模块
    /// （<see cref="TimeModule"/>）、tick 驱动器（<see cref="TickDriver"/>）、性能模块
    /// （<see cref="DiagnosticsModule"/>）、对象池模块（<see cref="PoolModule"/>）、异步模块
    /// （<see cref="AsyncModule"/>）、网络模块（<see cref="NetModule"/>）、RPC 模块（<see cref="RpcModule"/>）、
    /// 事件模块（<see cref="EventModule"/>）、标签模块（<see cref="TagModule"/>）和存档模块（<see cref="SaveModule"/>）。
    /// 时间模块作为驱动器的时钟；性能、对象池、异步、网络、RPC 和事件模块作为接收者注册到驱动器上；
    /// 标签模块和存档模块不做每拍工作。事件模块与标签模块
    /// 共享同一份 <see cref="GameFramework.Tag.TagRegistry"/>，事件主题使用 <c>Event.</c> 前缀的标签。
    /// 构造时分别装入 <see cref="TimeService"/>、<see cref="DiagnosticsService"/>、
    /// <see cref="PoolService"/>、<see cref="AsyncService"/>、<see cref="NetService"/>、<see cref="RpcService"/>、
    /// <see cref="EventService"/>、<see cref="TagService"/> 和 <see cref="SaveService"/>，上层之后直接静态调用；
    /// 同一进程只允许一个组合根。
    /// 同时创建工作线程池、主线程邮筒和任务图，异步模块每拍先排空邮筒再派发完成。
    /// <para>
    /// 层：只做组装和转发，不复制 Core 的计时、边界、压力、对象池和异步派发算法。帧时间来自构造时注入的
    /// <see cref="ITimeSource"/>，或由宿主通过 <see cref="Tick(double)"/> 显式给出。
    /// </para>
    /// <para>
    /// 寿命：由宿主创建并持有。模块、槽位、接收者表、对象池管理结构、网络分发队列和监控器历史缓冲都在构造时一次分配，
    /// 属于启动期长生命。<see cref="Shutdown"/> 只停 Tick、取消全部计时器和异步操作、清空全部对象池缓存、
    /// 关闭全部网络通道并卸下静态接口，不释放模块实例；真正的释放由创建者负责。
    /// </para>
    /// <para>
    /// 线程：只允许主拍创建、驱动和关闭，没有锁。关闭后 <see cref="Tick()"/> 是空操作，
    /// 但已注册的接收者不会被回调。
    /// </para>
    /// </summary>
    public sealed class GameRuntime : IRuntime
    {
        /// <summary>时间模块。由本组合根创建并持有，通过 <see cref="Time"/> 只读暴露。</summary>
        private readonly TimeModule _time;

        /// <summary>每拍驱动器和接收者表。由本组合根创建并持有，与 <see cref="_time"/> 共用同一份时钟。</summary>
        private readonly TickDriver _driver;

        /// <summary>性能模块。由本组合根创建并持有，作为接收者注册在 <see cref="_driver"/> 上。</summary>
        private readonly DiagnosticsModule _diagnostics;

        /// <summary>异步模块。由本组合根创建并持有，作为接收者注册在 <see cref="_driver"/> 上。</summary>
        private readonly AsyncModule _async;

        /// <summary>对象池模块。由本组合根创建并持有，作为接收者注册在 <see cref="_driver"/> 上。</summary>
        private readonly PoolModule _pool;

        /// <summary>事件模块。由本组合根创建并持有，作为接收者注册在 <see cref="_driver"/> 上。</summary>
        private readonly EventModule _event;

        /// <summary>网络模块。由本组合根创建并持有，作为接收者注册在 <see cref="_driver"/> 上。</summary>
        private readonly NetModule _net;

        /// <summary>RPC 模块。由本组合根创建并持有，排在网络模块之后 Tick，作为接收者注册在 <see cref="_driver"/> 上。</summary>
        private readonly RpcModule _rpc;

        /// <summary>标签模块。由本组合根创建并持有；不做每拍工作，因此不注册到 <see cref="_driver"/>。</summary>
        private readonly TagModule _tag;

        /// <summary>存档模块。由本组合根创建并持有；不做每拍工作，因此不注册到 <see cref="_driver"/>。</summary>
        private readonly SaveModule _save;

        /// <summary>工作线程池。内联模式不开线程。由本组合根创建，关闭时停止。</summary>
        private readonly WorkerPool _workers;

        /// <summary>主线程邮筒。任务图和异步完成命令共用。由本组合根创建。</summary>
        private readonly MainThreadMailbox _mailbox;

        /// <summary>任务图。异步模块每拍排空它。由本组合根创建，不单独暴露给上层。</summary>
        private readonly TaskGraphSystem _graph;

        /// <summary>宿主端口集合。构造时注入或取 Runtime 默认组合，之后不再变化；本组合根不释放它。</summary>
        private readonly IRuntimeHost _host;

        /// <summary>是否已经关闭。关闭后不再推进任何模块。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建组合根并装上时间、性能、对象池、异步、网络、RPC、事件和标签模块，不注入采样器：只有托管堆内存数据，
        /// CPU 和 GPU 视为不支持。采样器由宿主注入时改用另一个构造重载。构造属于启动期分配；
        /// 构造成功后 <see cref="TimeService"/>、<see cref="DiagnosticsService"/>、<see cref="PoolService"/>、
        /// <see cref="AsyncService"/>、<see cref="NetService"/>、<see cref="RpcService"/>、<see cref="EventService"/>、
        /// <see cref="TagService"/> 和 <see cref="SaveService"/> 已可静态访问。
        /// </summary>
        /// <param name="source">宿主时钟，不得为 null。由宿主创建并持有，本组合根不释放。</param>
        /// <param name="boundaryListenerCapacity">整分、整点、整天监听器上限，必须大于 0。</param>
        /// <param name="timerCapacity">同时存在的计时器上限，必须大于 0。</param>
        /// <param name="asyncCapacity">同时存在的异步操作与组的上限，必须大于 0。</param>
        /// <param name="tickableCapacity">每拍接收者上限，必须大于 0。</param>
        /// <param name="workerCount">工作线程数量。0 表示内联模式，作业在提交方线程执行；不能为负数。</param>
        /// <param name="host">宿主端口集合，可为 null；null 时用 <see cref="RuntimeHost.CreateDefault"/> 的单线程默认组合。</param>
        /// <param name="poolOptions">对象池管理器配置，可为 null；null 时使用默认配置。</param>
        /// <param name="eventOptions">事件系统配置，可为 null；null 时使用默认配置。</param>
        /// <param name="tagCapacity">
        /// 可登记的不同标签数量上限，必须大于 0，包含隐式父标签和 <c>Event.</c> 前缀下的事件主题；
        /// 事件模块和标签模块共享这一份注册表。
        /// </param>
        /// <param name="saveOptions">存档模块配置，可为 null；null 时使用默认目录 <c>Save</c> 和默认密钥。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0，或 <paramref name="workerCount"/> 为负数。</exception>
        /// <exception cref="InvalidOperationException">已经存在另一个未关闭的组合根。</exception>
        public GameRuntime(
            ITimeSource source,
            int boundaryListenerCapacity = 8,
            int timerCapacity = 64,
            int asyncCapacity = 64,
            int tickableCapacity = 32,
            int workerCount = 0,
            IRuntimeHost? host = null,
            PoolManagerOptions? poolOptions = null,
            EventOptions? eventOptions = null,
            int tagCapacity = 512,
            SaveOptions? saveOptions = null)
            : this(
                source,
                null,
                null,
                null,
                PerformanceMonitorOptions.Default,
                boundaryListenerCapacity,
                timerCapacity,
                asyncCapacity,
                tickableCapacity,
                workerCount,
                host,
                poolOptions,
                eventOptions,
                tagCapacity,
                saveOptions)
        {
        }

        /// <summary>
        /// 创建组合根并装上时间、性能、对象池、异步、网络、RPC、事件和标签模块，采样器由宿主注入。构造属于启动期分配，
        /// 时间槽位、异步槽位、接收者表、对象池管理结构、事件槽位、标签驻留表和监控器历史缓冲都在这里
        /// 一次分配；构造成功后九个模块已装入 <see cref="TimeService"/>、<see cref="DiagnosticsService"/>、
        /// <see cref="PoolService"/>、<see cref="AsyncService"/>、<see cref="NetService"/>、<see cref="RpcService"/>、
        /// <see cref="EventService"/>、<see cref="TagService"/> 和 <see cref="SaveService"/>。
        /// </summary>
        /// <param name="source">宿主时钟，不得为 null。由宿主创建并持有，本组合根不释放。</param>
        /// <param name="cpu">CPU 采样器，可为 null。由宿主创建并持有，本组合根不释放。</param>
        /// <param name="gpu">GPU 采样器，可为 null。由宿主创建并持有，本组合根不释放。</param>
        /// <param name="memory">内存采样器，可为 null；null 时性能模块只看托管堆。</param>
        /// <param name="options">性能监控选项，构造期校验一次。</param>
        /// <param name="boundaryListenerCapacity">整分、整点、整天监听器上限，必须大于 0。</param>
        /// <param name="timerCapacity">同时存在的计时器上限，必须大于 0。</param>
        /// <param name="asyncCapacity">同时存在的异步操作与组的上限，必须大于 0。任务图和邮筒按这个容量创建。</param>
        /// <param name="tickableCapacity">每拍接收者上限，必须大于 0。</param>
        /// <param name="workerCount">工作线程数量。0 表示内联模式；不能为负数。游戏宿主应传入大于 0 的值。</param>
        /// <param name="host">宿主端口集合，可为 null；null 时用 <see cref="RuntimeHost.CreateDefault"/> 的单线程默认组合。</param>
        /// <param name="poolOptions">对象池管理器配置，可为 null；null 时使用默认配置。</param>
        /// <param name="eventOptions">事件系统配置，可为 null；null 时使用默认配置。</param>
        /// <param name="tagCapacity">
        /// 可登记的不同标签数量上限，必须大于 0，包含隐式父标签和 <c>Event.</c> 前缀下的事件主题；
        /// 事件模块和标签模块共享这一份注册表。
        /// </param>
        /// <param name="saveOptions">存档模块配置，可为 null；null 时使用默认目录 <c>Save</c> 和默认密钥。</param>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0，<paramref name="workerCount"/> 为负数，或 <paramref name="options"/> 不合法。</exception>
        /// <exception cref="InvalidOperationException">已经存在另一个未关闭的组合根。</exception>
        public GameRuntime(
            ITimeSource source,
            ICpuSampler? cpu,
            IGpuSampler? gpu,
            IMemorySampler? memory,
            PerformanceMonitorOptions options,
            int boundaryListenerCapacity = 8,
            int timerCapacity = 64,
            int asyncCapacity = 64,
            int tickableCapacity = 32,
            int workerCount = 0,
            IRuntimeHost? host = null,
            PoolManagerOptions? poolOptions = null,
            EventOptions? eventOptions = null,
            int tagCapacity = 512,
            SaveOptions? saveOptions = null)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            _host = host ?? RuntimeHost.CreateDefault();
            _time = new TimeModule(source, boundaryListenerCapacity, timerCapacity);
            _driver = new TickDriver(_time, tickableCapacity);
            _diagnostics = new DiagnosticsModule(cpu, gpu, memory, options);
            _pool = new PoolModule(_diagnostics, poolOptions);
            _tag = new TagModule(tagCapacity);
            _event = new EventModule(eventOptions, _diagnostics, _tag.Registry);
            _workers = new WorkerPool(workerCount, asyncCapacity, "GF-Worker");
            _mailbox = new MainThreadMailbox(asyncCapacity);
            _graph = new TaskGraphSystem(_workers, _mailbox, asyncCapacity);
            _async = new AsyncModule(_graph, _mailbox, asyncCapacity);
            _save = new SaveModule(_host.Paths, _async, saveOptions);
            _net = new NetModule(_workers);
            _rpc = new RpcModule(_net);

            // 性能、对象池、异步和事件模块跟着同一个 tick 走，宿主不需要再单独驱动采样、空闲清空、
            // 异步派发或事件队列。顺序固定：先采样，再清空空闲池并推进预热，然后排空工作项完成并派发
            // 异步回调，最后按权重派发事件，保证业务接收者看到本拍最新状态。
            // 网络模块先排空消息，RPC 模块随后推进超时并回收关闭通道的客户端。
            _driver.Register(_diagnostics);
            _driver.Register(_pool);
            _driver.Register(_async);
            _driver.Register(_net);
            _driver.Register(_rpc);
            _driver.Register(_event);

            _workers.Start();
            try
            {
                // 九个静态接口成组装入：先预检再写入，避免一个装上、另一个冲突时留下半装状态。
                if (!TimeService.IsCompatible(_time) || !DiagnosticsService.IsCompatible(_diagnostics) ||
                    !AsyncService.IsCompatible(_async) || !PoolService.IsCompatible(_pool) ||
                    !EventService.IsCompatible(_event) || !TagService.IsCompatible(_tag) ||
                    !NetService.IsCompatible(_net) || !RpcService.IsCompatible(_rpc) ||
                    !SaveService.IsCompatible(_save))
                {
                    throw new InvalidOperationException(
                        "Runtime 已经初始化：先关闭已安装的组合根，再创建新的实例。");
                }

                TimeService.Initialize(_time);
                DiagnosticsService.Initialize(_diagnostics);
                AsyncService.Initialize(_async);
                PoolService.Initialize(_pool);
                EventService.Initialize(_event);
                TagService.Initialize(_tag);
                NetService.Initialize(_net);
                RpcService.Initialize(_rpc);
                SaveService.Initialize(_save);
            }
            catch
            {
                _event.Clear();
                _pool.Shutdown();
                _save.Shutdown();
                _rpc.Shutdown();
                _net.Shutdown();
                _workers.Stop(0);
                throw;
            }
        }

        /// <summary>
        /// 宿主端口集合。构造时注入，没传时是 Runtime 的单线程默认组合；之后只读。
        /// 本组合根不释放三个端口，由宿主自己持有到关闭之后。
        /// </summary>
        public IRuntimeHost Host
        {
            get { return _host; }
        }

        /// <summary>时间服务。与 <see cref="TimeService"/> 转发的是同一份实例。</summary>
        public ITimeService Time
        {
            get { return _time; }
        }

        /// <summary>性能服务。与 <see cref="DiagnosticsService"/> 转发的是同一份实例。</summary>
        public IDiagnosticsService Diagnostics
        {
            get { return _diagnostics; }
        }

        /// <summary>
        /// 被性能模块包装的监控器。只给 Unity 性能面板这类需要 <see cref="PerformanceMonitorOptions"/> 和完整快照的
        /// 宿主调试代码用；业务通过 <see cref="DiagnosticsService"/> 或 <see cref="IDiagnosticsService"/> 读数据。
        /// 实例由性能模块持有，调用方不得释放。
        /// </summary>
        public PerformanceMonitor DiagnosticsMonitor
        {
            get { return _diagnostics.Monitor; }
        }

        /// <summary>异步服务。与 <see cref="AsyncService"/> 转发的是同一份实例。</summary>
        public IAsyncService Async
        {
            get { return _async; }
        }

        /// <summary>对象池服务。与 <see cref="PoolService"/> 转发的是同一份实例。</summary>
        public IPoolService Pool
        {
            get { return _pool; }
        }

        /// <summary>事件服务。与 <see cref="EventService"/> 转发的是同一份实例。</summary>
        public IEventService Event
        {
            get { return _event; }
        }

        /// <summary>网络服务。与 <see cref="NetService"/> 转发的是同一份实例。</summary>
        public INetService Net
        {
            get { return _net; }
        }

        /// <summary>RPC 服务。与 <see cref="RpcService"/> 转发的是同一份实例，排在网络模块之后 Tick。</summary>
        public IRpcService Rpc
        {
            get { return _rpc; }
        }

        /// <summary>标签服务。与 <see cref="TagService"/> 转发的是同一份实例；标签模块不做每拍工作。</summary>
        public ITagService Tag
        {
            get { return _tag; }
        }

        /// <summary>
        /// 存档服务。与 <see cref="SaveService"/> 转发的是同一份实例；存档模块不做每拍工作，
        /// 写档和读档通过异步模块投到工作线程。
        /// </summary>
        public ISaveService Save
        {
            get { return _save; }
        }

        /// <summary>是否已经关闭。关闭后 Tick 是空操作，注册新接收者返回 false。</summary>
        public bool IsShutdown
        {
            get { return _isShutdown; }
        }

        /// <summary>当前已注册的每拍接收者数量，不含已取消的。</summary>
        public int TickableCount
        {
            get { return _driver.TickableCount; }
        }

        /// <summary>
        /// 注册一个每拍接收者，按注册顺序驱动。冷路径，不分配；由宿主在启动期装配系统时调用。
        /// 关闭后返回 false，容量满或重复注册同样返回 false。
        /// </summary>
        /// <param name="tickable">接收者，不得为 null。本组合根不持有它的所有权。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="tickable"/> 为 null。</exception>
        public bool Register(ITickable tickable)
        {
            if (_isShutdown)
            {
                return false;
            }

            return _driver.Register(tickable);
        }

        /// <summary>取消注册一个每拍接收者。关闭后仍可调用，返回是否找到。冷路径，不分配。</summary>
        /// <param name="tickable">要取消的接收者，不得为 null。</param>
        /// <returns>找到并取消时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="tickable"/> 为 null。</exception>
        public bool Unregister(ITickable tickable)
        {
            return _driver.Unregister(tickable);
        }

        /// <summary>
        /// 推进一拍，增量读自宿主时钟；先推进时间模块，再按注册顺序驱动接收者（含性能模块）。
        /// 热路径，零分配；关闭后和嵌套调用直接返回。
        /// </summary>
        public void Tick()
        {
            if (_isShutdown)
            {
                return;
            }

            _driver.Tick();
        }

        /// <summary>
        /// 用调用方给出的增量推进一拍，UTC 仍读自宿主时钟。Unity 宿主每帧传
        /// <c>UnityEngine.Time.deltaTime</c>，暂停时传 0。热路径，零分配。
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数。负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            if (_isShutdown)
            {
                return;
            }

            _driver.Tick(deltaSeconds);
        }

        /// <summary>
        /// 拷贝工作线程池和任务图的诊断快照。主拍调用，不分配。关闭后仍可读到停止前的计数。
        /// </summary>
        /// <returns>调用当下的计数。队列长度是估算。</returns>
        public ThreadingStats CopyThreadingStats()
        {
            return new ThreadingStats(_workers.CopyStats(), _graph.CopyStats());
        }

        /// <summary>
        /// 拷贝工作线程的等待分布和执行分布。主拍调用，不分配。关闭后仍可读到停止前的分桶。
        /// </summary>
        /// <param name="waitBuckets">等待次数，长度至少 <see cref="WorkerPool.TimingBucketCount"/>。调用方持有。</param>
        /// <param name="executeBuckets">执行次数，长度至少 <see cref="WorkerPool.TimingBucketCount"/>。调用方持有。</param>
        /// <exception cref="ArgumentNullException">任一数组为 null。</exception>
        /// <exception cref="ArgumentException">任一数组长度不足。</exception>
        public void CopyThreadingTiming(int[] waitBuckets, int[] executeBuckets)
        {
            _workers.CopyTiming(waitBuckets, executeBuckets);
        }

        /// <summary>
        /// 停止组合根：取消全部计时器与异步操作、清空全部对象池缓存和事件系统、关闭全部网络通道并释放分发器、卸下 <see cref="TimeService"/>、
        /// <see cref="DiagnosticsService"/>、<see cref="AsyncService"/>、<see cref="PoolService"/>、<see cref="NetService"/>、<see cref="RpcService"/>、
        /// <see cref="EventService"/>、<see cref="TagService"/> 和 <see cref="SaveService"/>，并让后续 Tick 变成空操作。
        /// 重复调用是空操作。只停推进和静态入口，不释放实例；模块由创建者在关闭之后释放。
        /// 在 Tick 或回调里调用时，计时器和异步清空会失败（回调还在跑），此时先标记关闭，下一拍起不再推进。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            _time.ClearTimers();
            _save.Shutdown();
            _async.Close();
            _async.Clear();
            _workers.Stop();
            _mailbox.Clear();
            _async.ReclaimBridges();
            _rpc.Shutdown();
            _net.Shutdown();
            _event.Clear();
            _pool.Shutdown();
            RpcService.Shutdown();
            NetService.Shutdown();
            EventService.Shutdown();
            TagService.Shutdown();
            SaveService.Shutdown();
            PoolService.Shutdown();
            TimeService.Shutdown();
            DiagnosticsService.Shutdown();
            AsyncService.Shutdown();
        }
    }
}
