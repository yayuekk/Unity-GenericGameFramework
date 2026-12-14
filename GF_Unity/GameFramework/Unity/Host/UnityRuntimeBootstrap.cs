using System;
using GameFramework.Diagnostics;
using GameFramework.Event;
using GameFramework.Logging;
using GameFramework.Runtime;
using GameFramework.Runtime.Host;
using GameFramework.Runtime.Net;
using GameFramework.Runtime.Save;
using GameFramework.Unity.Audio;
using GameFramework.Unity.Coroutine;
using GameFramework.Unity.Diagnostics;
using GameFramework.Unity.Event;
using GameFramework.Unity.Logging;
using GameFramework.Unity.Net;
using GameFramework.Unity.Resource;
using GameFramework.Unity.Scene;
using GameFramework.Unity.Tag;
using GameFramework.Unity.UI;
using UnityEngine;
using UnityEngine.LowLevel;

namespace GameFramework.Unity.Host
{
    /// <summary>
    /// Unity 宿主入口，位于 Unity 层。进入播放模式时按固定顺序装好整条运行时：
    /// 先 <see cref="Log.Install"/> 接上 Unity Console，再创建 Unity 实现的主线程、生命周期、路径、时钟和
    /// CPU/GPU/内存采样器，然后用它们构造 <see cref="GameRuntime"/>，最后把 <c>Tick</c> 插进 PlayerLoop。
    /// 之后业务只用 <c>TimeService</c>、<c>DiagnosticsService</c>、<c>PoolService</c>、<c>AsyncService</c>、
    /// <c>EventService</c>、<c>TagService</c>、<c>NetService</c>、<c>ResourceService</c>、<c>SceneService</c>、
    /// <c>SceneFlowService</c>、<c>AudioService</c>、<c>UIService</c>、<c>CoroutineService</c> 和 <c>Log</c>，不再各自创建监控器、
    /// 资源缓存、HTTP 传输或日志系统。
    /// <para>
    /// 层：Unity 宿主实现，是客户端唯一的组合根入口。Runtime 不认识 <c>UnityEngine</c>，
    /// 这里把引擎能力通过 <see cref="IRuntimeHost"/> 和三组采样器注入。
    /// </para>
    /// <para>
    /// 寿命与分配：日志系统、端口、采样器、任务图、线程池和隐藏驱动对象都在 <see cref="Install(int, in PerformanceMonitorOptions)"/>
    /// 里一次创建，属于启动期长生命分配。默认开 2 个工作线程，所以 <c>AsyncService.RunOnWorker</c> 真正离开主线程；
    /// 传 0 退回内联模式，只适合自检。退出时先摘 PlayerLoop，再关闭组合根，最后停日志。
    /// </para>
    /// <para>
    /// 线程：<see cref="Install(int, in PerformanceMonitorOptions)"/>、<see cref="Shutdown"/> 和 PlayerLoop 回调只在
    /// Unity 主线程执行；<see cref="Runtime"/>、<see cref="Host"/>、<see cref="DebugMonitor"/> 只读，不分配。
    /// </para>
    /// </summary>
    public static class UnityRuntimeBootstrap
    {
        /// <summary>默认工作线程数。游戏宿主可以在启动前用重载改成项目需要的值。</summary>
        private const int DefaultWorkerCount = 2;

        /// <summary>单帧最多执行多少条主线程命令，限制一次排空的开销。</summary>
        private const int MaxCommandsPerFrame = 256;

        /// <summary>默认同时存在的异步操作、组和工作项上限。</summary>
        private const int DefaultAsyncCapacity = 64;

        /// <summary>
        /// 标签容量的下限。标签配置资产没有放或条目很少时用这个值，给运行期登记留余量；
        /// 资产需求更大时按 <see cref="TagSettings.ComputeTagCapacity"/> 抬高。
        /// </summary>
        private const int DefaultTagCapacity = 512;

        /// <summary>组合根。null 表示未安装或已经关闭。</summary>
        private static GameRuntime _runtime;

        /// <summary>Unity 宿主端口集合。与组合根注入的是同一份实例。</summary>
        private static UnityRuntimeHost _host;

        /// <summary>隐藏的生命周期驱动对象。关闭时销毁。</summary>
        private static UnityRuntimeDriver _driver;

        /// <summary>本入口创建并装进 <see cref="Log"/> 的日志系统。关闭时卸下并释放。</summary>
        private static LogSystem _logSystem;

        /// <summary>本入口创建的 CPU 采样器，退出时需要释放 Profiler 记录器。</summary>
        private static UnityCpuSampler _cpu;

        /// <summary>资源模块：Addressables 引用计数和预制体实例池。关闭时释放全部资源。</summary>
        private static ResourceModule _resource;

        /// <summary>场景模块：Addressables 场景加载、卸载和激活。关闭时发起卸载。</summary>
        private static SceneModule _scene;

        /// <summary>场景流程模块：把每个场景映射成状态机状态，按场景键切换。关闭时先于场景模块释放。</summary>
        private static SceneFlowModule _sceneFlow;

        /// <summary>音频模块：声道声源、背景音乐分组、淡入淡出、3D 位置和遮挡。关闭时停止全部声音。</summary>
        private static AudioModule _audio;

        /// <summary>界面模块：七个层级 Canvas、视图生命周期、缓存和子视图。关闭时卸载全部视图。</summary>
        private static UIModule _ui;

        /// <summary>协程桥：Unity 协程和 Core 异步互转。关闭时停止全部协程。</summary>
        private static CoroutineModule _coroutines;

        /// <summary>
        /// 本入口创建并安装进 <see cref="NetService"/> 的 HTTP 传输。属于启动期长生命，
        /// 在通道全部关闭之后由本入口释放，NetModule 不持有它的所有权。
        /// </summary>
        private static UnityHttpTransport _httpTransport;

        /// <summary>插入 PlayerLoop 之前保存的默认循环，关闭时用来复原。</summary>
        private static PlayerLoopSystem _defaultLoop;

        /// <summary>PlayerLoop 是否已经被本入口插入过，避免重复插入和重复复原。</summary>
        private static bool _playerLoopInstalled;

        /// <summary>是否已经订阅 <see cref="Application.quitting"/>，避免领域重载关闭时重复订阅。</summary>
        private static bool _quittingHooked;

        /// <summary>是否正在关闭，防止驱动对象回调和 <see cref="Application.quitting"/> 重入。</summary>
        private static bool _isShuttingDown;

        /// <summary>是否已经装好组合根。只给启动流程和自检探测。</summary>
        public static bool IsInstalled
        {
            get { return _runtime != null; }
        }

        /// <summary>
        /// 当前组合根。未安装时为 null；宿主代码可以读它拿 <see cref="IRuntime.Host"/> 和诊断快照，
        /// 业务仍应使用模块静态类。
        /// </summary>
        public static IRuntime Runtime
        {
            get { return _runtime; }
        }

        /// <summary>当前 Unity 宿主端口集合。未安装时为 null。</summary>
        public static IRuntimeHost Host
        {
            get { return _host; }
        }

        /// <summary>
        /// 组合根里的性能监控器。给 <see cref="PerformanceOverlay"/> 这类需要完整快照和
        /// <see cref="PerformanceMonitorOptions"/> 的宿主调试代码用；未安装时为 null，业务用
        /// <c>DiagnosticsService</c>。
        /// </summary>
        public static PerformanceMonitor DebugMonitor
        {
            get
            {
                GameRuntime runtime = _runtime;
                return runtime == null ? null : runtime.DiagnosticsMonitor;
            }
        }

        /// <summary>
        /// 进入播放模式时自动安装，使用默认工作线程数、默认性能选项和默认标签配置。
        /// 构建产物同样生效，不需要在场景里挂载对象。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Install()
        {
            Install(DefaultWorkerCount, PerformanceMonitorOptions.Default, null, TagSettings.LoadDefault());
        }

        /// <summary>
        /// 用指定工作线程数安装，性能选项和标签配置取默认值。重复调用是空操作。
        /// </summary>
        /// <param name="workerCount">工作线程数量，0 表示内联模式；不能为负数。游戏宿主应传大于 0 的值。</param>
        public static void Install(int workerCount)
        {
            Install(workerCount, PerformanceMonitorOptions.Default, null, TagSettings.LoadDefault());
        }

        /// <summary>
        /// 用指定工作线程数和性能选项安装，标签配置按默认 Resources 路径加载。重复调用是空操作。
        /// </summary>
        /// <param name="workerCount">工作线程数量，0 表示内联模式；不能为负数。</param>
        /// <param name="options">采样间隔、历史容量、阈值和内存预算，构造期校验一次。</param>
        /// <param name="eventOptions">事件系统配置，可为 null；null 时使用默认容量。Unity 校验器总会被串进去。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="workerCount"/> 为负数或 <paramref name="options"/> 不合法。</exception>
        /// <exception cref="InvalidOperationException">已经存在另一个未关闭的组合根。</exception>
        public static void Install(int workerCount, in PerformanceMonitorOptions options, EventOptions eventOptions = null)
        {
            Install(workerCount, options, eventOptions, TagSettings.LoadDefault());
        }

        /// <summary>
        /// 用指定工作线程数、性能选项、事件配置和标签配置安装整条运行时。日志系统、端口、采样器、
        /// 组合根和隐藏驱动对象都在这里一次分配，属于启动期长生命。已经安装时直接返回。
        /// 标签容量按 <see cref="TagSettings.ComputeTagCapacity"/> 与默认下限取较大值，构造组合根之后
        /// 把整张表登记进 <c>TagService</c>。
        /// </summary>
        /// <param name="workerCount">工作线程数量，0 表示内联模式；不能为负数。</param>
        /// <param name="options">采样间隔、历史容量、阈值和内存预算，构造期校验一次。</param>
        /// <param name="eventOptions">事件系统配置，可为 null；null 时使用默认容量。Unity 校验器总会被串进去。</param>
        /// <param name="tagSettings">标签配置资产，可为 null；null 时按空表启动，容量用默认下限。本方法只读取，不持有。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="workerCount"/> 为负数或 <paramref name="options"/> 不合法。</exception>
        /// <exception cref="InvalidOperationException">已经存在另一个未关闭的组合根。</exception>
        public static void Install(
            int workerCount,
            in PerformanceMonitorOptions options,
            EventOptions eventOptions,
            TagSettings tagSettings)
        {
            Install(workerCount, options, eventOptions, tagSettings, null);
        }

        /// <summary>
        /// 用指定工作线程数、性能选项、事件配置、标签配置和存档配置安装整条运行时。
        /// 需要给存档指定目录、上限或自己的密钥时用这个重载；不传存档配置就用默认目录 <c>Save</c>
        /// 和程序集内嵌的默认密钥。
        /// </summary>
        /// <param name="workerCount">工作线程数量，0 表示内联模式；不能为负数。</param>
        /// <param name="options">采样间隔、历史容量、阈值和内存预算，构造期校验一次。</param>
        /// <param name="eventOptions">事件系统配置，可为 null；null 时使用默认容量。Unity 校验器总会被串进去。</param>
        /// <param name="tagSettings">标签配置资产，可为 null；null 时按空表启动，容量用默认下限。本方法只读取，不持有。</param>
        /// <param name="saveOptions">存档配置，可为 null；模块在构造时复制其中的参数和密钥，之后修改它不再生效。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="workerCount"/> 为负数或参数不合法。</exception>
        /// <exception cref="InvalidOperationException">已经存在另一个未关闭的组合根。</exception>
        public static void Install(
            int workerCount,
            in PerformanceMonitorOptions options,
            EventOptions eventOptions,
            TagSettings tagSettings,
            SaveOptions saveOptions)
        {
            if (_runtime != null)
            {
                return;
            }

            InstallLog();

            UnityCpuSampler cpu = new UnityCpuSampler();
            UnityGpuSampler gpu = new UnityGpuSampler();
            UnityMemorySampler memory = new UnityMemorySampler();
            UnityMainThread mainThread = new UnityMainThread(MaxCommandsPerFrame);
            UnityAppLifecycle lifecycle = new UnityAppLifecycle();
            UnityPathProvider paths = new UnityPathProvider();
            UnityRuntimeHost host = new UnityRuntimeHost(mainThread, lifecycle, paths);
            UnityTimeSource source = new UnityTimeSource(lifecycle);

            int tagCapacity = tagSettings != null
                ? Math.Max(tagSettings.ComputeTagCapacity(), DefaultTagCapacity)
                : DefaultTagCapacity;

            GameRuntime runtime;
            try
            {
                runtime = new GameRuntime(
                    source,
                    cpu,
                    gpu,
                    memory,
                    options,
                    boundaryListenerCapacity: 8,
                    timerCapacity: 64,
                    asyncCapacity: DefaultAsyncCapacity,
                    tickableCapacity: 32,
                    workerCount: workerCount,
                    host: host,
                    eventOptions: CreateEventOptions(eventOptions),
                    tagCapacity: tagCapacity,
                    saveOptions: saveOptions);
            }
            catch
            {
                cpu.Dispose();
                ShutdownLog();
                throw;
            }

            _runtime = runtime;
            _host = host;
            _cpu = cpu;

            try
            {
                RegisterTags(runtime, tagSettings);
                InstallUnityServices(runtime);
                InstallNetTransport();
            }
            catch
            {
                _runtime = null;
                _host = null;
                _cpu = null;
                runtime.Shutdown();
                ShutdownNetTransport();
                cpu.Dispose();
                ShutdownLog();
                throw;
            }

            GameObject holder = new GameObject("[GameFramework.Runtime]");
            holder.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(holder);

            UnityRuntimeDriver driver = holder.AddComponent<UnityRuntimeDriver>();
            driver.Initialize(lifecycle);
            _driver = driver;

            InstallPlayerLoop();

            if (!_quittingHooked)
            {
                Application.quitting += OnApplicationQuitting;
                _quittingHooked = true;
            }

            Log.Info("GameFramework Runtime 已启动：workerCount {0}", workerCount);
        }

        /// <summary>
        /// 关闭整条运行时：先摘掉 PlayerLoop，再关闭组合根（取消计时器和异步、停线程、清邮筒），
        /// 然后清空主线程队列、销毁隐藏对象、释放 CPU 采样器，最后卸下并释放日志系统。
        /// 重复调用是空操作。只由 Unity 主线程调用。
        /// </summary>
        public static void Shutdown()
        {
            if (_isShuttingDown)
            {
                return;
            }

            _isShuttingDown = true;
            try
            {
                RemovePlayerLoop();

                FlushPendingSaves();

                UnityRuntimeHost host = _host;
                _host = null;

                GameRuntime runtime = _runtime;
                _runtime = null;
                if (runtime != null)
                {
                    ShutdownUnityServices();
                    runtime.Shutdown();
                }

                // 通道已在 runtime.Shutdown 里全部关闭并取消，之后才释放宿主安装的传输。
                ShutdownNetTransport();

                if (host != null)
                {
                    host.MainThread.Clear();
                }

                UnityRuntimeDriver driver = _driver;
                _driver = null;
                if (driver != null)
                {
                    UnityEngine.Object.Destroy(driver.gameObject);
                }

                UnityCpuSampler cpu = _cpu;
                _cpu = null;
                if (cpu != null)
                {
                    cpu.Dispose();
                }

                if (_quittingHooked)
                {
                    Application.quitting -= OnApplicationQuitting;
                    _quittingHooked = false;
                }

                Log.Info("GameFramework Runtime 已停止");
                ShutdownLog();
            }
            finally
            {
                _isShuttingDown = false;
            }
        }

        /// <summary>
        /// 把宿主配置复制成一份带 Unity owner 校验器的事件配置。Unity 校验器总是串在宿主自己的
        /// 校验器前面，保证 GameObject 销毁后订阅和延迟事件能被自动移除；原配置不被修改。
        /// 启动期调用一次，产生少量长生命分配。
        /// </summary>
        /// <param name="source">宿主配置，可为 null；null 时使用默认容量。本方法只读取。</param>
        /// <returns>新建的事件配置，由 <see cref="GameRuntime"/> 读取，调用方可以立即丢弃。</returns>
        private static EventOptions CreateEventOptions(EventOptions source)
        {
            EventOptions settings = source ?? EventOptions.Default;
            return new EventOptions(
                settings.SubscriptionCapacity,
                settings.TopicCapacity,
                settings.QueueCapacity,
                settings.DelayedCapacity,
                settings.ConditionalCapacity,
                settings.MaxDispatchDepth,
                settings.MaxDispatchesPerTick,
                settings.LivenessScanBudget,
                new UnityEventOwnerValidator(settings.OwnerValidator));
        }

        /// <summary>
        /// 把标签配置资产里的整张表登记进组合根的标签服务。冷路径，启动时调用一次。
        /// 单条名字非法或容量不足由 <see cref="TagSettings.RegisterAll"/> 逐条写日志并跳过，
        /// 不中断启动；容量在构造组合根时已按资产需求抬高。
        /// </summary>
        /// <param name="runtime">已经构造好的组合根，不得为 null。本方法不持有它。</param>
        /// <param name="settings">标签配置资产，可为 null；null 时什么也不做。</param>
        private static void RegisterTags(GameRuntime runtime, TagSettings settings)
        {
            if (settings == null)
            {
                return;
            }

            int registered = settings.RegisterAll(runtime.Tag);
            Log.Info("GameFramework 标签已登记：{0} 条，容量 {1}", registered, runtime.Tag.TagCapacity);
        }

        /// <summary>
        /// 创建并装入六个 Unity 服务模块：资源、场景、场景流程、音频、界面和协程。模块在启动期一次创建，
        /// 然后按固定顺序装入各自的静态类；构造阶段失败会按逆序释放已经创建的模块，不留半装状态。
        /// </summary>
        /// <param name="runtime">已经构造好的组合根，提供对象池和异步服务，不得为 null。</param>
        /// <exception cref="InvalidOperationException">静态类里已经有别的入口装入过服务。</exception>
        private static void InstallUnityServices(GameRuntime runtime)
        {
            if (ResourceService.IsInitialized
                || SceneService.IsInitialized
                || SceneFlowService.IsInitialized
                || AudioService.IsInitialized
                || UIService.IsInitialized
                || CoroutineService.IsInitialized)
            {
                throw new InvalidOperationException(
                    "Unity 服务静态类已经被其它入口初始化，先关闭已安装的 Unity 运行时。");
            }

            ResourceModule resource = null;
            SceneModule scene = null;
            SceneFlowModule sceneFlow = null;
            AudioModule audio = null;
            UIModule ui = null;
            CoroutineModule coroutines = null;

            try
            {
                resource = new ResourceModule(new AddressablesResourceBackend(), runtime.Pool);
                scene = new SceneModule();
                sceneFlow = new SceneFlowModule(scene);
                audio = new AudioModule(resource);
                ui = new UIModule(resource);
                coroutines = new CoroutineModule(runtime.Async);

                ResourceService.Initialize(resource);
                SceneService.Initialize(scene);
                SceneFlowService.Initialize(sceneFlow);
                AudioService.Initialize(audio);
                UIService.Initialize(ui);
                CoroutineService.Initialize(coroutines);
            }
            catch
            {
                // 静态类可能已经装入了前几个模块；先全部卸下，避免半装状态把后续启动卡住。
                // 卸下只清引用，模块实例仍由下面的逆序释放负责。
                ResourceService.Shutdown();
                SceneService.Shutdown();
                SceneFlowService.Shutdown();
                AudioService.Shutdown();
                UIService.Shutdown();
                CoroutineService.Shutdown();

                if (ui != null)
                {
                    ui.Shutdown();
                }

                if (audio != null)
                {
                    audio.Shutdown();
                }

                if (coroutines != null)
                {
                    coroutines.Shutdown();
                }

                if (sceneFlow != null)
                {
                    sceneFlow.Shutdown();
                }

                if (scene != null)
                {
                    scene.Shutdown();
                }

                if (resource != null)
                {
                    resource.Shutdown();
                }

                throw;
            }

            _resource = resource;
            _scene = scene;
            _sceneFlow = sceneFlow;
            _audio = audio;
            _ui = ui;
            _coroutines = coroutines;
        }

        /// <summary>
        /// 创建 Unity 的 HTTP 传输并安装进组合根的网络服务，之后创建的 HTTP 通道都走
        /// <c>UnityWebRequest</c>。必须在组合根构造完成之后调用；传输由本入口持有并释放，
        /// <c>NetModule</c> 不释放宿主安装的传输。安装失败时立即释放刚创建的传输再抛出。
        /// </summary>
        /// <exception cref="InvalidOperationException">网络模块已经关闭或静态类被别的入口占用。</exception>
        private static void InstallNetTransport()
        {
            UnityHttpTransport transport = new UnityHttpTransport();
            try
            {
                NetService.InstallHttpTransport(transport);
            }
            catch
            {
                transport.Dispose();
                throw;
            }

            _httpTransport = transport;
        }

        /// <summary>
        /// 卸下并释放本入口安装的 Unity HTTP 传输。调用时组合根已经关闭全部通道并取消在途请求，
        /// 所以这里只剩回收；重复调用是空操作。只在 Unity 主线程调用。
        /// </summary>
        private static void ShutdownNetTransport()
        {
            UnityHttpTransport transport = _httpTransport;
            _httpTransport = null;
            if (transport != null)
            {
                transport.Dispose();
            }
        }

        /// <summary>
        /// 关闭六个 Unity 服务：先卸下静态类，阻止新请求，再按界面、音频、协程、场景流程、场景、资源的顺序
        /// 释放模块。顺序保证场景流程先发起卸载，场景模块随后统一卸载剩下的场景，界面归还实例时资源模块还活着。
        /// 重复调用是空操作。
        /// </summary>
        private static void ShutdownUnityServices()
        {
            ResourceService.Shutdown();
            SceneService.Shutdown();
            SceneFlowService.Shutdown();
            AudioService.Shutdown();
            UIService.Shutdown();
            CoroutineService.Shutdown();

            UIModule ui = _ui;
            _ui = null;
            if (ui != null)
            {
                ui.Shutdown();
            }

            AudioModule audio = _audio;
            _audio = null;
            if (audio != null)
            {
                audio.Shutdown();
            }

            CoroutineModule coroutines = _coroutines;
            _coroutines = null;
            if (coroutines != null)
            {
                coroutines.Shutdown();
            }

            SceneFlowModule sceneFlow = _sceneFlow;
            _sceneFlow = null;
            if (sceneFlow != null)
            {
                sceneFlow.Shutdown();
            }

            SceneModule scene = _scene;
            _scene = null;
            if (scene != null)
            {
                scene.Shutdown();
            }

            ResourceModule resource = _resource;
            _resource = null;
            if (resource != null)
            {
                resource.Shutdown();
            }
        }

        /// <summary>
        /// 把运行时的每拍插到 PlayerLoop 的 <c>Update</c> 阶段最前面，早于场景里的
        /// <c>MonoBehaviour.Update</c>，这样业务在本帧就能看到异步完成结果。
        /// 只由 <see cref="Install(int, in PerformanceMonitorOptions)"/> 调用一次。
        /// </summary>
        private static void InstallPlayerLoop()
        {
            if (_playerLoopInstalled)
            {
                return;
            }

            PlayerLoopSystem current = PlayerLoop.GetCurrentPlayerLoop();
            _defaultLoop = current;

            PlayerLoopSystem[] subsystems = current.subSystemList;
            if (subsystems != null)
            {
                // 复制根数组，避免写回时改到 _defaultLoop 保存的同一份数组。
                PlayerLoopSystem[] updated = new PlayerLoopSystem[subsystems.Length];
                Array.Copy(subsystems, updated, subsystems.Length);

                for (int i = 0; i < updated.Length; i++)
                {
                    if (updated[i].type != typeof(UnityEngine.PlayerLoop.Update))
                    {
                        continue;
                    }

                    PlayerLoopSystem update = updated[i];
                    PlayerLoopSystem[] children = update.subSystemList;
                    int childCount = children == null ? 0 : children.Length;
                    PlayerLoopSystem[] withTick = new PlayerLoopSystem[childCount + 1];
                    withTick[0] = new PlayerLoopSystem
                    {
                        type = typeof(UnityRuntimeBootstrap),
                        updateDelegate = OnPlayerLoopUpdate,
                    };

                    if (childCount > 0)
                    {
                        Array.Copy(children, 0, withTick, 1, childCount);
                    }

                    update.subSystemList = withTick;
                    updated[i] = update;
                    break;
                }

                current.subSystemList = updated;
            }

            PlayerLoop.SetPlayerLoop(current);
            _playerLoopInstalled = true;
        }

        /// <summary>
        /// 复原插入前的 PlayerLoop。只由 <see cref="Shutdown"/> 调用；没有插入过时是空操作。
        /// </summary>
        private static void RemovePlayerLoop()
        {
            if (!_playerLoopInstalled)
            {
                return;
            }

            PlayerLoop.SetPlayerLoop(_defaultLoop);
            _playerLoopInstalled = false;
        }

        /// <summary>
        /// PlayerLoop 回调：先排空主线程命令，再用本帧增量推进组合根，然后推进场景流程状态机，
        /// 再推进音频的淡入淡出、跟随、遮挡和自然结束回收，最后按未缩放时间推进资源的空闲卸载。
        /// 只在 Unity 主线程执行，热路径；暂停时组合根和场景流程传 0，音频和资源仍按未缩放时间推进，
        /// 让暂停界面里的音乐淡出和不再使用的资源回收能走完，退出中直接返回。
        /// </summary>
        private static void OnPlayerLoopUpdate()
        {
            GameRuntime runtime = _runtime;
            if (runtime == null)
            {
                return;
            }

            UnityRuntimeHost host = _host;
            if (host == null || host.Lifecycle.IsQuitting)
            {
                return;
            }

            host.MainThread.Drain(MaxCommandsPerFrame);
            double deltaSeconds = host.Lifecycle.IsPaused ? 0d : UnityEngine.Time.deltaTime;
            runtime.Tick(deltaSeconds);

            // 场景流程跟随组合根一拍：先跑状态的普通更新，再跑晚更新，最后推进音频表现。
            SceneFlowModule sceneFlow = _sceneFlow;
            if (sceneFlow != null)
            {
                float sceneDelta = (float)deltaSeconds;
                sceneFlow.Tick(sceneDelta);
                sceneFlow.LateTick(sceneDelta);
            }

            AudioModule audio = _audio;
            if (audio != null)
            {
                audio.Tick(UnityEngine.Time.unscaledDeltaTime);
            }

            // 界面缓存和视图更新用未缩放时间：暂停时缓存仍会到期，避免隐藏界面长期占内存。
            UIModule ui = _ui;
            if (ui != null)
            {
                ui.Tick(UnityEngine.Time.unscaledDeltaTime);
            }

            // 资源空闲卸载按未缩放时间推进：暂停时也回收引用已经归零的资源，避免常驻内存。
            ResourceModule resource = _resource;
            if (resource != null)
            {
                resource.Tick(UnityEngine.Time.unscaledDeltaTime);
            }
        }

        /// <summary>
        /// 关闭前把待写存档同步刷到磁盘。文件头和队列都已关闭时是空操作，异常只写日志。
        /// </summary>
        private static void FlushPendingSaves()
        {
            if (!SaveService.IsInitialized || SaveService.IsShutdown)
            {
                return;
            }

            try
            {
                SaveService.FlushBlocking(2000);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 应用退出事件：标记退出并走统一关闭流程。编辑器退出播放模式不触发这个事件，
        /// 由 <see cref="UnityRuntimeDriver.OnApplicationQuit"/> 兜底。
        /// </summary>
        private static void OnApplicationQuitting()
        {
            UnityRuntimeHost host = _host;
            if (host != null)
            {
                host.Lifecycle.MarkQuitting();
            }

            Shutdown();
        }

        /// <summary>
        /// 创建日志系统并注册 Unity 控制台附加器。必须在创建组合根之前调用，
        /// 让启动期的错误也能进 Console。重复调用是空操作。
        /// </summary>
        private static void InstallLog()
        {
            if (_logSystem != null)
            {
                return;
            }

            LogSystem system = new LogSystem("Default", 32, 2);
            system.AddAppender(new UnityLogAppender(LogLevel.Debug));
            Log.Install(system);
            _logSystem = system;
        }

        /// <summary>
        /// 卸下并释放本入口安装的日志系统。被别的入口替换过时只释放自己的实例，不改门面。
        /// </summary>
        private static void ShutdownLog()
        {
            LogSystem system = _logSystem;
            if (system == null)
            {
                return;
            }

            _logSystem = null;

            if (ReferenceEquals(Log.Current, system))
            {
                Log.Shutdown();
            }

            system.Dispose();
        }
    }
}
