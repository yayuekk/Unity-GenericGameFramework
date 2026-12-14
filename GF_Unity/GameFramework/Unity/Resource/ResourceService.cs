using System;
using UnityEngine;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// Unity 资源模块的静态访问类，位于 Unity 层。业务和 Lua 通过本类型加载、预热、释放任意 Unity 资源，
    /// 创建和回收预制体实例，不持有 <see cref="ResourceModule"/>，也不直接调用 Addressables。
    /// <para>
    /// 驱动：模块实例由 <c>UnityRuntimeBootstrap</c> 在启动期创建并调用一次 <see cref="Initialize"/> 装入；
    /// 本类型不创建模块，也不驱动任何 Tick。空闲卸载由宿主每拍推进模块。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不拥有模块，不释放它。
    /// 每个成员只做一次转发：读取类成员不分配，加载、预热和实例化属于冷路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class ResourceService
    {
        /// <summary>已装入的资源服务。为 null 表示 Unity 运行时还没安装。</summary>
        private static IResourceService _service;

        /// <summary>是否已装入资源服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>已经加载完成的资源键数量。诊断用。</summary>
        public static int LoadedCount
        {
            get { return CurrentOrThrow.LoadedCount; }
        }

        /// <summary>仍在加载中的资源键数量。诊断用。</summary>
        public static int PendingCount
        {
            get { return CurrentOrThrow.PendingCount; }
        }

        /// <summary>已经创建实例池的预制体数量。诊断用。</summary>
        public static int InstancePoolCount
        {
            get { return CurrentOrThrow.InstancePoolCount; }
        }

        /// <summary>当前缓存中的实例总数。诊断用。</summary>
        public static int CachedInstanceCount
        {
            get { return CurrentOrThrow.CachedInstanceCount; }
        }

        /// <summary>当前借出未归还的实例总数。诊断用。</summary>
        public static int ActiveInstanceCount
        {
            get { return CurrentOrThrow.ActiveInstanceCount; }
        }

        /// <summary>模块累计秒数，用于空闲卸载计时，诊断用。</summary>
        public static double TotalSeconds
        {
            get { return CurrentOrThrow.TotalSeconds; }
        }

        /// <summary>资源键是否已经加载完成且资源有效。热路径，不分配。</summary>
        /// <param name="key">资源键，可为 null。</param>
        /// <returns>已加载完成时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool IsLoaded(string key)
        {
            return CurrentOrThrow.IsLoaded(key);
        }

        /// <summary>资源键当前的引用计数，包含实例池持有的引用。热路径，不分配。</summary>
        /// <param name="key">资源键，可为 null。</param>
        /// <returns>引用计数；键不存在时为 0。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static int GetRefCount(string key)
        {
            return CurrentOrThrow.GetRefCount(key);
        }

        /// <summary>
        /// 异步加载资源，完成后在主线程回调一次。成功时持有一个引用，调用方必须 <see cref="Release"/>。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onLoaded">成功回调，不得为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void LoadAsync<T>(string key, Action<T> onLoaded, Action<string> onFailed = null)
            where T : UnityEngine.Object
        {
            CurrentOrThrow.LoadAsync(key, onLoaded, onFailed);
        }

        /// <summary>
        /// 异步加载任意类型的 Unity 资源，包括贴图、材质、音频、文本、动画和 ScriptableObject。
        /// 成功时持有一个引用，调用方必须 <see cref="Release"/>。
        /// </summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onLoaded">成功回调，不得为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void LoadAnyAsync(string key, Action<UnityEngine.Object> onLoaded, Action<string> onFailed = null)
        {
            CurrentOrThrow.LoadAnyAsync(key, onLoaded, onFailed);
        }

        /// <summary>同步加载资源，会阻塞主线程，只能用于启动期或过场。成功时持有一个引用。</summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <returns>加载好的资源；失败时返回 null。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static T Load<T>(string key)
            where T : UnityEngine.Object
        {
            return CurrentOrThrow.Load<T>(key);
        }

        /// <summary>同步加载任意 Unity 资源，会阻塞主线程，只能用于启动期或过场。成功时持有一个引用。</summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <returns>加载好的资源；失败时返回 null。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static UnityEngine.Object LoadAny(string key)
        {
            return CurrentOrThrow.LoadAny(key);
        }

        /// <summary>读取已经加载的资源，不加引用也不触发加载。热路径，不分配。</summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，可为 null。</param>
        /// <returns>已加载且类型匹配的资源；否则返回 null。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static T Get<T>(string key)
            where T : UnityEngine.Object
        {
            return CurrentOrThrow.Get<T>(key);
        }

        /// <summary>归还一个引用，计数归零后按配置的空闲秒数延迟卸载。</summary>
        /// <param name="key">资源键，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void Release(string key)
        {
            CurrentOrThrow.Release(key);
        }

        /// <summary>预热一个资源，加载完成后归还临时引用，让它在空闲卸载窗口内保持可用。属于冷路径。</summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onReady">预热完成的回调，参数是资源键，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void PrewarmAsync(string key, Action<string> onReady = null, Action<string> onFailed = null)
        {
            CurrentOrThrow.PrewarmAsync(key, onReady, onFailed);
        }

        /// <summary>用已经加载的预制体创建实例池并把缓存预热到目标数量，分帧进行。属于冷路径。</summary>
        /// <param name="key">已经加载完成的预制体资源键。</param>
        /// <param name="count">目标缓存数量，必须大于等于 0。</param>
        /// <returns>已经排队或目标已满足返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool SchedulePrewarmInstances(string key, int count)
        {
            return CurrentOrThrow.SchedulePrewarmInstances(key, count);
        }

        /// <summary>异步加载预制体并把实例池预热到目标数量，属于冷路径。</summary>
        /// <param name="key">预制体资源键。</param>
        /// <param name="count">目标缓存数量，必须大于等于 0。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <param name="onReady">预热完成的回调，参数是资源键，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void PrewarmInstancesAsync(
            string key,
            int count,
            string poolName = null,
            Action<string> onReady = null,
            Action<string> onFailed = null)
        {
            CurrentOrThrow.PrewarmInstancesAsync(key, count, poolName, onReady, onFailed);
        }

        /// <summary>用已经加载的预制体创建实例，优先复用池里的缓存。属于冷路径。</summary>
        /// <param name="key">已经加载完成的预制体资源键。</param>
        /// <param name="parent">挂载父节点，可为 null；为 null 时挂到当前激活场景根。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <returns>可用的实例；资源未加载或不是 GameObject 时返回 null。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static GameObject Instantiate(string key, Transform parent = null, string poolName = null)
        {
            return CurrentOrThrow.Instantiate(key, parent, poolName);
        }

        /// <summary>异步创建实例：按需加载预制体再走实例池，成功后归还临时引用。</summary>
        /// <param name="key">预制体资源键。</param>
        /// <param name="parent">挂载父节点，可为 null；为 null 时挂到当前激活场景根。</param>
        /// <param name="onInstantiated">成功回调，不得为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onInstantiated"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void InstantiateAsync(
            string key,
            Transform parent,
            Action<GameObject> onInstantiated,
            Action<string> onFailed,
            string poolName = null)
        {
            CurrentOrThrow.InstantiateAsync(key, parent, onInstantiated, onFailed, poolName);
        }

        /// <summary>把实例归还到池，实例被停用并挂回池根节点。热路径，不分配。</summary>
        /// <param name="instance">要归还的实例，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void ReturnInstance(GameObject instance)
        {
            CurrentOrThrow.ReturnInstance(instance);
        }

        /// <summary>销毁某个预制体的全部缓存实例，保留池和资源引用。</summary>
        /// <param name="key">预制体资源键。</param>
        /// <returns>实际销毁的缓存实例数量。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static int ClearInstances(string key)
        {
            return CurrentOrThrow.ClearInstances(key);
        }

        /// <summary>销毁某个预制体的实例池并归还池持有的资源引用。</summary>
        /// <param name="key">预制体资源键。</param>
        /// <returns>池被销毁时返回 true；还有实例借出时返回 false。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool DestroyInstancePool(string key)
        {
            return CurrentOrThrow.DestroyInstancePool(key);
        }

        /// <summary>立即清理所有没有引用的资源，并可选地回收不可达的原生对象。属于冷路径。</summary>
        /// <param name="unloadUnusedAssets">true 时调用一次 <see cref="Resources.UnloadUnusedAssets"/>。</param>
        /// <returns>实际移除的资源条目数量。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static int TrimUnused(bool unloadUnusedAssets = true)
        {
            return CurrentOrThrow.TrimUnused(unloadUnusedAssets);
        }

        /// <summary>
        /// 装入资源服务。只由 <c>UnityRuntimeBootstrap</c> 在安装 Unity 运行时期间调用一次，
        /// 业务代码不调用。同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">资源服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IResourceService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("资源服务已初始化，先关闭已安装的 Unity 运行时。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下资源服务。只由 <c>UnityRuntimeBootstrap</c> 在关闭资源模块之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        private static IResourceService CurrentOrThrow
        {
            get
            {
                IResourceService service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "资源服务未初始化：先让 UnityRuntimeBootstrap 安装 Unity 运行时。");
                }

                return service;
            }
        }
    }
}
