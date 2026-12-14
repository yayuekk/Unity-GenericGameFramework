using System;

namespace GameFramework.Fsm
{
    /// <summary>
    /// 状态基类，位于 Core。把 <see cref="IState{TContext}"/> 的生命周期回调变成可重写的虚方法，
    /// 并缓存所属状态机，让派生状态直接访问上下文和切换入口。
    /// <para>
    /// 由宿主在启动期创建并注册到 <see cref="StateMachine{TContext}"/>，之后由状态机驱动。
    /// 状态实例与状态机同寿命，属于启动期长生命，不在每拍创建。
    /// </para>
    /// <para>
    /// 派生类只重写自己关心的回调；没有重写的回调为空实现。
    /// 线程：所有回调都在主拍调用，与状态机一致。
    /// </para>
    /// </summary>
    /// <typeparam name="TContext">状态共享的上下文类型，必须是引用类型。</typeparam>
    public abstract class StateBase<TContext> : IState<TContext>
        where TContext : class
    {
        /// <summary>
        /// 注册本状态的状态机。由状态机在 <see cref="IState{TContext}.OnInit"/> 里写入一次，
        /// 之后保持不变；状态机清空后仍保留引用，便于状态再次注册。
        /// </summary>
        private StateMachine<TContext>? _machine;

        /// <summary>
        /// 所属状态机。未注册时访问会抛 <see cref="InvalidOperationException"/>，
        /// 避免派生类在 <see cref="OnInit"/> 之前悄悄拿到 null。
        /// </summary>
        protected StateMachine<TContext> Machine
        {
            get
            {
                StateMachine<TContext>? machine = _machine;
                if (machine == null)
                {
                    throw new InvalidOperationException("状态尚未注册到状态机。");
                }

                return machine;
            }
        }

        /// <summary>状态机的上下文对象，等价于 <see cref="Machine"/> 的 <see cref="StateMachine{TContext}.Context"/>。</summary>
        protected TContext Context
        {
            get { return Machine.Context; }
        }

        /// <summary>
        /// 状态注册时调用一次，此时 <see cref="Machine"/> 和 <see cref="Context"/> 已可用。
        /// 用于缓存引用或做一次性初始化，默认空实现。
        /// </summary>
        protected virtual void OnInit()
        {
        }

        /// <summary>
        /// 进入前的守卫，默认允许进入。派生类在这里查询上下文，返回 false 可拒绝切换。
        /// </summary>
        /// <returns>允许进入时返回 true。</returns>
        public virtual bool CanEnter()
        {
            return true;
        }

        /// <summary>
        /// 离开前的守卫，默认允许离开。派生类在这里查询上下文，返回 false 可拒绝切换。
        /// </summary>
        /// <returns>允许离开时返回 true。</returns>
        public virtual bool CanExit()
        {
            return true;
        }

        /// <summary>进入本状态后调用，默认空实现。</summary>
        public virtual void OnEnter()
        {
        }

        /// <summary>激活期间每拍调用，默认空实现。热路径，派生实现不要分配。</summary>
        /// <param name="deltaTime">距离上一拍的秒数。</param>
        public virtual void OnUpdate(float deltaTime)
        {
        }

        /// <summary>同一拍普通更新之后调用，默认空实现。热路径，派生实现不要分配。</summary>
        /// <param name="deltaTime">距离上一拍的秒数。</param>
        public virtual void OnLateUpdate(float deltaTime)
        {
        }

        /// <summary>状态机暂停时调用，默认空实现。</summary>
        public virtual void OnPause()
        {
        }

        /// <summary>状态机恢复时调用，默认空实现。</summary>
        public virtual void OnResume()
        {
        }

        /// <summary>离开本状态时调用，默认空实现。</summary>
        public virtual void OnExit()
        {
        }

        /// <summary>状态机清空时调用，默认空实现。</summary>
        public virtual void OnDispose()
        {
        }

        /// <summary>
        /// 接收状态机的初始化回调，写入状态机引用后转给派生类的 <see cref="OnInit"/>。
        /// 只由状态机调用。
        /// </summary>
        /// <param name="machine">注册本状态的状态机，不得为 null。</param>
        void IState<TContext>.OnInit(StateMachine<TContext> machine)
        {
            if (machine == null)
            {
                throw new ArgumentNullException(nameof(machine));
            }

            _machine = machine;
            OnInit();
        }

        /// <summary>
        /// 请求所属状态机切换到 <typeparamref name="TState"/>。
        /// 在生命周期回调里调用时会被排队到本轮切换末尾，不会嵌套执行。
        /// </summary>
        /// <typeparam name="TState">目标状态类型，必须已经注册到同一状态机。</typeparam>
        /// <returns>切换结果，取值见 <see cref="StateChangeResult"/>。</returns>
        protected StateChangeResult ChangeState<TState>()
            where TState : class, IState<TContext>
        {
            return Machine.ChangeState<TState>();
        }

        /// <summary>
        /// 判断当前状态是否正好是 <typeparamref name="TState"/>。
        /// </summary>
        /// <typeparam name="TState">要比较的状态类型。</typeparam>
        /// <returns>当前状态类型正好是该类型时返回 true。</returns>
        protected bool IsInState<TState>()
            where TState : class, IState<TContext>
        {
            return Machine.IsInState<TState>();
        }
    }
}
