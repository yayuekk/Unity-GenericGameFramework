using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Pool;
using GameFramework.Runtime.Pool;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// Unity 资源模块，位于 Unity 层。按资源键维护 Addressables 引用计数，为预制体提供走
    /// <c>PoolService</c> 的 GameObject 实例池，并在引用空闲一段时间后自动卸载资源。
    /// 由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，业务和 Lua 只通过静态类
    /// <see cref="ResourceService"/> 访问。
    /// <para>
    /// 职责：加载、缓存、引用计数、延迟卸载任意 Unity 资源；创建、复用、回收预制体实例。
    /// 不负责场景、音频和界面，那三块各自有模块并通过本模块加载资源。
    /// </para>
    /// <para>
    /// 场景层级：所有池根节点位于 <c>DontDestroyOnLoad</c> 的 <c>GameFramework/PoolSystem</c> 下，
    /// 每个对象池按名称一个根节点，UI 预制体用 <see cref="RectTransform"/>、普通预制体用
    /// <see cref="Transform"/>。借出时实例从池根节点移到调用方指定的父节点，没有父节点时移到当前激活
    /// 场景的根；归还时挂回池根节点。这样换场景不会连带删除池里的缓存实例，也不会把实例留在
    /// <c>DontDestroyOnLoad</c> 里污染正常场景。
    /// </para>
    /// <para>
    /// 自动化行为：同一资源键的并发加载只发起一次；实例池在第一次 <see cref="Instantiate"/> 或预热时
    /// 自动创建，池自己持有资源引用；普通资源引用归零后按
    /// <see cref="ResourceOptions.UnusedUnloadSeconds"/> 延迟卸载，预制体池整体空闲
    /// <see cref="ResourceOptions.PoolUnusedUnloadSeconds"/> 后销毁并释放预制体。自动卸载只发生在
    /// <see cref="Tick"/>；<see cref="TrimUnused"/> 和显式销毁池会立即执行同一条清理路径。
    /// </para>
    /// <para>
    /// 寿命与分配：资源字典、实例池字典、卸载缓冲和池层级在构造时一次分配，属于启动期长生命；
    /// 加载、实例化、池创建、预热的委托和池根节点属于冷路径；<see cref="IsLoaded"/>、
    /// <see cref="Get{T}"/>、<see cref="GetRefCount"/>、<see cref="ReturnInstance"/> 和
    /// <see cref="Tick"/> 不分配。<see cref="Shutdown"/> 之后所有加载返回失败、实例化返回 null。
    /// </para>
    /// <para>
    /// 线程：只在 Unity 主线程调用，没有锁。加载完成回调由 Addressables 在 LateUpdate 阶段回到主线程。
    /// </para>
    /// </summary>
    public sealed class ResourceModule : IResourceService
    {
        /// <summary>第一个预制体实例池使用的变体编号。之后单调递增，不再复用，避免和默认变体 0 冲突。</summary>
        private const int FirstInstanceVariant = 1000;

        /// <summary>资源后端，只做加载。由构造方注入，不归本模块释放。</summary>
        private readonly IResourceBackend _backend;

        /// <summary>对象池服务，实例池注册、清空和销毁都走它。由组合根注入，不归本模块释放。</summary>
        private readonly IPoolService _pool;

        /// <summary>实例池与卸载配置。构造时复制其中的值，之后只读。</summary>
        private readonly ResourceOptions _options;

        /// <summary>场景层级。按名称创建池根节点，区分 Transform 和 RectTransform。</summary>
        private readonly ResourcePoolHierarchy _hierarchy;

        /// <summary>层级是否由本模块创建。true 时 <see cref="Shutdown"/> 负责销毁它。</summary>
        private readonly bool _ownsHierarchy;

        /// <summary>资源键到资源条目的查找表。加载、释放和实例池都走这里。</summary>
        private readonly Dictionary<string, AssetEntry> _entries;

        /// <summary>预制体资源键到实例池信息的查找表。销毁实例池时移除。</summary>
        private readonly Dictionary<string, InstancePool> _pools;

        /// <summary>自动卸载和手动清理共用的收集缓冲。构造时一次分配，每次清空复用，不参与热路径分配。</summary>
        private readonly List<AssetEntry> _unloadBuffer;

        /// <summary>下一个可用的实例池变体编号。只增不减，销毁池后也不复用。</summary>
        private int _nextVariant;

        /// <summary>模块累计秒数，只由 <see cref="Tick"/> 推进。用于空闲卸载计时。</summary>
        private double _totalSeconds;

        /// <summary>模块是否已经关闭。关闭后所有加载失败、实例化返回 null。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建一个资源模块。构造属于启动期分配，之后加载和取用不再分配字典。
        /// </summary>
        /// <param name="backend">资源后端，不得为 null。调用方保留所有权，本模块不释放它。</param>
        /// <param name="pool">对象池服务，不得为 null。调用方保留所有权，本模块不释放它。</param>
        /// <param name="options">实例池和卸载配置，可为 null；null 时使用 <see cref="ResourceOptions.Default"/>。</param>
        /// <param name="hierarchy">
        /// 池层级，可为 null；null 时本模块创建并持有 <c>GameFramework/PoolSystem</c>。
        /// 传入时调用方保留所有权，本模块关闭时不销毁它。
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="backend"/> 或 <paramref name="pool"/> 为 null。
        /// </exception>
        public ResourceModule(
            IResourceBackend backend,
            IPoolService pool,
            ResourceOptions options = null,
            ResourcePoolHierarchy hierarchy = null)
        {
            if (backend == null)
            {
                throw new ArgumentNullException(nameof(backend));
            }

            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            _backend = backend;
            _pool = pool;
            _options = options ?? ResourceOptions.Default;
            _ownsHierarchy = hierarchy == null;
            _hierarchy = hierarchy ?? new ResourcePoolHierarchy();
            _entries = new Dictionary<string, AssetEntry>(16);
            _pools = new Dictionary<string, InstancePool>(8);
            _unloadBuffer = new List<AssetEntry>(16);
            _nextVariant = FirstInstanceVariant;
            _totalSeconds = 0d;
        }

        /// <summary>已经加载完成的资源键数量。遍历计数，诊断用，不在热路径调用。</summary>
        public int LoadedCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<string, AssetEntry> pair in _entries)
                {
                    if (pair.Value.Asset != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>仍在加载中的资源键数量。遍历计数，诊断用。</summary>
        public int PendingCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<string, AssetEntry> pair in _entries)
                {
                    if (pair.Value.IsLoading)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>已经创建实例池的预制体数量。诊断用。</summary>
        public int InstancePoolCount
        {
            get { return _pools.Count; }
        }

        /// <summary>当前缓存中的实例总数，包含空闲清空前和预热中的实例。诊断用，遍历池表。</summary>
        public int CachedInstanceCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<string, InstancePool> pair in _pools)
                {
                    count += _pool.GetInfo(new PoolKey(typeof(GameObject), pair.Value.Variant)).CachedCount;
                }

                return count;
            }
        }

        /// <summary>当前借出未归还的实例总数。诊断用，遍历池表。</summary>
        public int ActiveInstanceCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<string, InstancePool> pair in _pools)
                {
                    count += _pool.GetInfo(new PoolKey(typeof(GameObject), pair.Value.Variant)).RentedCount;
                }

                return count;
            }
        }

        /// <summary>模块累计秒数，由 <see cref="Tick"/> 推进，用于空闲卸载计时。</summary>
        public double TotalSeconds
        {
            get { return _totalSeconds; }
        }

        /// <summary>
        /// 常驻的 <c>GameFramework</c> 根节点 Transform；本模块自己创建的层级关闭后为 null，
        /// 外部传入的层级仍由调用方持有。诊断用。
        /// </summary>
        public Transform Root
        {
            get { return _hierarchy.Root; }
        }

        /// <summary>资源键是否已经加载完成且资源有效。热路径，不分配。</summary>
        /// <param name="key">资源键，可为 null。</param>
        /// <returns>已加载完成时返回 true。</returns>
        public bool IsLoaded(string key)
        {
            if (key == null)
            {
                return false;
            }

            AssetEntry entry;
            return _entries.TryGetValue(key, out entry) && entry.Asset != null;
        }

        /// <summary>资源键当前的引用计数，包含实例池持有的引用。热路径，不分配。</summary>
        /// <param name="key">资源键，可为 null。</param>
        /// <returns>引用计数；键不存在时为 0。</returns>
        public int GetRefCount(string key)
        {
            if (key == null)
            {
                return 0;
            }

            AssetEntry entry;
            return _entries.TryGetValue(key, out entry) ? entry.RefCount : 0;
        }

        /// <summary>
        /// 异步加载资源，完成后在主线程回调一次。成功时持有一个引用，调用方必须
        /// <see cref="Release"/>；同一个键已经在加载时不会重复发起加载。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onLoaded">成功回调，不得为 null。资源由本模块持有，调用方不得销毁。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        public void LoadAsync<T>(string key, Action<T> onLoaded, Action<string> onFailed = null)
            where T : UnityEngine.Object
        {
            if (onLoaded == null)
            {
                throw new ArgumentNullException(nameof(onLoaded));
            }

            if (string.IsNullOrEmpty(key))
            {
                Fail(onFailed, "资源键不能为空");
                return;
            }

            if (_isShutdown)
            {
                Fail(onFailed, "资源模块已关闭");
                return;
            }

            AssetEntry entry;
            if (_entries.TryGetValue(key, out entry))
            {
                if (entry.Asset != null)
                {
                    entry.RefCount++;
                    entry.IdleSince = -1d;
                    new ResourceLoadListener<T>(onLoaded, onFailed).OnLoaded(entry.Asset);
                    return;
                }

                if (entry.IsLoading)
                {
                    entry.RefCount++;
                    entry.PendingRefs++;
                    entry.IdleSince = -1d;
                    AddListener(entry, new ResourceLoadListener<T>(onLoaded, onFailed));
                    return;
                }

                // 资源在外部被销毁或卸载了：释放旧租约后重新加载。
                if (entry.Lease != null)
                {
                    entry.Lease.Release();
                    entry.Lease = null;
                }

                entry.Asset = null;
                entry.IdleSince = -1d;
            }
            else
            {
                entry = new AssetEntry(key);
                entry.Listeners = new List<IResourceLoadListener>(2);
                entry.IdleSince = -1d;
                _entries.Add(key, entry);
            }

            entry.RefCount++;
            entry.PendingRefs++;
            entry.IdleSince = -1d;
            AddListener(entry, new ResourceLoadListener<T>(onLoaded, onFailed));
            StartAsyncLoad<T>(entry);
        }

        /// <summary>
        /// 异步加载任意类型的 Unity 资源，包括贴图、材质、音频、文本、动画、ScriptableObject 等。
        /// 成功后持有一个引用，调用方必须 <see cref="Release"/>。
        /// </summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onLoaded">成功回调，不得为 null。资源由本模块持有，调用方不得销毁。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        public void LoadAnyAsync(string key, Action<UnityEngine.Object> onLoaded, Action<string> onFailed = null)
        {
            LoadAsync<UnityEngine.Object>(key, onLoaded, onFailed);
        }

        /// <summary>
        /// 同步加载资源，会阻塞主线程到加载结束，只能用于启动期或过场。成功时持有一个引用，
        /// 调用方必须 <see cref="Release"/>。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <returns>加载好的资源；失败、键为空或正在异步加载时返回 null。</returns>
        public T Load<T>(string key)
            where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(key))
            {
                Log.Warning("同步加载资源失败：资源键为空");
                return null;
            }

            if (_isShutdown)
            {
                Log.Warning("同步加载资源 {0} 失败：资源模块已关闭", key);
                return null;
            }

            AssetEntry entry;
            if (_entries.TryGetValue(key, out entry))
            {
                if (entry.Asset != null)
                {
                    T cached = entry.Asset as T;
                    if (cached == null)
                    {
                        Log.Error("资源 {0} 的类型不是 {1}", key, typeof(T).Name);
                        return null;
                    }

                    entry.RefCount++;
                    entry.IdleSince = -1d;
                    return cached;
                }

                Log.Warning("资源 {0} 正在异步加载，不能同步取用；先等 LoadAsync 回调", key);
                return null;
            }

            IResourceLease lease = _backend.Load<T>(key);
            if (lease == null || lease.Asset == null)
            {
                string error = lease == null ? "后端没有返回租约" : lease.Error;
                if (lease != null)
                {
                    lease.Release();
                }

                Log.Error("同步加载资源 {0} 失败：{1}", key, error);
                return null;
            }

            T asset = lease.Asset as T;
            if (asset == null)
            {
                lease.Release();
                Log.Error("资源 {0} 的类型不是 {1}", key, typeof(T).Name);
                return null;
            }

            entry = new AssetEntry(key);
            entry.Asset = asset;
            entry.Lease = lease;
            entry.RefCount = 1;
            entry.IdleSince = -1d;
            _entries.Add(key, entry);
            return asset;
        }

        /// <summary>同步加载任意 Unity 资源，阻塞主线程，只能用于启动期或过场。成功时持有一个引用。</summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <returns>加载好的资源；失败或键为空时返回 null。</returns>
        public UnityEngine.Object LoadAny(string key)
        {
            return Load<UnityEngine.Object>(key);
        }

        /// <summary>读取已经加载的资源，不加引用也不触发加载。热路径，不分配。</summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，可为 null。</param>
        /// <returns>已加载且类型匹配的资源；否则返回 null。</returns>
        public T Get<T>(string key)
            where T : UnityEngine.Object
        {
            if (key == null)
            {
                return null;
            }

            AssetEntry entry;
            if (!_entries.TryGetValue(key, out entry))
            {
                return null;
            }

            return entry.Asset as T;
        }

        /// <summary>
        /// 归还一个引用。计数减到 0 后按 <see cref="ResourceOptions.UnusedUnloadSeconds"/> 或
        /// <see cref="ResourceOptions.PoolUnusedUnloadSeconds"/> 延迟卸载；键不存在或已经关闭时是空操作。
        /// 热路径判断，卸载属于冷路径。
        /// </summary>
        /// <param name="key">资源键，可为 null。</param>
        public void Release(string key)
        {
            if (key == null)
            {
                return;
            }

            AssetEntry entry;
            if (!_entries.TryGetValue(key, out entry))
            {
                return;
            }

            // 有实例池时，池自己持有的一份引用不是业务引用；只有池引用也归零才算真正空闲。
            int reservedRefs = entry.Pool != null ? 1 : 0;
            if (entry.RefCount <= reservedRefs)
            {
                Log.Warning("释放资源 {0} 时引用计数已经归零，忽略这次释放", entry.Key);
                return;
            }

            entry.RefCount--;
            if (entry.RefCount > reservedRefs)
            {
                return;
            }

            MarkIdle(entry);
        }

        /// <summary>
        /// 预热一个资源：加载完成后立刻归还临时引用，让资源在空闲卸载窗口内保持可用。
        /// 只加载资源、不创建实例池；要预热预制体实例用 <see cref="PrewarmInstancesAsync"/>。属于冷路径。
        /// </summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onReady">预热完成的回调，参数是资源键，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        public void PrewarmAsync(string key, Action<string> onReady = null, Action<string> onFailed = null)
        {
            if (_isShutdown)
            {
                Fail(onFailed, "资源模块已关闭");
                return;
            }

            LoadAnyAsync(
                key,
                asset =>
                {
                    Release(key);
                    if (onReady != null)
                    {
                        onReady(key);
                    }
                },
                onFailed);
        }

        /// <summary>
        /// 用已经加载的预制体创建实例池并把缓存预热到目标数量，预热分帧进行，不阻塞主线程。属于冷路径。
        /// </summary>
        /// <param name="key">已经加载完成的预制体资源键。</param>
        /// <param name="count">目标缓存数量，必须大于等于 0。</param>
        /// <returns>已经排队或目标已满足返回 true；资源没加载、不是预制体或池创建失败返回 false。</returns>
        public bool SchedulePrewarmInstances(string key, int count)
        {
            if (_isShutdown || string.IsNullOrEmpty(key))
            {
                return false;
            }

            if (count < 0)
            {
                Log.Warning("预热实例 {0} 失败：目标数量不能为负数", key);
                return false;
            }

            AssetEntry entry;
            if (!_entries.TryGetValue(key, out entry) || entry.Asset == null)
            {
                Log.Warning("预热实例 {0} 失败：先 LoadAsync 或 Load 预制体", key);
                return false;
            }

            InstancePool pool = entry.Pool;
            if (pool == null)
            {
                pool = CreateInstancePool(entry, null);
                if (pool == null)
                {
                    return false;
                }
            }

            if (count == 0)
            {
                return true;
            }

            if (!EnsurePoolAlive(pool))
            {
                return false;
            }

            entry.IdleSince = -1d;
            bool scheduled = _pool.SchedulePrewarm<GameObject>(pool.Variant, count);
            if (!scheduled)
            {
                PoolInfo info = _pool.GetInfo(new PoolKey(typeof(GameObject), pool.Variant));
                scheduled = info.CachedCount >= count;
            }

            return scheduled;
        }

        /// <summary>
        /// 异步加载预制体并把实例池预热到目标数量：资源没加载时先加载，池创建后分帧预热，
        /// 完成后归还临时引用。属于冷路径。
        /// </summary>
        /// <param name="key">预制体资源键，不得为 null 或空字符串。</param>
        /// <param name="count">目标缓存数量，必须大于等于 0。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <param name="onReady">预热完成的回调，参数是资源键，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        public void PrewarmInstancesAsync(
            string key,
            int count,
            string poolName = null,
            Action<string> onReady = null,
            Action<string> onFailed = null)
        {
            if (count < 0)
            {
                Fail(onFailed, "预热实例数量不能为负数");
                return;
            }

            if (_isShutdown)
            {
                Fail(onFailed, "资源模块已关闭");
                return;
            }

            LoadAsync<GameObject>(
                key,
                prefab =>
                {
                    bool scheduled = false;
                    try
                    {
                        InstancePool pool = EnsureInstancePool(key, poolName);
                        scheduled = pool != null && EnsurePoolAlive(pool);
                        if (scheduled && count > 0)
                        {
                            scheduled = _pool.SchedulePrewarm<GameObject>(pool.Variant, count);
                            if (!scheduled)
                            {
                                PoolInfo info = _pool.GetInfo(new PoolKey(typeof(GameObject), pool.Variant));
                                scheduled = info.CachedCount >= count;
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        Log.Error(exception);
                        scheduled = false;
                    }
                    finally
                    {
                        // 无论建池和排预热是否成功，都归还这次加载持有的临时引用。
                        Release(key);
                    }

                    if (!scheduled)
                    {
                        Fail(onFailed, "创建实例池或预热实例失败：" + key);
                        return;
                    }

                    // 预热还没排完时不要开始空闲计时，避免大预热被池空闲回收打断。
                    if (_entries.TryGetValue(key, out AssetEntry warmEntry))
                    {
                        warmEntry.IdleSince = -1d;
                    }

                    if (onReady != null)
                    {
                        onReady(key);
                    }
                },
                onFailed);
        }

        /// <summary>
        /// 用已经加载的预制体创建一个实例，优先复用池里的缓存。第一次调用会创建实例池并持有资源引用。
        /// 借出的实例从池根节点移到 <paramref name="parent"/>；父节点为 null 时移到当前激活场景根，
        /// 不再挂在 <c>DontDestroyOnLoad</c> 下。属于冷路径。
        /// </summary>
        /// <param name="key">已经加载完成的预制体资源键。</param>
        /// <param name="parent">挂载父节点，可为 null；为 null 时挂到当前激活场景根。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。一个资源键只对应一个池。</param>
        /// <returns>可用的实例；资源未加载或不是 GameObject 时返回 null 并写 Warning。</returns>
        public GameObject Instantiate(string key, Transform parent = null, string poolName = null)
        {
            if (_isShutdown)
            {
                Log.Warning("创建实例 {0} 失败：资源模块已关闭", key);
                return null;
            }

            if (string.IsNullOrEmpty(key))
            {
                Log.Warning("创建实例失败：资源键为空");
                return null;
            }

            AssetEntry entry;
            if (!_entries.TryGetValue(key, out entry) || entry.Asset == null)
            {
                Log.Warning("创建实例 {0} 失败：资源还没加载，先 LoadAsync 或 Load 再创建", key);
                return null;
            }

            InstancePool pool = entry.Pool;
            if (pool == null)
            {
                pool = CreateInstancePool(entry, poolName);
                if (pool == null)
                {
                    return null;
                }
            }
            else if (!string.IsNullOrEmpty(poolName) && pool.PoolName != poolName)
            {
                Log.Warning(
                    "创建实例 {0} 使用的池名 {1} 和已存在的池 {2} 不一致，沿用已存在的池",
                    key,
                    poolName,
                    pool.PoolName);
            }

            // 池可能被外部 DestroyAll 或关闭流程销毁；先确认还在，否则按原来的工厂重新注册。
            if (!EnsurePoolAlive(pool))
            {
                Log.Warning("创建实例 {0} 失败：实例池已经销毁且无法重建", key);
                return null;
            }

            GameObject instance = _pool.Rent<GameObject>(pool.Variant);
            if (instance == null)
            {
                Log.Error("创建实例 {0} 失败：对象池没有返回实例", key);
                return null;
            }

            // 实例创建在 DontDestroyOnLoad 的池根节点下，SetParent(null) 不会改变它所属的场景，
            // 所以没有父节点时必须显式移到当前激活场景，否则借出的对象会跨场景常驻。
            instance.transform.SetParent(parent, false);
            if (parent == null)
            {
                UnityEngine.SceneManagement.Scene activeScene = SceneManager.GetActiveScene();
                if (activeScene.IsValid())
                {
                    SceneManager.MoveGameObjectToScene(instance, activeScene);
                }
            }

            pool.Pose.Apply(instance.transform);
            instance.SetActive(true);
            entry.IdleSince = -1d;
            return instance;
        }

        /// <summary>
        /// 异步创建实例：资源未加载时先加载，再走实例池，成功后归还临时引用。
        /// 适合界面和运行期生成对象，不阻塞主线程。
        /// </summary>
        /// <param name="key">预制体资源键。</param>
        /// <param name="parent">挂载父节点，可为 null；为 null 时挂到当前激活场景根。</param>
        /// <param name="onInstantiated">成功回调，不得为 null。实例由调用方使用，结束时用 <see cref="ReturnInstance"/> 归还。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onInstantiated"/> 为 null。</exception>
        public void InstantiateAsync(
            string key,
            Transform parent,
            Action<GameObject> onInstantiated,
            Action<string> onFailed,
            string poolName = null)
        {
            if (onInstantiated == null)
            {
                throw new ArgumentNullException(nameof(onInstantiated));
            }

            LoadAsync<GameObject>(
                key,
                prefab =>
                {
                    GameObject instance = null;
                    try
                    {
                        instance = Instantiate(key, parent, poolName);
                    }
                    catch (Exception exception)
                    {
                        Log.Error(exception);
                    }
                    finally
                    {
                        // 实例池自己持有资源引用，这次加载的临时引用在实例化结束后归还。
                        Release(key);
                    }

                    if (instance == null)
                    {
                        if (onFailed != null)
                        {
                            onFailed("实例化 " + key + " 失败，详见资源模块日志");
                        }
                    }
                    else
                    {
                        onInstantiated(instance);
                    }
                },
                onFailed);
        }

        /// <summary>
        /// 把实例归还到池，实例被停用、恢复预制体的初始位置和尺寸并挂回该池的根节点，下次创建时复用。
        /// 属于热路径，正常路径不分配。
        /// </summary>
        /// <param name="instance">要归还的实例，可为 null；null 是空操作。</param>
        public void ReturnInstance(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            PooledObject tag;
            if (!instance.TryGetComponent(out tag) || tag == null)
            {
                Log.Warning("归还实例 {0} 失败：不是资源模块创建的实例，直接销毁", instance.name);
                UnityEngine.Object.Destroy(instance);
                return;
            }

            InstancePool pool;
            if (_isShutdown
                || !_pools.TryGetValue(tag.Key, out pool)
                || pool.Variant != tag.Variant)
            {
                Log.Warning("归还实例 {0} 失败：实例池已销毁，直接销毁实例", instance.name);
                UnityEngine.Object.Destroy(instance);
                return;
            }

            AssetEntry entry;
            if (!_entries.TryGetValue(tag.Key, out entry) || !EnsurePoolAlive(pool))
            {
                Log.Warning("归还实例 {0} 失败：实例池已经销毁且无法重建，直接销毁实例", instance.name);
                UnityEngine.Object.Destroy(instance);
                return;
            }

            _pool.Return<GameObject>(instance, pool.Variant);
            entry.IdleSince = _totalSeconds;
        }

        /// <summary>销毁某个预制体的全部缓存实例，保留池和资源引用。属于冷路径。</summary>
        /// <param name="key">预制体资源键。</param>
        /// <returns>实际销毁的缓存实例数量；没有实例池时返回 0。</returns>
        public int ClearInstances(string key)
        {
            if (key == null)
            {
                return 0;
            }

            InstancePool pool;
            if (!_pools.TryGetValue(key, out pool))
            {
                return 0;
            }

            int cleared = _pool.Clear(new PoolKey(typeof(GameObject), pool.Variant));
            AssetEntry entry;
            if (cleared > 0
                && _entries.TryGetValue(key, out entry)
                && entry.RefCount <= (entry.Pool != null ? 1 : 0))
            {
                entry.IdleSince = _totalSeconds;
            }

            return cleared;
        }

        /// <summary>
        /// 销毁某个预制体的实例池并归还池持有的资源引用，同时销毁该池在 <c>PoolSystem</c> 下的根节点。
        /// 还有实例借出时拒绝销毁并写 Warning。属于冷路径。
        /// </summary>
        /// <param name="key">预制体资源键。</param>
        /// <returns>池被销毁时返回 true；没有池或仍有借出实例时返回 false。</returns>
        public bool DestroyInstancePool(string key)
        {
            if (key == null)
            {
                return false;
            }

            InstancePool pool;
            if (!_pools.TryGetValue(key, out pool))
            {
                return false;
            }

            PoolKey poolKey = new PoolKey(typeof(GameObject), pool.Variant);
            PoolInfo info;
            PoolDestroyResult result = _pool.DestroyPool(poolKey, out info);
            if (result == PoolDestroyResult.InUse)
            {
                Log.Warning(
                    "销毁预制体 {0} 的实例池失败：还有 {1} 个实例借出，先全部归还",
                    key,
                    info.RentedCount);
                return false;
            }

            if (result == PoolDestroyResult.NotFound)
            {
                // 池已经被外部 DestroyAll 或关闭流程销毁，这里只清理本模块的账本和池根节点。
                Log.Warning("预制体 {0} 的实例池已经不存在，清理资源模块记录", key);
            }

            _pools.Remove(key);
            _hierarchy.ReleasePoolRoot(pool.PoolName);

            AssetEntry entry;
            if (_entries.TryGetValue(key, out entry))
            {
                entry.Pool = null;
                if (entry.RefCount > 0)
                {
                    entry.RefCount--;
                }

                if (entry.RefCount <= 0)
                {
                    MarkIdle(entry);
                }
            }

            return true;
        }

        /// <summary>
        /// 立即清理所有没有引用的资源：普通资源直接卸载，预制体池在没有借出实例时销毁。
        /// 属于冷路径，可能一次释放较多内存，不要在每帧调用。
        /// </summary>
        /// <param name="unloadUnusedAssets">
        /// true 时在清理后调用一次 <see cref="Resources.UnloadUnusedAssets"/>，把已经不可达的原生对象也回收。
        /// </param>
        /// <returns>实际移除的资源条目数量。</returns>
        public int TrimUnused(bool unloadUnusedAssets = true)
        {
            if (_isShutdown)
            {
                return 0;
            }

            _unloadBuffer.Clear();
            foreach (KeyValuePair<string, AssetEntry> pair in _entries)
            {
                AssetEntry entry = pair.Value;
                if (entry.Asset == null || entry.IsLoading || entry.RefCount > (entry.Pool != null ? 1 : 0))
                {
                    continue;
                }

                if (entry.Pool != null)
                {
                    PoolInfo info = _pool.GetInfo(new PoolKey(typeof(GameObject), entry.Pool.Variant));
                    if (info.RentedCount > 0 || info.PendingPrewarm > 0)
                    {
                        continue;
                    }
                }

                _unloadBuffer.Add(entry);
            }

            int removed = 0;
            for (int i = 0; i < _unloadBuffer.Count; i++)
            {
                AssetEntry entry = _unloadBuffer[i];
                if (entry.Pool != null)
                {
                    if (DestroyInstancePool(entry.Key))
                    {
                        RemoveEntryIfUnused(entry);
                        removed++;
                    }
                }
                else
                {
                    RemoveEntry(entry);
                    removed++;
                }
            }

            _unloadBuffer.Clear();

            if (removed > 0 && unloadUnusedAssets)
            {
                Resources.UnloadUnusedAssets();
            }

            return removed;
        }

        /// <summary>
        /// 推进空闲卸载计时：普通资源引用归零满 <see cref="ResourceOptions.UnusedUnloadSeconds"/> 后卸载；
        /// 预制体池没有借出实例且空闲满 <see cref="ResourceOptions.PoolUnusedUnloadSeconds"/> 后销毁并释放预制体。
        /// 由 <c>UnityRuntimeBootstrap</c> 每拍调用，业务不调用。热路径，正常路径不分配；
        /// 只有真正卸载时销毁对象。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量秒数；负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            if (_isShutdown)
            {
                return;
            }

            if (!(deltaSeconds > 0d) || double.IsInfinity(deltaSeconds))
            {
                deltaSeconds = 0d;
            }

            _totalSeconds += deltaSeconds;

            double assetIdle = _options.UnusedUnloadSeconds;
            double poolIdle = _options.PoolUnusedUnloadSeconds;
            if (assetIdle < 0d && poolIdle < 0d)
            {
                return;
            }

            _unloadBuffer.Clear();
            foreach (KeyValuePair<string, AssetEntry> pair in _entries)
            {
                AssetEntry entry = pair.Value;
                if (entry.Asset == null || entry.IsLoading)
                {
                    entry.IdleSince = -1d;
                    continue;
                }

                if (entry.RefCount > (entry.Pool != null ? 1 : 0))
                {
                    entry.IdleSince = -1d;
                    continue;
                }

                if (entry.IdleSince < 0d)
                {
                    entry.IdleSince = _totalSeconds;
                    continue;
                }

                double idleSeconds = _totalSeconds - entry.IdleSince;
                if (entry.Pool != null)
                {
                    if (poolIdle < 0d || idleSeconds < poolIdle)
                    {
                        continue;
                    }

                    PoolInfo info = _pool.GetInfo(new PoolKey(typeof(GameObject), entry.Pool.Variant));
                    if (info.RentedCount > 0 || info.PendingPrewarm > 0)
                    {
                        entry.IdleSince = _totalSeconds;
                        continue;
                    }

                    _unloadBuffer.Add(entry);
                }
                else
                {
                    if (assetIdle < 0d || idleSeconds < assetIdle)
                    {
                        continue;
                    }

                    _unloadBuffer.Add(entry);
                }
            }

            for (int i = 0; i < _unloadBuffer.Count; i++)
            {
                AssetEntry entry = _unloadBuffer[i];
                if (entry.Pool != null)
                {
                    if (DestroyInstancePool(entry.Key))
                    {
                        RemoveEntryIfUnused(entry);
                    }
                }
                else
                {
                    RemoveEntry(entry);
                }
            }

            _unloadBuffer.Clear();
        }

        /// <summary>
        /// 关闭模块：清空全部实例缓存，尽量销毁实例池，释放所有资源租约，最后销毁本模块创建的池层级。
        /// 还有实例借出时池保持不动，租约仍会释放，借出的实例由场景卸载或进程退出回收。
        /// 重复调用是空操作，只由 <c>UnityRuntimeBootstrap</c> 调用。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;

            foreach (KeyValuePair<string, InstancePool> pair in _pools)
            {
                PoolKey poolKey = new PoolKey(typeof(GameObject), pair.Value.Variant);
                _pool.Clear(poolKey);
                _pool.DestroyPool(poolKey, out _);
                _hierarchy.ReleasePoolRoot(pair.Value.PoolName);
            }

            _pools.Clear();

            foreach (KeyValuePair<string, AssetEntry> pair in _entries)
            {
                AssetEntry entry = pair.Value;
                entry.Asset = null;
                entry.IdleSince = -1d;
                if (entry.Listeners != null)
                {
                    entry.Listeners.Clear();
                }

                if (entry.Lease != null)
                {
                    entry.Lease.Release();
                    entry.Lease = null;
                }
            }

            _entries.Clear();
            _unloadBuffer.Clear();

            if (_ownsHierarchy)
            {
                _hierarchy.Destroy();
            }
        }

        /// <summary>
        /// 取已经加载的预制体对应的实例池，没有时创建。池名称和已存在的池不一致时写 Warning 并沿用旧池。
        /// 属于冷路径。
        /// </summary>
        /// <param name="key">预制体资源键。</param>
        /// <param name="poolName">调用方指定的池名称，可为 null。</param>
        /// <returns>实例池；资源条目不存在或无法创建时返回 null。</returns>
        private InstancePool EnsureInstancePool(string key, string poolName)
        {
            AssetEntry entry;
            if (!_entries.TryGetValue(key, out entry) || entry.Asset == null)
            {
                return null;
            }

            if (entry.Pool != null)
            {
                if (!string.IsNullOrEmpty(poolName) && entry.Pool.PoolName != poolName)
                {
                    Log.Warning(
                        "资源 {0} 已使用池名 {1}，忽略新的池名 {2}",
                        key,
                        entry.Pool.PoolName,
                        poolName);
                }

                return entry.Pool;
            }

            return CreateInstancePool(entry, poolName);
        }

        /// <summary>
        /// 为一个预制体创建实例池并持有一个资源引用，同时在 <c>PoolSystem</c> 下创建按名称命名的根节点。
        /// 工厂和三个回调只在这里创建一次，属于冷路径。
        /// </summary>
        /// <param name="entry">已经加载完成的资源条目。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <returns>创建好的实例池；资源不是 GameObject 或注册失败时返回 null。</returns>
        private InstancePool CreateInstancePool(AssetEntry entry, string poolName)
        {
            GameObject prefab = entry.Asset as GameObject;
            if (prefab == null)
            {
                Log.Error("资源 {0} 不是 GameObject，不能创建实例", entry.Key);
                return null;
            }

            string resolvedName = string.IsNullOrEmpty(poolName) ? entry.Key : poolName;
            bool isRectTransform = prefab.GetComponent<RectTransform>() != null;
            Transform root = _hierarchy.GetPoolRoot(resolvedName, isRectTransform);
            if (root == null)
            {
                Log.Error("资源 {0} 创建池根节点失败：资源层级已销毁", entry.Key);
                return null;
            }

            int variant = _nextVariant;
            _nextVariant++;
            PrefabPose pose = new PrefabPose(prefab.transform);
            InstancePool pool = new InstancePool(
                entry.Key,
                resolvedName,
                variant,
                prefab,
                root,
                isRectTransform,
                pose);

            PoolOptions options = CreatePoolOptions(resolvedName);

            if (!_pool.Register<GameObject>(variant, CreateLifecycle(pool), options))
            {
                _hierarchy.ReleasePoolRoot(resolvedName);
                Log.Warning("预制体 {0} 的实例池注册失败，检查对象池上限和是否已关闭", entry.Key);
                return null;
            }

            entry.Pool = pool;
            entry.RefCount++;
            entry.IdleSince = -1d;
            _pools.Add(entry.Key, pool);
            return pool;
        }

        /// <summary>
        /// 确认实例池仍然注册在对象池服务里。池被外部 <c>DestroyAll</c> 或关闭流程销毁后，
        /// 重新按原来的变体号和工厂注册一次，避免对象池自动创建出没有预制体工厂的默认池。
        /// 属于冷路径，只在池缺失时分配生命周期和配置。
        /// </summary>
        /// <param name="pool">要检查的实例池，不得为 null。</param>
        /// <returns>池可用（原本存在或重建成功）返回 true；模块已关闭或重建失败返回 false。</returns>
        private bool EnsurePoolAlive(InstancePool pool)
        {
            PoolKey poolKey = new PoolKey(typeof(GameObject), pool.Variant);
            if (_pool.GetInfo(poolKey).State != PoolState.None)
            {
                return true;
            }

            if (_isShutdown)
            {
                return false;
            }

            PoolOptions options = CreatePoolOptions(pool.PoolName);
            if (!_pool.Register<GameObject>(pool.Variant, CreateLifecycle(pool), options))
            {
                Log.Warning("资源 {0} 的实例池重建失败：对象池服务已关闭或达到数量上限", pool.Key);
                return false;
            }

            Log.Info("资源 {0} 的实例池被外部销毁，已按原工厂重建", pool.Key);
            return true;
        }

        /// <summary>
        /// 构建实例池的对象池生命周期：工厂实例化预制体，归还时恢复姿态并挂回池根节点，
        /// 销毁时 <see cref="UnityEngine.Object.Destroy"/> 实例。只在创建或重建池时调用，属于冷路径。
        /// </summary>
        /// <param name="pool">实例池信息，不得为 null。闭包只捕获这一个引用。</param>
        /// <returns>可用于注册的对象池生命周期。</returns>
        private PoolItemLifecycle<GameObject> CreateLifecycle(InstancePool pool)
        {
            return new PoolItemLifecycle<GameObject>(
                () => CreateInstance(pool),
                null,
                instance => OnReturnInstance(pool, instance),
                instance =>
                {
                    if (instance != null)
                    {
                        UnityEngine.Object.Destroy(instance);
                    }
                });
        }

        /// <summary>
        /// 构建实例池的对象池配置：上限、空闲清空时间和诊断名称。只在创建或重建池时调用，属于冷路径。
        /// </summary>
        /// <param name="poolName">对象池名称，不得为 null，只用于诊断名称拼接。</param>
        /// <returns>对象池配置。</returns>
        private PoolOptions CreatePoolOptions(string poolName)
        {
            return new PoolOptions(
                _options.MaxInstancesPerPrefab,
                _options.InstanceIdleClearSeconds,
                _options.InitialInstanceCapacity,
                "Unity.Resource:" + poolName);
        }

        /// <summary>
        /// 实例池的创建工厂：实例化预制体、挂上 <see cref="PooledObject"/>、恢复预制体的初始位置和尺寸，
        /// 然后停用。只在池缓存为空且需要新实例时调用，属于冷路径。
        /// </summary>
        /// <param name="pool">实例所属的池信息。</param>
        /// <returns>新实例，交给对象池持有。</returns>
        private GameObject CreateInstance(InstancePool pool)
        {
            GameObject instance = UnityEngine.Object.Instantiate(pool.Prefab, pool.Root, false);
            PooledObject tag;
            if (!instance.TryGetComponent(out tag) || tag == null)
            {
                tag = instance.AddComponent<PooledObject>();
            }

            tag.Bind(pool.Key, pool.PoolName, pool.Variant);
            pool.Pose.Apply(instance.transform);
            instance.SetActive(false);
            return instance;
        }

        /// <summary>
        /// 归还回调：停用实例、重新挂到池根节点并恢复预制体初始位置和尺寸。由对象池在归还时调用，
        /// 只在 Unity 主线程执行。
        /// </summary>
        /// <param name="pool">实例所属的池信息。</param>
        /// <param name="instance">被归还的实例，可为 null。</param>
        private static void OnReturnInstance(InstancePool pool, GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            instance.SetActive(false);
            Transform root = pool.Root;
            if (root != null)
            {
                instance.transform.SetParent(root, false);
            }

            pool.Pose.Apply(instance.transform);
        }

        /// <summary>
        /// 发起一次后端异步加载，把结果写回条目并派发等待中的回调。只在条目没有加载中时调用一次。
        /// 后端抛异常时按失败处理，不留悬挂条目。
        /// </summary>
        /// <typeparam name="T">资源类型。</typeparam>
        /// <param name="entry">目标条目。</param>
        private void StartAsyncLoad<T>(AssetEntry entry)
            where T : UnityEngine.Object
        {
            entry.IsLoading = true;
            try
            {
                entry.Lease = _backend.LoadAsync<T>(
                    entry.Key,
                    asset => OnAssetLoaded(entry, asset),
                    error => OnAssetFailed(entry, error));
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                entry.IsLoading = false;
                OnAssetFailed(entry, exception.Message);
            }
        }

        /// <summary>
        /// 加载成功：保存资源和租约，清掉等待计数，按注册顺序派发全部成功回调。
        /// 只在 Unity 主线程由后端回调。
        /// </summary>
        /// <param name="entry">完成的条目。</param>
        /// <param name="asset">加载好的资源，不得为 null。</param>
        private void OnAssetLoaded(AssetEntry entry, UnityEngine.Object asset)
        {
            entry.IsLoading = false;
            entry.Asset = asset;
            entry.PendingRefs = 0;
            entry.IdleSince = entry.RefCount > 0 ? -1d : _totalSeconds;

            List<IResourceLoadListener> listeners = entry.Listeners;
            if (listeners == null)
            {
                return;
            }

            for (int i = 0; i < listeners.Count; i++)
            {
                listeners[i].OnLoaded(asset);
            }

            listeners.Clear();
        }

        /// <summary>
        /// 加载失败：释放等待中的引用、移除条目并按注册顺序派发失败回调；条目没有其它引用时释放租约。
        /// 只在 Unity 主线程由后端回调。
        /// </summary>
        /// <param name="entry">失败的条目。</param>
        /// <param name="error">失败原因，可为 null。</param>
        private void OnAssetFailed(AssetEntry entry, string error)
        {
            entry.IsLoading = false;
            entry.RefCount -= entry.PendingRefs;
            if (entry.RefCount < 0)
            {
                entry.RefCount = 0;
            }

            entry.PendingRefs = 0;
            entry.IdleSince = -1d;

            List<IResourceLoadListener> listeners = entry.Listeners;
            entry.Listeners = null;
            if (entry.RefCount <= 0 && entry.Pool == null)
            {
                RemoveEntry(entry);
            }

            Log.Error("加载资源 {0} 失败：{1}", entry.Key, error);

            if (listeners == null)
            {
                return;
            }

            for (int i = 0; i < listeners.Count; i++)
            {
                listeners[i].OnFailed(error);
            }

            listeners.Clear();
        }

        /// <summary>
        /// 给条目挂一个等待回调。多个并发加载共享同一个条目和同一个后端句柄。
        /// </summary>
        /// <param name="entry">等待中的条目。</param>
        /// <param name="listener">回调，不得为 null。条目只保存引用。</param>
        private static void AddListener(AssetEntry entry, IResourceLoadListener listener)
        {
            if (entry.Listeners == null)
            {
                entry.Listeners = new List<IResourceLoadListener>(2);
            }

            entry.Listeners.Add(listener);
        }

        /// <summary>
        /// 标记条目进入空闲状态：没有实例池且延迟卸载为 0 时立刻移除；否则只记下开始时间，
        /// 交给 <see cref="Tick"/> 到点卸载。引用计数已经归零才调用。
        /// </summary>
        /// <param name="entry">引用计数已经归零的条目，不得为 null。</param>
        private void MarkIdle(AssetEntry entry)
        {
            if (entry.Pool == null)
            {
                if (_options.UnusedUnloadSeconds == 0d)
                {
                    RemoveEntry(entry);
                    return;
                }

                entry.IdleSince = _options.UnusedUnloadSeconds > 0d ? _totalSeconds : -1d;
                return;
            }

            entry.IdleSince = _options.PoolUnusedUnloadSeconds >= 0d ? _totalSeconds : -1d;
        }

        /// <summary>
        /// 在确认实例池已经销毁后，把不再被引用的资源条目一并移除并释放租约。
        /// 只供模块内部的自动卸载和立即清理使用，避免预制体在池销毁后再多留一个空闲窗口。
        /// </summary>
        /// <param name="entry">刚销毁了实例池的条目，不得为 null。</param>
        private void RemoveEntryIfUnused(AssetEntry entry)
        {
            if (entry.Pool != null || entry.RefCount > 0 || entry.Asset == null)
            {
                return;
            }

            RemoveEntry(entry);
        }

        /// <summary>
        /// 从查找表移除条目并释放租约。调用前必须确认没有实例池、引用计数已经归零。
        /// </summary>
        /// <param name="entry">要移除的条目。</param>
        private void RemoveEntry(AssetEntry entry)
        {
            if (entry.Pool != null)
            {
                return;
            }

            _entries.Remove(entry.Key);
            entry.Asset = null;
            entry.IsLoading = false;
            entry.PendingRefs = 0;
            entry.IdleSince = -1d;
            if (entry.Listeners != null)
            {
                entry.Listeners.Clear();
                entry.Listeners = null;
            }

            if (entry.Lease != null)
            {
                entry.Lease.Release();
                entry.Lease = null;
            }
        }

        /// <summary>
        /// 调用失败回调并记录日志。加载参数非法或模块已关闭时使用，不抛异常。
        /// </summary>
        /// <param name="onFailed">调用方提供的失败回调，可为 null。</param>
        /// <param name="error">失败原因，不得为 null。</param>
        private static void Fail(Action<string> onFailed, string error)
        {
            Log.Warning("资源加载失败：{0}", error);
            if (onFailed != null)
            {
                onFailed(error);
            }
        }

        /// <summary>
        /// 一个资源键的加载状态。包含后端租约、已加载资源、引用计数、等待中的引用、实例池和空闲计时。
        /// 由 <see cref="ResourceModule"/> 独占，卸载时整体丢弃。
        /// </summary>
        private sealed class AssetEntry
        {
            /// <summary>资源键。条目创建时写入，移除时随条目一起丢弃。</summary>
            public readonly string Key;

            /// <summary>后端加载租约；同步加载后立刻有值，异步加载在发起后写入。</summary>
            public IResourceLease Lease;

            /// <summary>已经加载的资源；加载中或失败时为 null。</summary>
            public UnityEngine.Object Asset;

            /// <summary>引用计数，包含等待中的引用和实例池持有的引用。</summary>
            public int RefCount;

            /// <summary>已经计入引用计数、但还没有收到结果的引用数量。失败时整体扣减。</summary>
            public int PendingRefs;

            /// <summary>是否正在异步加载。防止同一个键重复发起后端加载。</summary>
            public bool IsLoading;

            /// <summary>预制体的实例池；不是预制体或还没创建实例时为 null。</summary>
            public InstancePool Pool;

            /// <summary>等待加载结果的回调列表。全部回调派发后清空，失败时整个列表丢弃。</summary>
            public List<IResourceLoadListener> Listeners;

            /// <summary>
            /// 引用计数归零时刻的模块累计秒数。小于 0 表示不在空闲等待中；由 <see cref="Tick"/> 读取。
            /// </summary>
            public double IdleSince;

            /// <summary>创建一个空条目。</summary>
            /// <param name="key">资源键，不得为 null。条目只保存引用。</param>
            public AssetEntry(string key)
            {
                Key = key;
                IdleSince = -1d;
            }
        }

        /// <summary>
        /// 一个预制体的实例池信息。保存资源键、对象池名称和变体、预制体引用、池根节点以及预制体初始姿态，
        /// 供工厂、归还路径和空闲卸载共用。由 <see cref="ResourceModule"/> 独占，销毁实例池时移除。
        /// </summary>
        private sealed class InstancePool
        {
            /// <summary>预制体资源键。创建实例时写入 <see cref="PooledObject"/>。</summary>
            public readonly string Key;

            /// <summary>对象池名称，对应 <c>PoolSystem</c> 下的根节点名称。</summary>
            public readonly string PoolName;

            /// <summary>对象池变体编号，同一个 GameObject 类型下唯一。</summary>
            public readonly int Variant;

            /// <summary>实例化用的预制体。资源引用由条目持有，本类型不释放。</summary>
            public readonly GameObject Prefab;

            /// <summary>池根节点。归还时实例挂回这里；层级销毁后可能为 null。</summary>
            public readonly Transform Root;

            /// <summary>池根节点是否是 RectTransform，诊断用。</summary>
            public readonly bool IsRectTransform;

            /// <summary>预制体根节点的初始位置、旋转、缩放和矩形锚点，借出和归还时恢复。</summary>
            public readonly PrefabPose Pose;

            /// <summary>创建一个实例池信息。</summary>
            /// <param name="key">预制体资源键。</param>
            /// <param name="poolName">对象池名称。</param>
            /// <param name="variant">对象池变体编号。</param>
            /// <param name="prefab">预制体，不得为 null。</param>
            /// <param name="root">池根节点，不得为 null。</param>
            /// <param name="isRectTransform">池根节点是否是 RectTransform。</param>
            /// <param name="pose">预制体初始姿态，不得为 null。</param>
            public InstancePool(
                string key,
                string poolName,
                int variant,
                GameObject prefab,
                Transform root,
                bool isRectTransform,
                PrefabPose pose)
            {
                Key = key;
                PoolName = poolName;
                Variant = variant;
                Prefab = prefab;
                Root = root;
                IsRectTransform = isRectTransform;
                Pose = pose;
            }
        }

        /// <summary>
        /// 预制体根节点的初始姿态，位于 Unity 层。普通预制体记录局部位置、旋转和缩放；
        /// UI 预制体还记录锚点、轴心、尺寸和锚定位置，避免多次借出归还后锚点漂移。
        /// 由 <see cref="ResourceModule"/> 在创建池时分配一次，之后只读。
        /// </summary>
        private sealed class PrefabPose
        {
            /// <summary>预制体根节点是否是 RectTransform。</summary>
            private readonly bool _isRectTransform;

            /// <summary>普通 Transform 的局部位置。</summary>
            private readonly Vector3 _localPosition;

            /// <summary>局部旋转，普通和 UI 共用。</summary>
            private readonly Quaternion _localRotation;

            /// <summary>局部缩放，普通和 UI 共用。</summary>
            private readonly Vector3 _localScale;

            /// <summary>UI 锚点最小值。</summary>
            private readonly Vector2 _anchorMin;

            /// <summary>UI 锚点最大值。</summary>
            private readonly Vector2 _anchorMax;

            /// <summary>UI 轴心。</summary>
            private readonly Vector2 _pivot;

            /// <summary>UI 尺寸增量。</summary>
            private readonly Vector2 _sizeDelta;

            /// <summary>UI 锚定位置，保留 Z 轴。</summary>
            private readonly Vector3 _anchoredPosition3D;

            /// <summary>
            /// 从预制体根节点读取初始姿态。只在创建实例池时调用一次，属于冷路径。
            /// </summary>
            /// <param name="source">预制体根节点，不得为 null。本类型只复制值。</param>
            public PrefabPose(Transform source)
            {
                _isRectTransform = source is RectTransform;
                _localPosition = source.localPosition;
                _localRotation = source.localRotation;
                _localScale = source.localScale;

                RectTransform rect = source as RectTransform;
                if (rect != null)
                {
                    _anchorMin = rect.anchorMin;
                    _anchorMax = rect.anchorMax;
                    _pivot = rect.pivot;
                    _sizeDelta = rect.sizeDelta;
                    _anchoredPosition3D = rect.anchoredPosition3D;
                }
            }

            /// <summary>
            /// 把初始姿态写回实例根节点。UI 实例按锚点、轴心、尺寸和锚定位置的顺序恢复，避免先写位置
            /// 再改锚点导致偏移；普通实例写回局部位置、旋转和缩放。
            /// </summary>
            /// <param name="target">实例根节点，不得为 null。本方法只改 Transform，不持有它。</param>
            public void Apply(Transform target)
            {
                RectTransform rect = target as RectTransform;
                if (_isRectTransform && rect != null)
                {
                    rect.anchorMin = _anchorMin;
                    rect.anchorMax = _anchorMax;
                    rect.pivot = _pivot;
                    rect.sizeDelta = _sizeDelta;
                    rect.anchoredPosition3D = _anchoredPosition3D;
                    rect.localRotation = _localRotation;
                    rect.localScale = _localScale;
                    return;
                }

                target.localPosition = _localPosition;
                target.localRotation = _localRotation;
                target.localScale = _localScale;
            }
        }

        /// <summary>
        /// 加载结果回调的最小接口。按资源类型泛型化，避免资源模块为每种类型写一套等待逻辑。
        /// </summary>
        private interface IResourceLoadListener
        {
            /// <summary>收到资源时调用。只在 Unity 主线程。</summary>
            /// <param name="asset">加载好的资源，不得为 null。</param>
            void OnLoaded(UnityEngine.Object asset);

            /// <summary>加载失败时调用。只在 Unity 主线程。</summary>
            /// <param name="error">失败原因，可为 null。</param>
            void OnFailed(string error);
        }

        /// <summary>
        /// 带类型的加载回调。把 <see cref="UnityEngine.Object"/> 转成调用方请求的类型，
        /// 类型不匹配时走失败回调。
        /// </summary>
        /// <typeparam name="T">调用方请求的资源类型。</typeparam>
        private sealed class ResourceLoadListener<T> : IResourceLoadListener
            where T : UnityEngine.Object
        {
            /// <summary>成功回调。由调用方创建，本类型只保存引用。</summary>
            private readonly Action<T> _onLoaded;

            /// <summary>失败回调，可为 null。</summary>
            private readonly Action<string> _onFailed;

            /// <summary>打包一次加载的两个回调。</summary>
            /// <param name="onLoaded">成功回调，不得为 null。</param>
            /// <param name="onFailed">失败回调，可为 null。</param>
            public ResourceLoadListener(Action<T> onLoaded, Action<string> onFailed)
            {
                _onLoaded = onLoaded;
                _onFailed = onFailed;
            }

            /// <summary>把资源转成 <typeparamref name="T"/> 后回调；类型不匹配时走失败回调。</summary>
            /// <param name="asset">加载好的资源。</param>
            public void OnLoaded(UnityEngine.Object asset)
            {
                T typed = asset as T;
                if (typed == null)
                {
                    OnFailed("资源类型不是 " + typeof(T).Name);
                    return;
                }

                _onLoaded(typed);
            }

            /// <summary>转发失败原因。</summary>
            /// <param name="error">失败原因，可为 null。</param>
            public void OnFailed(string error)
            {
                if (_onFailed != null)
                {
                    _onFailed(error);
                }
            }
        }
    }
}
