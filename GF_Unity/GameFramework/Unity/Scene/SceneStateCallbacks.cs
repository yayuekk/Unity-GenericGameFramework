namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// 脚本驱动的场景状态回调，位于 Unity 层。给不方便写 C# 状态类的一方（目前是 Lua）使用：
    /// <see cref="ISceneFlowService.RegisterScripted(string, string, bool, bool, SceneStateCallbacks)"/> 登记一份回调，
    /// 由 <see cref="ScriptedSceneStateBase"/> 在状态生命周期里逐个转发。
    /// <para>
    /// 职责：只接收回调，不加载场景、不管理状态。场景的进入、加载完成、失败、退出和卸载顺序仍由
    /// <see cref="SceneStateBase"/> 决定。
    /// </para>
    /// <para>
    /// 寿命与分配：实例由登记方创建并持有，注销或流程关闭时收到一次 <see cref="OnSceneDispose"/>；
    /// 每个方法默认空实现，只在登记方重写时才产生调用。脚本适配器可以在这里预分配参数数组。
    /// </para>
    /// <para>线程：所有回调都在 Unity 主线程调用，没有锁；<see cref="OnSceneUpdate"/> 是每拍热路径。</para>
    /// </summary>
    public abstract class SceneStateCallbacks
    {
        /// <summary>
        /// 状态已经进入、场景加载已发起（或无需加载）时调用。适合显示加载界面。
        /// 在 <see cref="SceneStateBase"/> 的进入回调里同步调用，此时<see cref="SceneStateBase.IsSceneReady"/> 仍为 false。
        /// </summary>
        public virtual void OnSceneEnter()
        {
        }

        /// <summary>
        /// 场景加载完成并且已经激活时调用一次。没有场景地址的纯逻辑状态在进入的同一拍收到本回调，
        /// 参数是默认值。回调抛异常由状态机捕获并写 Error，不中断流程。
        /// </summary>
        /// <param name="scene">加载好的场景；纯逻辑状态是默认值，读取前先判断 <c>IsValid()</c>。</param>
        public virtual void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene)
        {
        }

        /// <summary>
        /// 场景加载失败时调用一次。失败后状态仍是当前状态，业务可以展示错误或切换到备用状态。
        /// </summary>
        /// <param name="error">失败原因，不得为 null。</param>
        public virtual void OnSceneFailed(string error)
        {
        }

        /// <summary>
        /// 状态即将离开时调用，早于卸载请求。适合关闭界面、取消订阅。
        /// </summary>
        public virtual void OnSceneExit()
        {
        }

        /// <summary>
        /// 场景卸载完成时调用。当前状态已经切换到别的状态，或者整个流程正在关闭。
        /// 没有加载场景或 <see cref="SceneStateBase.UnloadOnExit"/> 为 false 时不会调用。
        /// </summary>
        public virtual void OnSceneUnloaded()
        {
        }

        /// <summary>
        /// 当前状态处于激活态时每拍调用。热路径：实现里不要分配、不要做阻塞 IO。
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数，由宿主提供；暂停时是 0。</param>
        public virtual void OnSceneUpdate(float deltaSeconds)
        {
        }

        /// <summary>
        /// 注销或流程关闭时调用一次，用来释放回调持有的资源（例如 Lua 的函数引用）。
        /// 实现必须可重复调用，第二次起是空操作。
        /// </summary>
        public virtual void OnSceneDispose()
        {
        }
    }
}
