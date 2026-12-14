namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// 场景流程接口，位于 Unity 层。把「一个场景对应一个状态机状态」收成模块契约：业务按场景键切换，
    /// 状态机驱动对应状态的生命周期，状态在进入时加载场景、离开时卸载场景。
    /// <para>
    /// 职责：登记场景状态、按场景键切换、报告当前场景和进度。不直接调用 Addressables，
    /// 也不管理加载界面 —— 那两件事分别由 <see cref="ISceneService"/> 和状态自己负责。
    /// </para>
    /// <para>
    /// 关系：一个 <see cref="SceneStateBase"/> 对应一个场景键和一个场景地址；<see cref="SceneFlowModule"/>
    /// 内部持有一台 <c>StateMachine&lt;SceneFlowContext&gt;</c>，状态机就是场景管理器。
    /// </para>
    /// <para>
    /// 寿命与分配：状态实例由调用方在启动期创建并注册，模块不创建也不池化它们；注册和切换是冷路径，
    /// <see cref="IsReady"/>、<see cref="CurrentKey"/>、<see cref="Progress"/> 和 <see cref="Contains"/> 不分配。
    /// </para>
    /// <para>线程：所有成员只在 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public interface ISceneFlowService
    {
        /// <summary>
        /// 当前状态是否有可用场景。没有任何当前状态，或当前状态的场景还在加载、加载失败时返回 false；
        /// 纯逻辑状态在进入后立即为 true。热路径，不分配。
        /// </summary>
        bool IsReady { get; }

        /// <summary>当前状态的场景键；没有当前状态时是空字符串。热路径，不分配。</summary>
        string CurrentKey { get; }

        /// <summary>当前状态的场景加载进度，0 到 1；没有当前状态时是 0。热路径，不分配。</summary>
        float Progress { get; }

        /// <summary>已登记的场景数量（C# 状态加脚本场景），诊断用。两个查找表计数相加，热路径也可调用。</summary>
        int StateCount { get; }

        /// <summary>场景键是否已经登记。热路径，不分配。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>登记过时返回 true。</returns>
        bool Contains(string key);

        /// <summary>
        /// 登记一个 C# 场景状态。状态键不能为空，也不能和已经登记的状态键重复；
        /// 同一个状态类型只能登记一个实例。注册成功会立即调用状态的 <c>OnInit</c>。
        /// </summary>
        /// <param name="state">场景状态实例，不得为 null。模块持有引用但不释放实例。</param>
        /// <returns>登记成功返回 true；参数非法、键重复、类型重复或流程已关闭时返回 false。</returns>
        bool Register(SceneStateBase state);

        /// <summary>
        /// 登记一个脚本驱动的场景。回调对象实现 <see cref="SceneStateCallbacks"/>，在对应生命周期里收到通知；
        /// 同一模块里脚本场景共用一个状态实现，切换时交替使用两个内部实例，保证状态机正常执行守卫和生命周期。
        /// </summary>
        /// <param name="key">场景键，不得为 null 或空字符串。</param>
        /// <param name="address">Addressables 场景地址，可为 null 或空字符串，表示纯逻辑场景。</param>
        /// <param name="unloadOnExit">离开时是否卸载场景。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景。</param>
        /// <param name="callbacks">回调对象，不得为 null。登记表取得回调所有权，注销或关闭时调用一次
        /// <see cref="SceneStateCallbacks.OnSceneDispose"/>；实例本身由调用方释放。</param>
        /// <returns>登记成功返回 true；参数非法、键重复或流程已关闭时返回 false。</returns>
        bool RegisterScripted(
            string key,
            string address,
            bool unloadOnExit,
            bool activateOnLoad,
            SceneStateCallbacks callbacks);

        /// <summary>
        /// 注销一个脚本场景并调用它的 <see cref="SceneStateCallbacks.OnSceneDispose"/>。
        /// 当前正在运行这个脚本场景时拒绝注销，先切换到别的状态再注销。
        /// </summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>注销成功返回 true；没有登记、是 C# 状态或正在运行时返回 false。</returns>
        bool UnregisterScripted(string key);

        /// <summary>
        /// 按场景键切换。<see cref="SceneTransitionResult.Started"/> 只表示目标状态已经进入、加载已经发起，
        /// 加载结果由状态的场景回调通知。
        /// </summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>切换结果，取值见 <see cref="SceneTransitionResult"/>。</returns>
        SceneTransitionResult ChangeScene(string key);

        /// <summary>按状态类型切换，状态必须已经 <see cref="Register"/> 过。</summary>
        /// <typeparam name="TState">场景状态的静态类型，必须与注册时的运行时类型一致。</typeparam>
        /// <returns>切换结果，取值见 <see cref="SceneTransitionResult"/>。</returns>
        SceneTransitionResult ChangeScene<TState>()
            where TState : SceneStateBase;

        /// <summary>按场景键取回 C# 状态实例。脚本场景不在其中，返回 false。冷路径，不分配。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <param name="state">取到的状态；没有登记时是 null。调用方不取得所有权。</param>
        /// <returns>找到时返回 true。</returns>
        bool TryGetState(string key, out SceneStateBase state);
    }
}
