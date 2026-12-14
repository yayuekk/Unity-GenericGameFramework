using System;
using UnityEngine;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// Unity 界面模块的静态访问类，位于 Unity 层。业务和 Lua 通过本类型按资源键打开、关闭面板，
    /// 不持有 <see cref="UIModule"/>，也不直接操作 Canvas、层级根节点或视图实例。
    /// <para>
    /// 驱动：模块实例由 <c>UnityRuntimeBootstrap</c> 在启动期创建并调用一次 <see cref="Initialize"/> 装入；
    /// 本类型不创建模块，也不驱动 Tick。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不拥有模块，不释放它。
    /// 每个成员只做一次转发：查询和关闭不分配，打开和创建子视图属于冷路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class UIService
    {
        /// <summary>已装入的界面服务。为 null 表示 Unity 运行时还没安装。</summary>
        private static IUIService _service;

        /// <summary>是否已装入界面服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>当前打开的面板数量。诊断用。</summary>
        public static int OpenCount
        {
            get { return CurrentOrThrow.OpenCount; }
        }

        /// <summary>当前缓存中等待复用的面板数量，诊断用。</summary>
        public static int CacheCount
        {
            get { return CurrentOrThrow.CacheCount; }
        }

        /// <summary>关闭后的缓存秒数；0 表示关闭即卸载。</summary>
        public static float CacheSeconds
        {
            get { return CurrentOrThrow.CacheSeconds; }
        }

        /// <summary>指定资源键的面板是否已经打开。热路径，不分配。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>已经打开时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool IsOpen(string key)
        {
            return CurrentOrThrow.IsOpen(key);
        }

        /// <summary>异步打开面板，面板已经打开时直接回调现有实例。</summary>
        /// <param name="key">面板预制体资源键，不得为 null 或空字符串。</param>
        /// <param name="onOpened">成功回调，不得为 null；参数是打开后的视图。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onOpened"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void OpenAsync(string key, Action<UIViewBase> onOpened, Action<string> onFailed = null)
        {
            CurrentOrThrow.OpenAsync(key, onOpened, onFailed);
        }

        /// <summary>关闭指定面板；默认隐藏并进入缓存。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>找到并关闭时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool Close(string key)
        {
            return CurrentOrThrow.Close(key);
        }

        /// <summary>关闭指定面板。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <param name="immediate">true 表示不缓存，直接卸载并归还实例池。</param>
        /// <returns>找到并关闭时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool Close(string key, bool immediate)
        {
            return CurrentOrThrow.Close(key, immediate);
        }

        /// <summary>关闭打开顺序最靠后的面板。热路径，不分配额外对象。</summary>
        /// <returns>关闭成功时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool CloseTop()
        {
            return CurrentOrThrow.CloseTop();
        }

        /// <summary>按从新到旧的顺序关闭全部面板，默认进入缓存。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void CloseAll()
        {
            CurrentOrThrow.CloseAll();
        }

        /// <summary>关闭全部面板。</summary>
        /// <param name="releaseCache">true 表示连缓存一起卸载并归还实例池。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void CloseAll(bool releaseCache)
        {
            CurrentOrThrow.CloseAll(releaseCache);
        }

        /// <summary>取面板当前状态；没有打开或缓存时返回 <see cref="UIViewStatus.None"/>。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>当前状态。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static UIViewStatus GetStatus(string key)
        {
            return CurrentOrThrow.GetStatus(key);
        }

        /// <summary>取面板视图实例；没有打开或缓存时返回 null。只给诊断和 C# 业务使用。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>缓存的视图实例或 null。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static UIViewBase GetView(string key)
        {
            return CurrentOrThrow.GetView(key);
        }

        /// <summary>异步创建子视图，挂到父视图下面并跟随父视图生命周期。</summary>
        /// <param name="owner">父视图，不得为 null。</param>
        /// <param name="key">子视图预制体资源键，不得为空。</param>
        /// <param name="parent">挂载父节点，可为 null。</param>
        /// <param name="onLoaded">成功回调，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void CreateChildAsync(
            UIViewBase owner,
            string key,
            Transform parent,
            Action<UIViewBase> onLoaded,
            Action<string> onFailed)
        {
            CurrentOrThrow.CreateChildAsync(owner, key, parent, onLoaded, onFailed);
        }

        /// <summary>装入 Lua 桥。只由 Lua 启动流程在 Lua 虚拟机可用后调用一次。</summary>
        /// <param name="bridge">Lua 桥实现，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="bridge"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void InstallLuaBridge(IUILuaBridge bridge)
        {
            CurrentOrThrow.InstallLuaBridge(bridge);
        }

        /// <summary>卸下 Lua 桥并释放常驻 MVC。UI 模块关闭或 Lua 关闭时调用，重复调用是空操作。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void UninstallLuaBridge()
        {
            CurrentOrThrow.UninstallLuaBridge();
        }

        /// <summary>
        /// 装入界面服务。只由 <c>UnityRuntimeBootstrap</c> 在安装 Unity 运行时期间调用一次，
        /// 业务代码不调用。同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">界面服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IUIService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("界面服务已初始化：先调用 UIService.Shutdown 再装入另一个实例。");
            }

            _service = service;
        }

        /// <summary>卸下界面服务。只清引用，不释放实例；未初始化时是空操作。</summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        private static IUIService CurrentOrThrow
        {
            get
            {
                IUIService service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "界面服务未初始化：先调用 UIService.Initialize 装入 UIModule。");
                }

                return service;
            }
        }
    }
}
