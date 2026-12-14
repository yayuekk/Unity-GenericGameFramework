namespace GameFramework.Fsm
{
    /// <summary>
    /// 一次状态切换请求的结果，位于 Core。由 <see cref="StateMachine{TContext}.ChangeState{TState}"/>
    /// 和 <see cref="StateMachine{TContext}.ChangeState(IState{TContext})"/> 返回，供调用方决定是否重试或放弃。
    /// <para>
    /// 不抛异常表达拒绝：目标未注册、守卫拒绝、状态机已释放都通过本枚举返回。
    /// 生命周期回调内部抛出的异常由状态机捕获并写日志，不影响本枚举的含义。
    /// </para>
    /// </summary>
    public enum StateChangeResult
    {
        /// <summary>目标状态已激活，旧状态已退出。</summary>
        Changed = 0,

        /// <summary>
        /// 请求发生在另一次切换的生命周期回调里，已排到本轮切换末尾处理。
        /// 只表示请求被接受，最终是否切换还要看守卫。
        /// </summary>
        Deferred = 1,

        /// <summary>目标状态就是当前状态，没有调用任何生命周期回调。</summary>
        SameState = 2,

        /// <summary>目标类型或目标实例没有注册到本状态机。</summary>
        NotRegistered = 3,

        /// <summary>当前状态的 <see cref="IState{TContext}.CanExit"/> 返回 false，切换未发生。</summary>
        RejectedByCurrent = 4,

        /// <summary>目标状态的 <see cref="IState{TContext}.CanEnter"/> 返回 false，切换未发生。</summary>
        RejectedByTarget = 5,

        /// <summary>
        /// 单次切换请求在生命周期回调里连续转移，超过状态机构造时给定的上限。
        /// 状态机停在最后一个已进入的状态，不再处理排队请求。
        /// </summary>
        TransitionLimitReached = 6,

        /// <summary>传入的目标为 null，或传入的实例不是该类型已注册的那个实例。</summary>
        InvalidState = 7,

        /// <summary>状态机正在 <see cref="StateMachine{TContext}.Clear"/> 或释放过程中，拒绝切换。</summary>
        Busy = 8,

        /// <summary>状态机已释放，不再接受注册和切换。</summary>
        Disposed = 9,
    }
}
