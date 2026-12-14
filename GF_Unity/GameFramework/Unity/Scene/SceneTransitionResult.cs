namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// 场景流程切换的结果，位于 Unity 层。由 <see cref="ISceneFlowService.ChangeScene(string)"/> 系列返回，
    /// 把 Core 状态机的 <c>StateChangeResult</c> 收窄成本层语义。
    /// <para>
    /// 注意：<see cref="Started"/> 只表示目标状态已经进入、场景加载已经发起，不表示场景已经加载完成；
    /// 加载结果通过状态基类的场景回调通知。
    /// </para>
    /// <para>线程：只在 Unity 主线程产生和读取，值类型不装箱。</para>
    /// </summary>
    public enum SceneTransitionResult
    {
        /// <summary>目标状态已经成为当前状态，场景开始加载。加载完成或失败由状态回调通知。</summary>
        Started = 0,

        /// <summary>目标就是当前场景状态，没有调用任何生命周期回调。</summary>
        AlreadyCurrent = 1,

        /// <summary>没有登记这个场景键或状态类型。</summary>
        NotFound = 2,

        /// <summary>当前状态的 <c>CanExit</c> 或目标状态的 <c>CanEnter</c> 返回 false，切换被取消。</summary>
        Rejected = 3,

        /// <summary>正在一轮切换里发起请求，已经排队到本轮末尾应用。</summary>
        Queued = 4,

        /// <summary>场景流程已关闭，或状态机正在清理，当前不能切换。</summary>
        Unavailable = 5,

        /// <summary>传入的状态实例不是注册时的同一个，或参数非法。</summary>
        Invalid = 6,
    }
}
