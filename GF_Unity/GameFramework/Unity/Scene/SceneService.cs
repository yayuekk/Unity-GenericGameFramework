using System;

namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// Unity 场景模块的静态访问类，位于 Unity 层。业务和 Lua 通过本类型加载、卸载和激活场景，
    /// 不持有 <see cref="SceneModule"/>，也不直接调用 Addressables 场景接口。
    /// <para>
    /// 驱动：模块实例由 <c>UnityRuntimeBootstrap</c> 在启动期创建并调用一次 <see cref="Initialize"/> 装入；
    /// 本类型不创建模块，也不驱动任何 Tick。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不拥有模块，不释放它。
    /// 每个成员只做一次转发：查询类成员不分配，加载和卸载属于冷路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class SceneService
    {
        /// <summary>已装入的场景服务。为 null 表示 Unity 运行时还没安装。</summary>
        private static ISceneService _service;

        /// <summary>是否已装入场景服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>当前激活的场景。没有激活场景时是默认值。</summary>
        public static UnityEngine.SceneManagement.Scene ActiveScene
        {
            get { return CurrentOrThrow.ActiveScene; }
        }

        /// <summary>已经加载完成的场景数量。诊断用。</summary>
        public static int LoadedCount
        {
            get { return CurrentOrThrow.LoadedCount; }
        }

        /// <summary>场景键是否已经加载完成。热路径，不分配。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>加载完成时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool IsLoaded(string key)
        {
            return CurrentOrThrow.IsLoaded(key);
        }

        /// <summary>场景加载进度，0 到 1。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>加载进度。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static float GetProgress(string key)
        {
            return CurrentOrThrow.GetProgress(key);
        }

        /// <summary>异步加载场景，完成后在主线程回调一次。</summary>
        /// <param name="key">场景地址，不得为 null 或空字符串。</param>
        /// <param name="mode">单场景还是叠加加载。</param>
        /// <param name="onLoaded">成功回调，不得为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景，默认 true。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void LoadAsync(
            string key,
            UnityEngine.SceneManagement.LoadSceneMode mode,
            Action<UnityEngine.SceneManagement.Scene> onLoaded,
            Action<string> onFailed = null,
            bool activateOnLoad = true)
        {
            CurrentOrThrow.LoadAsync(key, mode, onLoaded, onFailed, activateOnLoad);
        }

        /// <summary>异步卸载场景，完成后在主线程回调一次。</summary>
        /// <param name="key">场景地址，不得为 null。</param>
        /// <param name="onUnloaded">卸载成功回调，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void UnloadAsync(string key, Action onUnloaded = null, Action<string> onFailed = null)
        {
            CurrentOrThrow.UnloadAsync(key, onUnloaded, onFailed);
        }

        /// <summary>把已加载的场景设为激活场景。热路径，不分配。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>场景存在且设置成功时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool SetActive(string key)
        {
            return CurrentOrThrow.SetActive(key);
        }

        /// <summary>
        /// 装入场景服务。只由 <c>UnityRuntimeBootstrap</c> 在安装 Unity 运行时期间调用一次，
        /// 业务代码不调用。同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">场景服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(ISceneService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("场景服务已初始化，先关闭已安装的 Unity 运行时。");
            }

            _service = service;
        }

        /// <summary>卸下场景服务。只清引用，不释放实例；未初始化时是空操作。</summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        private static ISceneService CurrentOrThrow
        {
            get
            {
                ISceneService service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "场景服务未初始化：先让 UnityRuntimeBootstrap 安装 Unity 运行时。");
                }

                return service;
            }
        }
    }
}
