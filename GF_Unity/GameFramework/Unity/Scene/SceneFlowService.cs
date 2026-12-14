using System;

namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// Unity 场景流程模块的静态访问类，位于 Unity 层。业务和 Lua 通过本类型按场景键切换场景，
    /// 不持有 <see cref="SceneFlowModule"/>，也不自己调用状态机。
    /// <para>
    /// 驱动：模块实例由 <c>UnityRuntimeBootstrap</c> 在启动期创建并调用一次 <see cref="Initialize"/> 装入；
    /// 每拍 <c>Tick</c> 由宿主在 PlayerLoop 回调里调用，不进本类型。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不创建、不释放模块。
    /// 每个成员只做一次转发：查询类成员不分配，登记和切换属于冷路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class SceneFlowService
    {
        /// <summary>已装入的场景流程服务。为 null 表示 Unity 运行时还没安装。</summary>
        private static ISceneFlowService _service;

        /// <summary>是否已装入场景流程服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>当前状态是否有可用场景。热路径，不分配。</summary>
        public static bool IsReady
        {
            get { return CurrentOrThrow.IsReady; }
        }

        /// <summary>当前状态的场景键；没有当前状态时是空字符串。热路径，不分配。</summary>
        public static string CurrentKey
        {
            get { return CurrentOrThrow.CurrentKey; }
        }

        /// <summary>当前状态的场景加载进度，0 到 1。热路径，不分配。</summary>
        public static float Progress
        {
            get { return CurrentOrThrow.Progress; }
        }

        /// <summary>已登记的场景数量，诊断用。</summary>
        public static int StateCount
        {
            get { return CurrentOrThrow.StateCount; }
        }

        /// <summary>场景键是否已经登记。热路径，不分配。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>登记过时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool Contains(string key)
        {
            return CurrentOrThrow.Contains(key);
        }

        /// <summary>登记一个 C# 场景状态。</summary>
        /// <param name="state">场景状态实例，不得为 null。本类型不持有所有权。</param>
        /// <returns>登记成功返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool Register(SceneStateBase state)
        {
            return CurrentOrThrow.Register(state);
        }

        /// <summary>登记一个脚本驱动的场景，回调用 <see cref="SceneStateCallbacks"/> 接收。</summary>
        /// <param name="key">场景键，不得为 null 或空字符串。</param>
        /// <param name="address">Addressables 场景地址，可为 null 或空字符串。</param>
        /// <param name="unloadOnExit">离开时是否卸载场景。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景。</param>
        /// <param name="callbacks">回调对象，不得为 null。登记表取得回调所有权。</param>
        /// <returns>登记成功返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool RegisterScripted(
            string key,
            string address,
            bool unloadOnExit,
            bool activateOnLoad,
            SceneStateCallbacks callbacks)
        {
            return CurrentOrThrow.RegisterScripted(key, address, unloadOnExit, activateOnLoad, callbacks);
        }

        /// <summary>注销一个脚本场景并释放它的回调。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>注销成功返回 true；正在运行或没有登记时返回 false。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool UnregisterScripted(string key)
        {
            return CurrentOrThrow.UnregisterScripted(key);
        }

        /// <summary>按场景键切换。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>切换结果，取值见 <see cref="SceneTransitionResult"/>。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static SceneTransitionResult ChangeScene(string key)
        {
            return CurrentOrThrow.ChangeScene(key);
        }

        /// <summary>按状态类型切换。</summary>
        /// <typeparam name="TState">场景状态的静态类型，必须与注册时的运行时类型一致。</typeparam>
        /// <returns>切换结果，取值见 <see cref="SceneTransitionResult"/>。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static SceneTransitionResult ChangeScene<TState>()
            where TState : SceneStateBase
        {
            return CurrentOrThrow.ChangeScene<TState>();
        }

        /// <summary>按场景键取回 C# 状态实例。冷路径，不分配。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <param name="state">取到的状态；没有登记时是 null。</param>
        /// <returns>找到时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool TryGetState(string key, out SceneStateBase state)
        {
            return CurrentOrThrow.TryGetState(key, out state);
        }

        /// <summary>
        /// 装入场景流程服务。只由 <c>UnityRuntimeBootstrap</c> 在安装 Unity 运行时期间调用一次，
        /// 业务代码不调用。同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">场景流程服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(ISceneFlowService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("场景流程服务已初始化，先关闭已安装的 Unity 运行时。");
            }

            _service = service;
        }

        /// <summary>卸下场景流程服务。只清引用，不释放实例；未初始化时是空操作。</summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        private static ISceneFlowService CurrentOrThrow
        {
            get
            {
                ISceneFlowService service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "场景流程服务未初始化：先让 UnityRuntimeBootstrap 安装 Unity 运行时。");
                }

                return service;
            }
        }
    }
}
