namespace GameFramework.Fsm
{
    /// <summary>
    /// 状态机中的一个状态，位于 Core。由宿主在启动期创建并注册到
    /// <see cref="StateMachine{TContext}"/>，之后由状态机在每次进入、每拍更新、暂停和退出时回调。
    /// <para>
    /// 生命周期顺序：注册时调用一次 <see cref="OnInit"/>，之后每次进入调用 <see cref="CanEnter"/> 和
    /// <see cref="OnEnter"/>，激活期间调用 <see cref="OnUpdate"/> 与 <see cref="OnLateUpdate"/>，
    /// 暂停时调用 <see cref="OnPause"/>，恢复时调用 <see cref="OnResume"/>，离开时调用
    /// <see cref="OnExit"/>，状态机清空时调用 <see cref="OnDispose"/>。
    /// </para>
    /// <para>
    /// 线程：所有回调都在主拍调用，不从 IO 线程进入。实现里不要阻塞主线程。
    /// 状态实例由调用方创建并持有，状态机不复制、不池化它；清空状态机时状态机只调用
    /// <see cref="OnDispose"/>，不释放实例本身。
    /// </para>
    /// <para>
    /// 状态机捕获回调抛出的异常并写 Error 日志，然后继续运行。守卫抛异常按返回 false 处理。
    /// </para>
    /// </summary>
    /// <typeparam name="TContext">状态共享的上下文类型，必须是引用类型，避免装箱。由宿主创建并持有。</typeparam>
    public interface IState<TContext>
        where TContext : class
    {
        /// <summary>
        /// 状态注册到状态机时调用一次，早于任何 <see cref="OnEnter"/>。
        /// 实现里可以缓存 <see cref="StateMachine{TContext}"/> 和上下文引用，但不要假设其他状态已经注册完成。
        /// </summary>
        /// <param name="machine">注册本状态的状态机，不得为 null。状态机不持有本状态的所有权。</param>
        void OnInit(StateMachine<TContext> machine);

        /// <summary>
        /// 切换进入本状态前的守卫。返回 false 时切换被拒绝，当前状态不会退出。
        /// 默认实现通常返回 true；需要前置条件时在这里查询上下文。
        /// </summary>
        /// <returns>允许进入时返回 true；拒绝时返回 false，状态机返回 <see cref="StateChangeResult.RejectedByTarget"/>。</returns>
        bool CanEnter();

        /// <summary>
        /// 切换离开本状态前的守卫。返回 false 时切换被拒绝，本状态保持激活。
        /// </summary>
        /// <returns>允许离开时返回 true；拒绝时返回 false，状态机返回 <see cref="StateChangeResult.RejectedByCurrent"/>。</returns>
        bool CanExit();

        /// <summary>
        /// 本状态成为当前状态后调用。进入态数据在这里重置，动画、订阅和计时器在这里启动。
        /// 回调里可以再次请求切换，状态机会把请求排队到本轮切换末尾。
        /// </summary>
        void OnEnter();

        /// <summary>
        /// 本状态处于激活态时每拍调用一次，由宿主的主循环驱动。暂停期间不调用。
        /// 热路径：实现里不要分配，不要做阻塞 IO。
        /// </summary>
        /// <param name="deltaTime">距离上一拍的秒数，由宿主提供。</param>
        void OnUpdate(float deltaTime);

        /// <summary>
        /// 同一拍内所有普通更新结束后调用，供需要晚于其他系统执行的逻辑使用。暂停期间不调用。
        /// 热路径：实现里不要分配。
        /// </summary>
        /// <param name="deltaTime">距离上一拍的秒数，与同一拍 <see cref="OnUpdate"/> 收到的一致。</param>
        void OnLateUpdate(float deltaTime);

        /// <summary>
        /// 状态机暂停时调用一次，表示本状态暂时不再收到更新。实现里可以播放暂停表现。
        /// 暂停期间切换进来的新状态也会在进入后收到一次本回调。
        /// </summary>
        void OnPause();

        /// <summary>
        /// 状态机恢复时调用一次，表示本状态重新开始收到更新。实现里可以恢复表现和计时器。
        /// </summary>
        void OnResume();

        /// <summary>
        /// 本状态不再是当前状态时调用。离开态数据、动画、订阅和计时器在这里清理。
        /// 回调里可以再次请求切换，状态机会把请求排队到本轮切换末尾。
        /// </summary>
        void OnExit();

        /// <summary>
        /// 状态机清空或释放时对每个已注册状态调用一次，最后调用。实现里释放本状态持有的非托管资源、
        /// 清空缓存和引用。状态机随后丢弃注册表，但不会释放状态实例本身。
        /// </summary>
        void OnDispose();
    }
}
