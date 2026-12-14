using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Unity.Resource;
using UnityEngine;
using UnityEngine.UI;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// Unity 界面模块，位于 Unity 层。绑定 <c>GameFramework.prefab</c> 里 <c>UISystem</c> 下的七个层级 Canvas，
    /// 读取同节点上的 <see cref="UISystemSettings"/> 作为层级分辨率配置（没有时退回 <see cref="UIOptions"/>），
    /// 按资源键打开、关闭和缓存视图，并维护打开顺序、子视图和常驻 MVC。
    /// <para>
    /// 职责：层级查找与补建、预制体实例化、视图生命周期推进、缓存到期卸载、子视图树、Lua 桥安装。
    /// 资源加载和实例复用交给 <see cref="IResourceService"/>，Lua 生命周期交给 <see cref="IUILuaBridge"/>。
    /// </para>
    /// <para>
    /// 寿命与分配：模块、字典、层级数组和缓存列表在构造时一次分配，属于启动期长生命；打开和关闭属于冷路径，
    /// 允许分配；<see cref="Tick"/> 只复用字段里的列表，不分配、不 LINQ。<see cref="Close"/>、<see cref="IsOpen"/>
    /// 不分配额外对象。
    /// </para>
    /// <para>线程：只由 <c>UnityRuntimeBootstrap</c> 创建和每拍驱动，只在 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public sealed class UIModule : IUIService
    {
        /// <summary>资源服务，视图预制体按资源键加载和实例化。由组合根注入，不归本模块释放。</summary>
        private readonly IResourceService _resources;

        /// <summary>启动期复制的配置，之后只读。</summary>
        private readonly UIOptions _options;

        /// <summary>七个层级根节点，下标与 <see cref="UILayer"/> 的 0 到 6 一致。首次打开时查找或补建。</summary>
        private readonly RectTransform[] _layerRoots = new RectTransform[UILayers.Count];

        /// <summary>打开的视图，按打开顺序排列，最后一个是 <see cref="CloseTop"/> 的目标。</summary>
        private readonly List<UIEntry> _openOrder = new List<UIEntry>(16);

        /// <summary>资源键到打开视图的查找表，用来判断重复打开和按名称关闭。</summary>
        private readonly Dictionary<string, UIEntry> _open = new Dictionary<string, UIEntry>(16);

        /// <summary>正在加载的打开请求，按资源键合并并发回调。</summary>
        private readonly Dictionary<string, UIPendingOpen> _pending = new Dictionary<string, UIPendingOpen>(4);

        /// <summary>隐藏后等待复用的视图，按到期时间线性扫描；列表容量一次分配。</summary>
        private readonly List<UICacheEntry> _cache = new List<UICacheEntry>(16);

        /// <summary>每拍更新用的快照，避免视图回调里打开或关闭视图时改动正在遍历的列表。</summary>
        private readonly List<UIViewBase> _tickBuffer = new List<UIViewBase>(16);

        /// <summary>批量关闭时暂存键，避免关闭过程中改动 <see cref="_openOrder"/>。</summary>
        private readonly List<string> _keyBuffer = new List<string>(16);

        /// <summary>回收的打开条目，关闭时放回，下次打开直接复用，避免每次打开分配一个条目。</summary>
        private readonly List<UIEntry> _entryPool = new List<UIEntry>(16);

        /// <summary>回收的缓存条目，缓存到期或复活时放回。</summary>
        private readonly List<UICacheEntry> _cacheEntryPool = new List<UICacheEntry>(16);

        /// <summary>回收的加载请求，打开完成或失败后放回。只由主线程访问。</summary>
        private readonly List<UIPendingOpen> _pendingPool = new List<UIPendingOpen>(4);

        /// <summary>层级根节点或补建根节点；模块关闭时按 <see cref="_ownsRoot"/> 决定是否销毁。</summary>
        private GameObject _root;

        /// <summary>根节点是否由本模块补建。补建的才销毁，预制体里的不销毁。</summary>
        private bool _ownsRoot;

        /// <summary>
        /// 预制体 <c>UISystem</c> 上挂的层级设置组件；根节点是补建或没有该组件时为 null。
        /// 组件归场景和预制体所有，本模块只读取配置，不释放它。
        /// </summary>
        private UISystemSettings _settings;

        /// <summary>补建根节点时创建的相机引用，可为 null。</summary>
        private Camera _uiCamera;

        /// <summary>累计秒数，用于缓存到期。由 <see cref="Tick"/> 累加，不在每拍读取系统时钟。</summary>
        private double _seconds;

        /// <summary>Lua 桥；Lua 尚未安装或已经卸载时为 null。</summary>
        private IUILuaBridge _lua;

        /// <summary>模块是否已经关闭。关闭后打开只回调失败。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建界面模块。构造只记录配置和分配容器，层级 Canvas 在第一次打开界面时查找或补建。
        /// </summary>
        /// <param name="resources">资源服务，不得为 null。调用方保留所有权，本模块不释放它。</param>
        /// <param name="options">界面配置，可为 null；null 时使用 <see cref="UIOptions.Default"/>。</param>
        /// <exception cref="ArgumentNullException"><paramref name="resources"/> 为 null。</exception>
        public UIModule(IResourceService resources, UIOptions options = null)
        {
            if (resources == null)
            {
                throw new ArgumentNullException(nameof(resources));
            }

            _resources = resources;
            _options = options ?? UIOptions.Default;
        }

        /// <summary>当前打开的面板数量。诊断用。</summary>
        public int OpenCount
        {
            get { return _open.Count; }
        }

        /// <summary>当前缓存中等待复用的面板数量，诊断用。</summary>
        public int CacheCount
        {
            get { return _cache.Count; }
        }

        /// <summary>关闭后的缓存秒数；0 表示关闭即卸载。</summary>
        public float CacheSeconds
        {
            get { return _options.CacheSeconds; }
        }

        /// <summary>指定资源键的面板是否已经打开。热路径，不分配。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>已经打开时返回 true。</returns>
        public bool IsOpen(string key)
        {
            return key != null && _open.ContainsKey(key);
        }

        /// <summary>
        /// 异步打开面板：按需加载预制体，按视图基类挂到对应层级的最上面。面板已经打开时直接回调现有实例；
        /// 缓存中存在时激活并复用；正在加载时把回调合并到同一个请求。
        /// </summary>
        /// <param name="key">面板预制体资源键，不得为 null 或空字符串。</param>
        /// <param name="onOpened">成功回调，不得为 null；参数是打开后的视图。</param>
        /// <param name="onFailed">失败回调，可为 null；参数是失败原因。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onOpened"/> 为 null。</exception>
        public void OpenAsync(string key, Action<UIViewBase> onOpened, Action<string> onFailed = null)
        {
            if (onOpened == null)
            {
                throw new ArgumentNullException(nameof(onOpened));
            }

            if (string.IsNullOrEmpty(key))
            {
                Fail(onFailed, "面板资源键不能为空。");
                return;
            }

            if (_isShutdown)
            {
                Fail(onFailed, "界面模块已关闭。");
                return;
            }

            UIEntry existing;
            if (_open.TryGetValue(key, out existing))
            {
                if (existing.View != null)
                {
                    // 重新打开已经显示的面板：把它移到打开顺序末尾，并抬到同层最上面。
                    // 只改 sibling 不改顺序会让 CloseTop 关掉视觉上被压在下面的面板。
                    _openOrder.Remove(existing);
                    _openOrder.Add(existing);
                    existing.View.transform.SetAsLastSibling();
                    onOpened(existing.View);
                    return;
                }

                // 视图被外部销毁但条目还没清掉，按重新打开处理。
                RemoveOpen(existing);
            }

            int cacheIndex = FindCacheIndex(key);
            if (cacheIndex >= 0)
            {
                ReviveFromCache(key, cacheIndex, onOpened, onFailed);
                return;
            }

            UIPendingOpen pending;
            if (_pending.TryGetValue(key, out pending))
            {
                pending.Add(onOpened, onFailed);
                return;
            }

            Transform parent = EnsureRootTransform();
            if (parent == null)
            {
                Fail(onFailed, "找不到界面层级根节点。");
                return;
            }

            pending = RentPending(key);
            pending.Add(onOpened, onFailed);
            _pending.Add(key, pending);
            _resources.InstantiateAsync(
                key,
                parent,
                instance => OnViewInstantiated(key, instance),
                error => OnOpenFailed(key, error));
        }

        /// <summary>关闭指定面板；默认隐藏并进入缓存。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>找到并关闭时返回 true。</returns>
        public bool Close(string key)
        {
            return Close(key, false);
        }

        /// <summary>关闭指定面板。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <param name="immediate">true 表示不缓存，直接卸载并归还实例池。</param>
        /// <returns>找到并关闭时返回 true。</returns>
        public bool Close(string key, bool immediate)
        {
            if (key == null)
            {
                return false;
            }

            UIEntry entry;
            if (!_open.TryGetValue(key, out entry))
            {
                return false;
            }

            UIViewBase view = entry.View;
            RemoveOpen(entry);
            if (view == null)
            {
                return true;
            }

            if (immediate || view.IsChild || !view.CacheEnabled || _options.CacheSeconds <= 0f)
            {
                UnloadView(view);
                return true;
            }

            view.HideView(true);
            RemoveCache(key);
            _cache.Add(RentCacheEntry(key, view, _seconds + _options.CacheSeconds));
            return true;
        }

        /// <summary>关闭打开顺序最靠后的面板，默认进入缓存。热路径，不分配额外对象。</summary>
        /// <returns>关闭成功时返回 true；没有打开的面板时返回 false。</returns>
        public bool CloseTop()
        {
            if (_openOrder.Count == 0)
            {
                return false;
            }

            UIEntry entry = _openOrder[_openOrder.Count - 1];
            return Close(entry.Key, false);
        }

        /// <summary>按从新到旧的顺序关闭全部面板，默认进入缓存。</summary>
        public void CloseAll()
        {
            CloseAll(false);
        }

        /// <summary>关闭全部面板。</summary>
        /// <param name="releaseCache">true 表示连缓存一起卸载并归还实例池。</param>
        public void CloseAll(bool releaseCache)
        {
            _keyBuffer.Clear();
            for (int i = _openOrder.Count - 1; i >= 0; i--)
            {
                _keyBuffer.Add(_openOrder[i].Key);
            }

            for (int i = 0; i < _keyBuffer.Count; i++)
            {
                Close(_keyBuffer[i], false);
            }

            _keyBuffer.Clear();

            if (releaseCache)
            {
                ReleaseCache();
            }
        }

        /// <summary>取面板当前状态；没有打开或缓存时返回 <see cref="UIViewStatus.None"/>。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>当前状态。</returns>
        public UIViewStatus GetStatus(string key)
        {
            if (key == null)
            {
                return UIViewStatus.None;
            }

            UIEntry entry;
            if (_open.TryGetValue(key, out entry))
            {
                return entry.View == null ? UIViewStatus.None : entry.View.Status;
            }

            int cacheIndex = FindCacheIndex(key);
            return cacheIndex >= 0 ? UIViewStatus.Hidden : UIViewStatus.None;
        }

        /// <summary>取面板视图实例；没有打开或缓存时返回 null。只给诊断和 C# 业务使用。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>缓存的视图实例或 null。</returns>
        public UIViewBase GetView(string key)
        {
            if (key == null)
            {
                return null;
            }

            UIEntry entry;
            if (_open.TryGetValue(key, out entry))
            {
                return entry.View;
            }

            int cacheIndex = FindCacheIndex(key);
            return cacheIndex >= 0 ? _cache[cacheIndex].View : null;
        }

        /// <summary>
        /// 异步创建子视图，挂到父视图下面并递归管理生命周期。子视图不进入层级和缓存，
        /// 父视图隐藏或卸载时自动销毁。
        /// </summary>
        /// <param name="owner">父视图，不得为 null；必须处于加载完成或显示中。</param>
        /// <param name="key">子视图预制体资源键，不得为空。</param>
        /// <param name="parent">挂载父节点，可为 null；null 时挂在父视图根节点。</param>
        /// <param name="onLoaded">成功回调，参数是子视图；可为 null。</param>
        /// <param name="onFailed">失败回调，参数是原因；可为 null。</param>
        public void CreateChildAsync(
            UIViewBase owner,
            string key,
            Transform parent,
            Action<UIViewBase> onLoaded,
            Action<string> onFailed)
        {
            if (owner == null)
            {
                Fail(onFailed, "父视图为空，不能创建子视图。");
                return;
            }

            if (string.IsNullOrEmpty(key))
            {
                Fail(onFailed, "子视图资源键不能为空。");
                return;
            }

            if (_isShutdown || owner.Status == UIViewStatus.Unloaded || owner.Status == UIViewStatus.Hidden)
            {
                Fail(onFailed, "父视图已经卸载或隐藏，不能创建子视图。");
                return;
            }

            Transform mount = parent == null ? owner.transform : parent;
            _resources.InstantiateAsync(
                key,
                mount,
                instance => OnChildInstantiated(owner, key, instance, onLoaded, onFailed),
                onFailed);
        }

        /// <summary>
        /// 销毁一个直接子视图。子视图实例归还对象池，父视图列表同步移除。
        /// </summary>
        /// <param name="owner">父视图，不得为 null。</param>
        /// <param name="child">要销毁的子视图，可为 null。</param>
        public void DestroyChild(UIViewBase owner, UIViewBase child)
        {
            if (owner == null || child == null)
            {
                return;
            }

            if (!owner.RemoveChild(child))
            {
                return;
            }

            UnloadChildView(child);
        }

        /// <summary>装入 Lua 桥。重复装入同一实现是空操作；换成另一个实现前先关闭旧的。</summary>
        /// <param name="bridge">Lua 桥实现，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="bridge"/> 为 null。</exception>
        public void InstallLuaBridge(IUILuaBridge bridge)
        {
            if (bridge == null)
            {
                throw new ArgumentNullException(nameof(bridge));
            }

            if (ReferenceEquals(_lua, bridge))
            {
                return;
            }

            if (_lua != null)
            {
                Log.Warning("UI 模块替换 Lua 桥：先关闭旧的控制器和模型。");
                _lua.Shutdown();
            }

            _lua = bridge;
        }

        /// <summary>卸下 Lua 桥并释放常驻 MVC。重复调用是空操作。</summary>
        public void UninstallLuaBridge()
        {
            IUILuaBridge bridge = _lua;
            _lua = null;
            if (bridge != null)
            {
                bridge.Shutdown();
            }
        }

        /// <summary>
        /// 每拍推进：扫描缓存到期并卸载，再更新所有打开中的视图。视图回调里打开或关闭界面时，
        /// 更新用的是本拍快照，不会破坏遍历。
        /// </summary>
        /// <param name="deltaSeconds">本拍秒数；小于等于 0 时只扫描缓存。</param>
        public void Tick(float deltaSeconds)
        {
            if (_isShutdown)
            {
                return;
            }

            if (deltaSeconds > 0f)
            {
                _seconds += deltaSeconds;
            }

            for (int i = _cache.Count - 1; i >= 0; i--)
            {
                // 卸载可能同步触发 OnDestroy，把别的缓存项从列表里移除；这里重新校验下标。
                if (i >= _cache.Count)
                {
                    i = _cache.Count;
                    continue;
                }

                UICacheEntry entry = _cache[i];
                if (entry.View == null)
                {
                    _cache.RemoveAt(i);
                    ReturnCacheEntry(entry);
                    continue;
                }

                if (_seconds >= entry.ExpireAt)
                {
                    _cache.RemoveAt(i);
                    UIViewBase expired = entry.View;
                    ReturnCacheEntry(entry);
                    UnloadView(expired);
                }
            }

            _tickBuffer.Clear();
            for (int i = 0; i < _openOrder.Count; i++)
            {
                UIViewBase view = _openOrder[i].View;
                if (view != null)
                {
                    _tickBuffer.Add(view);
                }
            }

            for (int i = 0; i < _tickBuffer.Count; i++)
            {
                _tickBuffer[i].Tick(deltaSeconds);
            }

            _tickBuffer.Clear();
        }

        /// <summary>
        /// 关闭模块：关闭并卸载全部视图、失败所有加载中的请求、释放常驻 MVC、销毁补建的根节点。
        /// 重复调用是空操作，只由 <c>UnityRuntimeBootstrap</c> 调用。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            // 先标记关闭，避免视图 OnUnload 里再次打开面板。
            _isShutdown = true;

            CloseAll(true);
            FailAllPending("界面模块已关闭。");

            IUILuaBridge bridge = _lua;
            _lua = null;
            if (bridge != null)
            {
                bridge.Shutdown();
            }

            _open.Clear();
            _openOrder.Clear();
            _pending.Clear();
            _cache.Clear();
            _entryPool.Clear();
            _cacheEntryPool.Clear();
            _pendingPool.Clear();

            if (_ownsRoot && _root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            _root = null;
            _settings = null;
            _uiCamera = null;
        }

        /// <summary>
        /// 场景销毁或外部提前销毁视图时，把实例从打开表和缓存表移除。不归还实例池，也不销毁对象。
        /// 由 <see cref="UIViewBase.OnDestroy"/> 调用。
        /// </summary>
        /// <param name="view">被销毁的视图，不得为 null。</param>
        internal void NotifyViewDestroyed(UIViewBase view)
        {
            if (view == null)
            {
                return;
            }

            UIEntry entry;
            if (_open.TryGetValue(view.ViewKey, out entry) && ReferenceEquals(entry.View, view))
            {
                RemoveOpen(entry);
            }

            for (int i = _cache.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_cache[i].View, view))
                {
                    UICacheEntry cached = _cache[i];
                    _cache.RemoveAt(i);
                    ReturnCacheEntry(cached);
                }
            }
        }

        /// <summary>卸载父视图已经移除的子视图，并归还实例池。由 <see cref="UIViewBase.UnloadChildren"/> 调用。</summary>
        /// <param name="child">子视图，可为 null。</param>
        internal void UnloadChildView(UIViewBase child)
        {
            if (child == null)
            {
                return;
            }

            child.UnloadView();
            if (child != null && child.gameObject != null)
            {
                _resources.ReturnInstance(child.gameObject);
            }
        }

        /// <summary>资源实例化成功回调：取视图组件、按基类挂层级、初始化并显示。</summary>
        /// <param name="key">面板资源键。</param>
        /// <param name="instance">实例化出来的预制体，不得为 null。</param>
        private void OnViewInstantiated(string key, GameObject instance)
        {
            if (_isShutdown)
            {
                _resources.ReturnInstance(instance);
                FailPending(key, "界面模块已关闭。");
                return;
            }

            UIEntry existing;
            if (_open.TryGetValue(key, out existing))
            {
                if (existing.View != null)
                {
                    _resources.ReturnInstance(instance);
                    FinishPending(key, existing.View);
                    return;
                }

                // 视图被外部销毁但条目还没清掉，继续用本次实例重建。
                RemoveOpen(existing);
            }

            UIViewBase view = instance.GetComponent<UIViewBase>();
            if (view == null)
            {
                _resources.ReturnInstance(instance);
                FailPending(key, "预制体根节点没有挂 UIViewBase 派生组件：" + key);
                return;
            }

            if (view.IsChild)
            {
                _resources.ReturnInstance(instance);
                FailPending(key, "子视图不能通过 OpenAsync 打开，必须由父视图创建：" + key);
                return;
            }

            Transform parent = EnsureLayerRoot(view.Layer);
            if (parent == null)
            {
                _resources.ReturnInstance(instance);
                FailPending(key, "找不到层级节点：" + view.Layer);
                return;
            }

            instance.transform.SetParent(parent, false);
            StretchRectTransform(instance.transform as RectTransform);

            view.Prepare(key, this, null, view.CacheEnabled);
            if (!view.InitializeView(_lua))
            {
                view.UnloadView();
                _resources.ReturnInstance(instance);
                FailPending(key, "界面初始化失败：" + key);
                return;
            }

            UIEntry entry = RentEntry(key, view);
            _open.Add(key, entry);
            _openOrder.Add(entry);
            view.ShowView(false);
            FinishPending(key, view);
        }

        /// <summary>子视图实例化成功回调：校验基类、初始化、挂到父视图并显示。</summary>
        /// <param name="owner">父视图。</param>
        /// <param name="key">子视图资源键。</param>
        /// <param name="instance">实例化出来的预制体。</param>
        /// <param name="onLoaded">成功回调。</param>
        /// <param name="onFailed">失败回调。</param>
        private void OnChildInstantiated(
            UIViewBase owner,
            string key,
            GameObject instance,
            Action<UIViewBase> onLoaded,
            Action<string> onFailed)
        {
            if (_isShutdown || owner == null || owner.Status == UIViewStatus.Unloaded || owner.Status == UIViewStatus.Hidden)
            {
                _resources.ReturnInstance(instance);
                Fail(onFailed, "父视图已经卸载或隐藏，子视图被丢弃。");
                return;
            }

            UIViewBase child = instance.GetComponent<UIViewBase>();
            if (child == null || !child.IsChild)
            {
                _resources.ReturnInstance(instance);
                Fail(onFailed, "子视图预制体必须挂 UIChildView 派生组件：" + key);
                return;
            }

            child.Prepare(key, this, owner, false);
            if (!child.InitializeView(_lua))
            {
                child.UnloadView();
                _resources.ReturnInstance(instance);
                Fail(onFailed, "子视图初始化失败：" + key);
                return;
            }

            owner.AddChild(child);
            child.ShowView(false);
            if (onLoaded != null)
            {
                onLoaded(child);
            }
        }

        /// <summary>打开失败回调：归还尚未创建的实例（如果有）并失败所有并发回调。</summary>
        /// <param name="key">面板资源键。</param>
        /// <param name="error">失败原因。</param>
        private void OnOpenFailed(string key, string error)
        {
            FailPending(key, error);
        }

        /// <summary>从缓存复活视图：激活、显示、放回打开表，不重新加载资源。</summary>
        /// <param name="key">面板资源键。</param>
        /// <param name="cacheIndex">缓存列表下标。</param>
        /// <param name="onOpened">成功回调。</param>
        /// <param name="onFailed">失败回调。</param>
        private void ReviveFromCache(
            string key,
            int cacheIndex,
            Action<UIViewBase> onOpened,
            Action<string> onFailed)
        {
            UICacheEntry cached = _cache[cacheIndex];
            _cache.RemoveAt(cacheIndex);

            UIViewBase view = cached.View;
            ReturnCacheEntry(cached);
            if (view == null)
            {
                OpenAsync(key, onOpened, onFailed);
                return;
            }

            UIEntry entry = RentEntry(key, view);
            _open.Add(key, entry);
            _openOrder.Add(entry);
            view.transform.SetAsLastSibling();
            view.ShowView(true);
            onOpened(view);
        }

        /// <summary>卸载视图：执行生命周期拆除，再把预制体实例归还实例池。</summary>
        /// <param name="view">要卸载的视图，可为 null。</param>
        private void UnloadView(UIViewBase view)
        {
            if (view == null)
            {
                return;
            }

            view.UnloadView();
            if (view.gameObject != null)
            {
                _resources.ReturnInstance(view.gameObject);
            }
        }

        /// <summary>从打开表移除条目。缓存和子视图不在打开表里，不会走到这里。</summary>
        /// <param name="entry">打开条目。</param>
        private void RemoveOpen(UIEntry entry)
        {
            _open.Remove(entry.Key);
            _openOrder.Remove(entry);
            entry.Key = null;
            entry.View = null;
            _entryPool.Add(entry);
        }

        /// <summary>从回收列表取一个打开条目；没有可复用的就新建一个。只分配一次，之后反复使用。</summary>
        /// <param name="key">面板资源键。</param>
        /// <param name="view">面板视图。</param>
        /// <returns>已经填好键和视图的条目，由 <see cref="RemoveOpen"/> 收回。</returns>
        private UIEntry RentEntry(string key, UIViewBase view)
        {
            int last = _entryPool.Count - 1;
            if (last < 0)
            {
                return new UIEntry(key, view);
            }

            UIEntry entry = _entryPool[last];
            _entryPool.RemoveAt(last);
            entry.Key = key;
            entry.View = view;
            return entry;
        }

        /// <summary>从回收列表取一个缓存条目；没有可复用的就新建一个。</summary>
        /// <param name="key">面板资源键。</param>
        /// <param name="view">隐藏中的视图。</param>
        /// <param name="expireAt">到期时的累计秒数。</param>
        /// <returns>填好的缓存条目，由 <see cref="ReturnCacheEntry"/> 收回。</returns>
        private UICacheEntry RentCacheEntry(string key, UIViewBase view, double expireAt)
        {
            int last = _cacheEntryPool.Count - 1;
            if (last < 0)
            {
                return new UICacheEntry(key, view, expireAt);
            }

            UICacheEntry entry = _cacheEntryPool[last];
            _cacheEntryPool.RemoveAt(last);
            entry.Key = key;
            entry.View = view;
            entry.ExpireAt = expireAt;
            return entry;
        }

        /// <summary>把缓存条目清空后放回回收列表。</summary>
        /// <param name="entry">缓存条目，不得为 null。</param>
        private void ReturnCacheEntry(UICacheEntry entry)
        {
            entry.Key = null;
            entry.View = null;
            entry.ExpireAt = 0d;
            _cacheEntryPool.Add(entry);
        }

        /// <summary>从回收列表取一个加载请求；没有可复用的就新建一个。</summary>
        /// <param name="key">面板资源键。</param>
        /// <returns>已经设置键的请求，由 <see cref="ReturnPending"/> 收回。</returns>
        private UIPendingOpen RentPending(string key)
        {
            int last = _pendingPool.Count - 1;
            if (last < 0)
            {
                return new UIPendingOpen(key);
            }

            UIPendingOpen pending = _pendingPool[last];
            _pendingPool.RemoveAt(last);
            pending.Key = key;
            return pending;
        }

        /// <summary>把加载请求清空后放回回收列表。调用前所有回调必须已经执行完。</summary>
        /// <param name="pending">加载请求，不得为 null。</param>
        private void ReturnPending(UIPendingOpen pending)
        {
            pending.Reset();
            _pendingPool.Add(pending);
        }

        /// <summary>按资源键查找缓存下标；没有返回 -1。</summary>
        /// <param name="key">面板资源键。</param>
        /// <returns>缓存列表下标或 -1。</returns>
        private int FindCacheIndex(string key)
        {
            for (int i = 0; i < _cache.Count; i++)
            {
                if (string.Equals(_cache[i].Key, key, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>从缓存移除指定键，避免同一个键出现两份缓存。</summary>
        /// <param name="key">面板资源键。</param>
        private void RemoveCache(string key)
        {
            int index = FindCacheIndex(key);
            if (index >= 0)
            {
                UICacheEntry cached = _cache[index];
                _cache.RemoveAt(index);
                ReturnCacheEntry(cached);
            }
        }

        /// <summary>卸载全部缓存并归还实例池。</summary>
        private void ReleaseCache()
        {
            while (_cache.Count > 0)
            {
                int index = _cache.Count - 1;
                UICacheEntry cached = _cache[index];
                UIViewBase view = cached.View;
                _cache.RemoveAt(index);
                ReturnCacheEntry(cached);
                UnloadView(view);
            }

            _cache.Clear();
        }

        /// <summary>把并发打开请求标记为成功，并从待处理表移除。</summary>
        /// <param name="key">面板资源键。</param>
        /// <param name="view">打开后的视图，可为 null。</param>
        private void FinishPending(string key, UIViewBase view)
        {
            if (_pending.TryGetValue(key, out UIPendingOpen pending))
            {
                _pending.Remove(key);
                pending.InvokeOpened(view);
                ReturnPending(pending);
            }
        }

        /// <summary>把并发打开请求标记为失败，并从待处理表移除。</summary>
        /// <param name="key">面板资源键。</param>
        /// <param name="error">失败原因。</param>
        private void FailPending(string key, string error)
        {
            if (_pending.TryGetValue(key, out UIPendingOpen pending))
            {
                _pending.Remove(key);
                pending.InvokeFailed(error);
                ReturnPending(pending);
            }
        }

        /// <summary>模块关闭时失败全部加载中的请求。属于关闭冷路径，允许临时分配快照列表。</summary>
        /// <param name="error">失败原因。</param>
        private void FailAllPending(string error)
        {
            if (_pending.Count == 0)
            {
                return;
            }

            List<UIPendingOpen> snapshot = new List<UIPendingOpen>(_pending.Count);
            foreach (KeyValuePair<string, UIPendingOpen> pair in _pending)
            {
                snapshot.Add(pair.Value);
            }

            _pending.Clear();
            for (int i = 0; i < snapshot.Count; i++)
            {
                UIPendingOpen pending = snapshot[i];
                pending.InvokeFailed(error);
                ReturnPending(pending);
            }
        }

        /// <summary>找到根节点并按需补建。根节点是预制体里的 UISystem 时不销毁它。</summary>
        /// <returns>根节点 Transform；找不到且不允许补建时返回 null。</returns>
        private Transform EnsureRootTransform()
        {
            if (_root != null)
            {
                return _root.transform;
            }

            GameObject found = GameObject.Find(_options.RootPath);
            if (found != null)
            {
                _root = found;
                _ownsRoot = false;
                _settings = found.GetComponent<UISystemSettings>();
                RectTransform rect = found.transform as RectTransform;
                if (rect != null && rect.localScale.sqrMagnitude < 0.0001f)
                {
                    rect.localScale = Vector3.one;
                }

                return _root.transform;
            }

            if (!_options.AutoCreateRoot)
            {
                Log.Error("UI 找不到层级根节点：" + _options.RootPath);
                return null;
            }

            _root = new GameObject(
                "[GameFramework.UI]",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            _root.layer = LayerMask.NameToLayer("UI");
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            Canvas rootCanvas = _root.GetComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _ownsRoot = true;
            ConfigureScaler(_root.GetComponent<CanvasScaler>());
            RectTransform rootRect = _root.GetComponent<RectTransform>();
            StretchRectTransform(rootRect);
            return _root.transform;
        }

        /// <summary>找到层级的 RectTransform 并按需补建，同时刷新 Canvas 排序和缩放配置。</summary>
        /// <param name="layer">层级。</param>
        /// <returns>层级根节点；层级为 <see cref="UILayer.None"/> 或根节点不可用时返回 null。</returns>
        private Transform EnsureLayerRoot(UILayer layer)
        {
            int index = (int)layer;
            if (index < 0 || index >= _layerRoots.Length)
            {
                Log.Error("UI 视图层级非法：" + layer);
                return null;
            }

            RectTransform cached = _layerRoots[index];
            if (cached != null)
            {
                return cached;
            }

            Transform root = EnsureRootTransform();
            if (root == null)
            {
                return null;
            }

            string name = UILayers.GetName(layer);
            Transform child = root.Find(name);
            if (child == null)
            {
                if (!_options.AutoCreateRoot)
                {
                    Log.Error("UI 找不到层级节点：" + name);
                    return null;
                }

                GameObject layerObject = new GameObject(
                    name,
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler),
                    typeof(GraphicRaycaster));
                layerObject.layer = LayerMask.NameToLayer("UI");
                child = layerObject.transform;
                child.SetParent(root, false);
            }

            RectTransform rect = child as RectTransform;
            if (rect == null)
            {
                rect = child.gameObject.AddComponent<RectTransform>();
            }

            StretchRectTransform(rect);
            ConfigureLayer(child, layer);
            _layerRoots[index] = rect;
            return rect;
        }

        /// <summary>配置层级 Canvas 的渲染模式、排序号、缩放器和射线检测。</summary>
        /// <param name="transform">层级根节点，不得为 null。</param>
        /// <param name="layer">层级。</param>
        private void ConfigureLayer(Transform transform, UILayer layer)
        {
            Canvas canvas = transform.GetComponent<Canvas>();
            if (canvas == null)
            {
                canvas = transform.gameObject.AddComponent<Canvas>();
            }

            if (canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == null)
            {
                canvas.worldCamera = ResolveUICamera();
            }

            canvas.overrideSorting = true;
            canvas.sortingOrder = _options.GetSortingOrder(layer);

            CanvasScaler scaler = transform.GetComponent<CanvasScaler>();
            if (scaler == null)
            {
                scaler = transform.gameObject.AddComponent<CanvasScaler>();
            }

            // 预制体上的 UISystemSettings 是分辨率配置的唯一入口；没有它时退回 UIOptions 的默认值。
            UISystemSettings settings = _settings;
            if (settings != null)
            {
                settings.ApplyToScaler(layer, scaler);
            }
            else
            {
                ConfigureScaler(scaler);
            }

            if (transform.GetComponent<GraphicRaycaster>() == null)
            {
                transform.gameObject.AddComponent<GraphicRaycaster>();
            }
        }

        /// <summary>
        /// 把缩放器设成按参考分辨率等比缩放，宽高匹配权重取 <see cref="UIOptions"/> 的配置值。
        /// 只在根节点没有 <see cref="UISystemSettings"/>（例如本模块补建层级）时使用。
        /// </summary>
        /// <param name="scaler">缩放器，不得为 null。</param>
        private void ConfigureScaler(CanvasScaler scaler)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = _options.ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = _options.MatchWidthOrHeight;
        }

        /// <summary>查找 UI 相机：先用预制体里的 UICamera，再退回主相机；都没有时返回 null。</summary>
        /// <returns>UI 相机或 null。</returns>
        private Camera ResolveUICamera()
        {
            if (_uiCamera != null)
            {
                return _uiCamera;
            }

            GameObject cameraObject = GameObject.Find("GameFramework/UICamera");
            if (cameraObject != null)
            {
                _uiCamera = cameraObject.GetComponent<Camera>();
            }

            if (_uiCamera == null)
            {
                _uiCamera = Camera.main;
            }

            return _uiCamera;
        }

        /// <summary>把 RectTransform 拉到父节点全屏：锚点 0 到 1，偏移和缩放归一。</summary>
        /// <param name="rect">要拉伸的节点，可为 null。</param>
        private static void StretchRectTransform(RectTransform rect)
        {
            if (rect == null)
            {
                return;
            }

            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
        }

        /// <summary>调用失败回调并记录日志。参数非法或模块已关闭时使用，不抛异常。</summary>
        /// <param name="onFailed">调用方提供的失败回调，可为 null。</param>
        /// <param name="error">失败原因，不得为 null。</param>
        private static void Fail(Action<string> onFailed, string error)
        {
            Log.Warning("UI 操作失败：{0}", error);
            if (onFailed != null)
            {
                onFailed(error);
            }
        }

        /// <summary>
        /// 一个打开的面板，从回收列表复用。保存资源键和视图，关闭时清空并放回
        /// <see cref="UIModule._entryPool"/>；视图实例归实例池所有。
        /// </summary>
        private sealed class UIEntry
        {
            /// <summary>面板资源键，也是关闭时查找的键。放回回收列表后为 null。</summary>
            public string Key;

            /// <summary>面板视图，由实例池创建，关闭或缓存到期时归还。放回回收列表后为 null。</summary>
            public UIViewBase View;

            /// <summary>创建一个面板条目。只由 <see cref="UIModule.RentEntry"/> 在回收列表为空时调用。</summary>
            /// <param name="key">面板资源键，不得为 null。</param>
            /// <param name="view">面板视图，不得为 null。</param>
            public UIEntry(string key, UIViewBase view)
            {
                Key = key;
                View = view;
            }
        }

        /// <summary>缓存中的一个面板，记录到期时间。从回收列表复用，由 <see cref="UIModule"/> 独占。</summary>
        private sealed class UICacheEntry
        {
            /// <summary>面板资源键。放回回收列表后为 null。</summary>
            public string Key;

            /// <summary>隐藏中的视图。放回回收列表后为 null。</summary>
            public UIViewBase View;

            /// <summary>累计秒数到期点；<see cref="UIModule._seconds"/> 超过它时卸载。</summary>
            public double ExpireAt;

            /// <summary>创建一个缓存条目。只由 <see cref="UIModule.RentCacheEntry"/> 在回收列表为空时调用。</summary>
            /// <param name="key">面板资源键。</param>
            /// <param name="view">隐藏中的视图。</param>
            /// <param name="expireAt">到期时的累计秒数。</param>
            public UICacheEntry(string key, UIViewBase view, double expireAt)
            {
                Key = key;
                View = view;
                ExpireAt = expireAt;
            }
        }

        /// <summary>一个正在加载的打开请求，合并同一资源键的并发回调。从回收列表复用，由 <see cref="UIModule"/> 独占。</summary>
        private sealed class UIPendingOpen
        {
            /// <summary>面板资源键，诊断用。放回回收列表后为 null。</summary>
            public string Key;

            /// <summary>并发等待的回调，容量一次分配，回收时清空不释放。</summary>
            private readonly List<PendingCallback> _callbacks = new List<PendingCallback>(2);

            /// <summary>创建一个待处理请求。只由 <see cref="UIModule.RentPending"/> 在回收列表为空时调用。</summary>
            /// <param name="key">面板资源键。</param>
            public UIPendingOpen(string key)
            {
                Key = key;
            }

            /// <summary>追加一个等待回调。</summary>
            /// <param name="onOpened">成功回调。</param>
            /// <param name="onFailed">失败回调，可为 null。</param>
            public void Add(Action<UIViewBase> onOpened, Action<string> onFailed)
            {
                _callbacks.Add(new PendingCallback(onOpened, onFailed));
            }

            /// <summary>调用全部成功回调，然后清空列表。单个回调抛异常只写日志，不影响其它等待者和后续回收。</summary>
            /// <param name="view">打开后的视图，可为 null。</param>
            public void InvokeOpened(UIViewBase view)
            {
                for (int i = 0; i < _callbacks.Count; i++)
                {
                    Action<UIViewBase> onOpened = _callbacks[i].Opened;
                    if (onOpened == null)
                    {
                        continue;
                    }

                    try
                    {
                        onOpened(view);
                    }
                    catch (Exception exception)
                    {
                        Log.Error("UI 打开回调异常：");
                        Log.Error(exception);
                    }
                }

                _callbacks.Clear();
            }

            /// <summary>调用全部失败回调，然后清空列表。单个回调抛异常只写日志，不影响其它等待者。</summary>
            /// <param name="error">失败原因。</param>
            public void InvokeFailed(string error)
            {
                for (int i = 0; i < _callbacks.Count; i++)
                {
                    Action<string> onFailed = _callbacks[i].Failed;
                    if (onFailed == null)
                    {
                        continue;
                    }

                    try
                    {
                        onFailed(error);
                    }
                    catch (Exception exception)
                    {
                        Log.Error("UI 打开失败回调异常：");
                        Log.Error(exception);
                    }
                }

                _callbacks.Clear();
            }

            /// <summary>放回回收列表前清空键和回调，避免继续持有界面对象。</summary>
            public void Reset()
            {
                Key = null;
                _callbacks.Clear();
            }
        }

        /// <summary>一个并发打开回调。</summary>
        private readonly struct PendingCallback
        {
            /// <summary>成功回调。</summary>
            public readonly Action<UIViewBase> Opened;

            /// <summary>失败回调，可为 null。</summary>
            public readonly Action<string> Failed;

            /// <summary>创建一个回调项。</summary>
            public PendingCallback(Action<UIViewBase> opened, Action<string> failed)
            {
                Opened = opened;
                Failed = failed;
            }
        }
    }
}
