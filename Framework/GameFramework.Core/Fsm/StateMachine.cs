using System;
using System.Collections.Generic;
using GameFramework.Logging;

namespace GameFramework.Fsm
{
    /// <summary>
    /// 泛型有限状态机，位于 Core。持有上下文、按类型注册状态、驱动当前状态的生命周期，
    /// 并把切换请求串行化。宿主在启动期创建状态和状态机，之后每拍调用 <see cref="Tick"/> 与
    /// <see cref="LateTick"/>。
    /// <para>
    /// 与常见实现相比，本类型有三点不同：
    /// 状态显式注册，不要求无参构造，可以使用构造参数和依赖注入；
    /// 生命周期回调里发起的切换会排队到本轮末尾，不会嵌套执行；
    /// 单次切换内的连续转移有上限，防止两个状态在 <see cref="IState{TContext}.OnEnter"/> 里互相切换导致栈溢出。
    /// </para>
    /// <para>
    /// 线程：只允许主拍调用全部成员，没有锁。状态和上下文由调用方创建并持有，状态机不释放它们。
    /// 状态机的注册表和当前状态引用属于启动期长生命；每拍路径不分配。
    /// </para>
    /// </summary>
    /// <typeparam name="TContext">状态共享的上下文类型，必须是引用类型，避免装箱。</typeparam>
    public sealed class StateMachine<TContext> : IDisposable
        where TContext : class
    {
        /// <summary>
        /// 状态共享的上下文。由构造函数传入，状态机存活期间不变；状态机不释放它。
        /// </summary>
        private readonly TContext _context;

        /// <summary>
        /// 按运行时类型注册的状态表。构造函数按 <c>stateCapacity</c> 一次分配，
        /// 容量不足时在注册的冷路径增长；<see cref="Clear"/> 和释放时清空。
        /// </summary>
        private readonly Dictionary<Type, IState<TContext>> _states;

        /// <summary>
        /// 单次顶层切换请求允许连续应用的状态数上限。由构造函数传入，状态机存活期间不变。
        /// </summary>
        private readonly int _maxTransitionsPerCall;

        /// <summary>
        /// 当前激活状态，没有进入任何状态时为 null。切换时先退出旧状态再写入新状态，
        /// <see cref="Clear"/> 和 <see cref="Stop"/> 时置空。
        /// </summary>
        private IState<TContext>? _current;

        /// <summary>
        /// 最近一次切换前激活的状态，供状态在 <see cref="IState{TContext}.OnEnter"/> 里查询来源。
        /// 首次进入和清空后为 null。
        /// </summary>
        private IState<TContext>? _previous;

        /// <summary>
        /// 切换过程中收到的下一个请求，只能有一个槽位，后到的覆盖先到的。
        /// 由 <see cref="ChangeState{TState}"/> 在 <c>_inTransition</c> 为 true 时写入，
        /// 本轮切换末尾取走并清空。
        /// </summary>
        private IState<TContext>? _pending;

        /// <summary>
        /// 是否正在执行一轮切换。为 true 时新的切换请求排队而不是立即应用。
        /// </summary>
        private bool _inTransition;

        /// <summary>
        /// 状态机是否处于暂停态。为 true 时 <see cref="Tick"/> 和 <see cref="LateTick"/> 不调用更新，
        /// 新进入的状态在进入后补一次 <see cref="IState{TContext}.OnPause"/>。
        /// </summary>
        private bool _paused;

        /// <summary>
        /// 是否正在 <see cref="Clear"/>。为 true 时拒绝注册和切换，避免状态清理过程中改注册表。
        /// </summary>
        private bool _clearing;

        /// <summary>
        /// 是否已释放。为 true 后 <see cref="Register{TState}"/> 和切换都返回拒绝，
        /// <see cref="Clear"/> 与 <see cref="Dispose"/> 再次调用是空操作。
        /// </summary>
        private bool _disposed;

        /// <summary>
        /// 创建一台状态机。构造函数只分配注册表，不创建任何状态。
        /// </summary>
        /// <param name="context">状态共享的上下文，不得为 null。状态机持有引用但不释放它。</param>
        /// <param name="stateCapacity">注册表初始容量，必须大于 0。按状态数量一次分配。</param>
        /// <param name="maxTransitionsPerCall">
        /// 单次顶层切换允许连续应用的状态数上限，必须大于 0。默认 16，
        /// 用来截断生命周期回调里形成的切换环。
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="stateCapacity"/> 或 <paramref name="maxTransitionsPerCall"/> 小于 1。
        /// </exception>
        public StateMachine(TContext context, int stateCapacity = 8, int maxTransitionsPerCall = 16)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (stateCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(stateCapacity), "注册表容量必须大于 0。");
            }

            if (maxTransitionsPerCall < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxTransitionsPerCall), "单次切换的连续转移上限必须大于 0。");
            }

            _context = context;
            _states = new Dictionary<Type, IState<TContext>>(stateCapacity);
            _maxTransitionsPerCall = maxTransitionsPerCall;
        }

        /// <summary>状态共享的上下文。由构造函数传入，状态机不持有它的所有权。</summary>
        public TContext Context
        {
            get { return _context; }
        }

        /// <summary>当前激活状态；还没有进入任何状态、已 <see cref="Stop"/> 或已清空时为 null。</summary>
        public IState<TContext>? CurrentState
        {
            get { return _current; }
        }

        /// <summary>当前激活状态的运行时类型；没有当前状态时为 null。</summary>
        public Type? CurrentStateType
        {
            get { return _current == null ? null : _current.GetType(); }
        }

        /// <summary>
        /// 最近一次切换前激活的状态。首次进入时为 null；
        /// <see cref="Clear"/>、<see cref="Stop"/> 和释放后也为 null。
        /// </summary>
        public IState<TContext>? PreviousState
        {
            get { return _previous; }
        }

        /// <summary>已注册的状态数量。用于诊断和自检，不参与每拍逻辑。</summary>
        public int StateCount
        {
            get { return _states.Count; }
        }

        /// <summary>状态机是否处于暂停态。暂停期间不调用 <see cref="IState{TContext}.OnUpdate"/> 和 <see cref="IState{TContext}.OnLateUpdate"/>。</summary>
        public bool IsPaused
        {
            get { return _paused; }
        }

        /// <summary>状态机是否已释放。释放后注册和切换都会被拒绝。</summary>
        public bool IsDisposed
        {
            get { return _disposed; }
        }

        /// <summary>
        /// 注册一个状态并立即调用它的 <see cref="IState{TContext}.OnInit"/>。
        /// 注册键是实例的运行时类型，重复注册同一类型返回 false。
        /// 启动期调用；注册表增长可能分配，不放在每拍路径。
        /// </summary>
        /// <typeparam name="TState">状态的静态类型，必须是引用类型并实现 <see cref="IState{TContext}"/>。</typeparam>
        /// <param name="state">要注册的状态实例，不得为 null。状态机持有引用但不释放实例本身。</param>
        /// <returns>注册成功返回 true；实例为 null、类型已存在、状态机已释放或 <see cref="IState{TContext}.OnInit"/> 抛异常时返回 false。</returns>
        public bool Register<TState>(TState state)
            where TState : class, IState<TContext>
        {
            if (state == null || _disposed || _clearing)
            {
                return false;
            }

            Type type = state.GetType();
            if (_states.ContainsKey(type))
            {
                return false;
            }

            try
            {
                state.OnInit(this);
            }
            catch (Exception exception)
            {
                ReportStateException("OnInit", state, exception);
                return false;
            }

            _states[type] = state;
            return true;
        }

        /// <summary>
        /// 按类型取出已注册的状态实例。冷路径，正常只在启动或诊断里调用。
        /// </summary>
        /// <typeparam name="TState">要查询的状态类型。</typeparam>
        /// <param name="state">已注册实例；未注册或类型不匹配时为 null。调用方不取得所有权。</param>
        /// <returns>找到并转换成功时返回 true。</returns>
        public bool TryGetState<TState>(out TState? state)
            where TState : class, IState<TContext>
        {
            if (_states.TryGetValue(typeof(TState), out IState<TContext>? registered))
            {
                state = registered as TState;
                return state != null;
            }

            state = null;
            return false;
        }

        /// <summary>
        /// 判断当前激活状态是否正好是 <typeparamref name="TState"/>。
        /// 只比较运行时类型，不做基类或接口匹配。
        /// </summary>
        /// <typeparam name="TState">要比较的状态类型。</typeparam>
        /// <returns>当前状态类型正好是该类型时返回 true。</returns>
        public bool IsInState<TState>()
            where TState : class, IState<TContext>
        {
            IState<TContext>? current = _current;
            return current != null && current.GetType() == typeof(TState);
        }

        /// <summary>
        /// 请求切换到 <typeparamref name="TState"/>。目标必须已经注册。
        /// 不在切换过程中时立即应用；在生命周期回调里调用时排队到本轮末尾，并返回
        /// <see cref="StateChangeResult.Deferred"/>。
        /// </summary>
        /// <typeparam name="TState">目标状态的静态类型，必须与注册时的运行时类型一致。</typeparam>
        /// <returns>切换结果，取值见 <see cref="StateChangeResult"/>。</returns>
        public StateChangeResult ChangeState<TState>()
            where TState : class, IState<TContext>
        {
            if (_disposed)
            {
                return StateChangeResult.Disposed;
            }

            if (_clearing)
            {
                return StateChangeResult.Busy;
            }

            if (!_states.TryGetValue(typeof(TState), out IState<TContext>? state))
            {
                return StateChangeResult.NotRegistered;
            }

            if (_inTransition)
            {
                _pending = state;
                return StateChangeResult.Deferred;
            }

            return ChangeStateCore(state);
        }

        /// <summary>
        /// 请求切换到已注册的某个状态实例。不在切换过程中时立即应用；
        /// 在生命周期回调里调用时排队到本轮末尾。
        /// </summary>
        /// <param name="state">已注册的状态实例，不得为 null，且必须是注册时的同一个实例。</param>
        /// <returns>切换结果，取值见 <see cref="StateChangeResult"/>。</returns>
        public StateChangeResult ChangeState(IState<TContext> state)
        {
            if (state == null)
            {
                return StateChangeResult.InvalidState;
            }

            if (_disposed)
            {
                return StateChangeResult.Disposed;
            }

            if (_clearing)
            {
                return StateChangeResult.Busy;
            }

            if (!_states.TryGetValue(state.GetType(), out IState<TContext>? registered))
            {
                return StateChangeResult.NotRegistered;
            }

            if (!ReferenceEquals(registered, state))
            {
                return StateChangeResult.InvalidState;
            }

            if (_inTransition)
            {
                _pending = state;
                return StateChangeResult.Deferred;
            }

            return ChangeStateCore(state);
        }

        /// <summary>
        /// 驱动当前状态的 <see cref="IState{TContext}.OnUpdate"/>。暂停或已释放时直接返回。
        /// 热路径：只有字段读取、空检查和一次接口调用，不分配。
        /// </summary>
        /// <param name="deltaTime">距离上一拍的秒数，由宿主提供。</param>
        public void Tick(float deltaTime)
        {
            if (_disposed || _paused)
            {
                return;
            }

            IState<TContext>? current = _current;
            if (current == null)
            {
                return;
            }

            try
            {
                current.OnUpdate(deltaTime);
            }
            catch (Exception exception)
            {
                ReportStateException("OnUpdate", current, exception);
            }
        }

        /// <summary>
        /// 驱动当前状态的 <see cref="IState{TContext}.OnLateUpdate"/>。暂停或已释放时直接返回。
        /// 热路径：只有字段读取、空检查和一次接口调用，不分配。
        /// </summary>
        /// <param name="deltaTime">距离上一拍的秒数，与同一拍 <see cref="Tick"/> 收到的一致。</param>
        public void LateTick(float deltaTime)
        {
            if (_disposed || _paused)
            {
                return;
            }

            IState<TContext>? current = _current;
            if (current == null)
            {
                return;
            }

            try
            {
                current.OnLateUpdate(deltaTime);
            }
            catch (Exception exception)
            {
                ReportStateException("OnLateUpdate", current, exception);
            }
        }

        /// <summary>
        /// 暂停状态机。当前状态收到一次 <see cref="IState{TContext}.OnPause"/>，之后
        /// <see cref="Tick"/> 和 <see cref="LateTick"/> 不再调用更新。重复调用是空操作。
        /// 暂停期间仍允许切换状态，新状态进入后会补一次 OnPause。
        /// <para>由宿主在主拍调用，不要从状态的生命周期回调里调用。</para>
        /// </summary>
        public void Pause()
        {
            if (_disposed || _clearing || _paused)
            {
                return;
            }

            _paused = true;
            IState<TContext>? current = _current;
            if (current == null)
            {
                return;
            }

            // 把暂停回调当成一轮切换：回调里发起的切换排队，回调返回后再按同一循环应用，
            // 不会因为 OnPause 里切到另一个状态、新状态又收到 OnPause 而递归下去。
            _inTransition = true;
            try
            {
                PauseState(current);
            }
            finally
            {
                _inTransition = false;
            }

            DrainPending();
        }

        /// <summary>
        /// 恢复状态机。当前状态收到一次 <see cref="IState{TContext}.OnResume"/>，之后重新接收更新。
        /// 未暂停或已释放时是空操作。
        /// <para>由宿主在主拍调用，不要从状态的生命周期回调里调用。</para>
        /// </summary>
        public void Resume()
        {
            if (_disposed || _clearing || !_paused)
            {
                return;
            }

            _paused = false;
            IState<TContext>? current = _current;
            if (current == null)
            {
                return;
            }

            // 与 Pause 对称：恢复回调里的切换排队到回调之后应用。
            _inTransition = true;
            try
            {
                ResumeState(current);
            }
            finally
            {
                _inTransition = false;
            }

            DrainPending();
        }

        /// <summary>
        /// 退出当前状态但保留全部注册。当前状态收到 <see cref="IState{TContext}.OnExit"/>，
        /// 之后 <see cref="CurrentState"/> 为 null，暂停态被清除。已注册状态不收到 OnDispose，
        /// 可以再次切换进入。没有当前状态或已释放时是空操作。
        /// <para>由宿主在主拍调用，不要从状态的生命周期回调里调用。Stop 的 OnExit 里发起的切换请求会被丢弃。</para>
        /// </summary>
        public void Stop()
        {
            if (_disposed || _clearing)
            {
                return;
            }

            IState<TContext>? current = _current;
            if (current == null)
            {
                return;
            }

            // Stop 期间发起的切换请求不应当把状态机带到另一个状态，排队后丢弃。
            _inTransition = true;
            try
            {
                ExitState(current);
            }
            finally
            {
                _inTransition = false;
                _pending = null;
                _current = null;
                _previous = null;
                _paused = false;
            }
        }

        /// <summary>
        /// 退出当前状态、对每个已注册状态调用 <see cref="IState{TContext}.OnDispose"/> 并清空注册表。
        /// 清空后状态机仍可再次注册和切换。已释放时是空操作。
        /// <para>调用期间发起的切换返回 <see cref="StateChangeResult.Busy"/>，不会进入新状态。</para>
        /// <para>由宿主在主拍调用，不要从状态的生命周期回调里调用。</para>
        /// </summary>
        public void Clear()
        {
            if (_disposed || _clearing)
            {
                return;
            }

            _clearing = true;
            try
            {
                IState<TContext>? current = _current;
                if (current != null)
                {
                    ExitState(current);
                }

                _current = null;
                _previous = null;
                _pending = null;
                _paused = false;

                // Dictionary<Type, IState<TContext>> 的枚举器是结构体，这里不分配。
                foreach (KeyValuePair<Type, IState<TContext>> pair in _states)
                {
                    DisposeState(pair.Value);
                }

                _states.Clear();
            }
            finally
            {
                _clearing = false;
            }
        }

        /// <summary>
        /// 清空状态机并标记为已释放。再次调用是空操作。释放后注册和切换都被拒绝。
        /// 状态实例和上下文的所有权仍属于调用方，本方法只调用它们的生命周期回调。
        /// <para>由宿主在主拍调用，不要从状态的生命周期回调里调用。</para>
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            Clear();
            _disposed = true;
        }

        /// <summary>
        /// 执行一轮切换：应用目标，然后按排队顺序应用生命周期回调里发起的下一个状态，
        /// 直到没有排队请求、守卫拒绝或达到连续转移上限。
        /// 每轮切换只进入本方法一次，因此不会因为 OnEnter 里的切换而递归。
        /// </summary>
        /// <param name="target">本次请求的目标状态，已校验为已注册，不得为 null。</param>
        /// <returns>最后一次应用的结果；达到上限时返回 <see cref="StateChangeResult.TransitionLimitReached"/>。</returns>
        private StateChangeResult ChangeStateCore(IState<TContext> target)
        {
            _inTransition = true;
            StateChangeResult result = StateChangeResult.Changed;
            IState<TContext>? next = target;
            int transitions = 0;

            try
            {
                while (next != null)
                {
                    if (transitions >= _maxTransitionsPerCall)
                    {
                        _pending = null;
                        this.Error(
                            "状态机单次切换连续转移超过上限 {0}，已停止本轮转移。",
                            _maxTransitionsPerCall);
                        result = StateChangeResult.TransitionLimitReached;
                        break;
                    }

                    transitions++;
                    result = ApplySingle(next);
                    if (result != StateChangeResult.Changed)
                    {
                        _pending = null;
                        break;
                    }

                    next = _pending;
                    _pending = null;
                }
            }
            finally
            {
                _inTransition = false;
                _pending = null;
            }

            return result;
        }

        /// <summary>
        /// 取走待处理请求并按一轮切换应用。供 <see cref="Pause"/> 和 <see cref="Resume"/> 在
        /// 回调返回后使用，让回调里发起的切换走和普通切换相同的循环和上限。
        /// 没有待处理请求时是空操作。
        /// </summary>
        /// <returns>最后一个应用的结果；没有待处理请求时返回 <see cref="StateChangeResult.Changed"/>。</returns>
        private StateChangeResult DrainPending()
        {
            IState<TContext>? pending = _pending;
            if (pending == null)
            {
                return StateChangeResult.Changed;
            }

            _pending = null;
            return ChangeStateCore(pending);
        }

        /// <summary>
        /// 应用一次具体切换：检查守卫、退出旧状态、写入当前状态、进入新状态，暂停态下补暂停回调。
        /// 不处理排队，由 <see cref="ChangeStateCore"/> 负责。
        /// </summary>
        /// <param name="next">目标状态，已注册，不得为 null。</param>
        /// <returns>切换结果，只有 <see cref="StateChangeResult.Changed"/> 表示旧状态已退出、新状态已进入。</returns>
        private StateChangeResult ApplySingle(IState<TContext> next)
        {
            IState<TContext>? current = _current;
            if (ReferenceEquals(current, next))
            {
                return StateChangeResult.SameState;
            }

            if (current != null && !CheckCanExit(current))
            {
                return StateChangeResult.RejectedByCurrent;
            }

            if (!CheckCanEnter(next))
            {
                return StateChangeResult.RejectedByTarget;
            }

            if (current != null)
            {
                ExitState(current);
            }

            _previous = current;
            _current = next;
            EnterState(next);

            if (_paused)
            {
                PauseState(next);
            }

            return StateChangeResult.Changed;
        }

        /// <summary>调用守卫 <see cref="IState{TContext}.CanExit"/>，异常按拒绝处理并写日志。</summary>
        /// <param name="state">当前状态，不得为 null。</param>
        /// <returns>允许离开时返回 true；回调抛异常时返回 false。</returns>
        private bool CheckCanExit(IState<TContext> state)
        {
            try
            {
                return state.CanExit();
            }
            catch (Exception exception)
            {
                ReportStateException("CanExit", state, exception);
                return false;
            }
        }

        /// <summary>调用守卫 <see cref="IState{TContext}.CanEnter"/>，异常按拒绝处理并写日志。</summary>
        /// <param name="state">目标状态，不得为 null。</param>
        /// <returns>允许进入时返回 true；回调抛异常时返回 false。</returns>
        private bool CheckCanEnter(IState<TContext> state)
        {
            try
            {
                return state.CanEnter();
            }
            catch (Exception exception)
            {
                ReportStateException("CanEnter", state, exception);
                return false;
            }
        }

        /// <summary>调用进入回调，异常被捕获并写日志，不打断状态机。</summary>
        /// <param name="state">刚成为当前状态的状态，不得为 null。</param>
        private void EnterState(IState<TContext> state)
        {
            try
            {
                state.OnEnter();
            }
            catch (Exception exception)
            {
                ReportStateException("OnEnter", state, exception);
            }
        }

        /// <summary>调用离开回调，异常被捕获并写日志，不打断状态机。</summary>
        /// <param name="state">正在离开的状态，不得为 null。</param>
        private void ExitState(IState<TContext> state)
        {
            try
            {
                state.OnExit();
            }
            catch (Exception exception)
            {
                ReportStateException("OnExit", state, exception);
            }
        }

        /// <summary>调用暂停回调，异常被捕获并写日志，不打断状态机。</summary>
        /// <param name="state">收到暂停的状态，不得为 null。</param>
        private void PauseState(IState<TContext> state)
        {
            try
            {
                state.OnPause();
            }
            catch (Exception exception)
            {
                ReportStateException("OnPause", state, exception);
            }
        }

        /// <summary>调用恢复回调，异常被捕获并写日志，不打断状态机。</summary>
        /// <param name="state">收到恢复的状态，不得为 null。</param>
        private void ResumeState(IState<TContext> state)
        {
            try
            {
                state.OnResume();
            }
            catch (Exception exception)
            {
                ReportStateException("OnResume", state, exception);
            }
        }

        /// <summary>调用释放回调，异常被捕获并写日志，继续清理其余状态。</summary>
        /// <param name="state">正在清理的状态，不得为 null。</param>
        private void DisposeState(IState<TContext> state)
        {
            try
            {
                state.OnDispose();
            }
            catch (Exception exception)
            {
                ReportStateException("OnDispose", state, exception);
            }
        }

        /// <summary>
        /// 记录生命周期回调抛出的异常。只在 Error 级别开启时拼接消息，正常路径不分配。
        /// 通道按本类型名创建，跟随当前日志系统。
        /// </summary>
        /// <param name="phase">回调名，用于定位，不得为 null。</param>
        /// <param name="state">抛出异常的状态，不得为 null。</param>
        /// <param name="exception">捕获到的异常，不得为 null。日志系统不会释放它。</param>
        private void ReportStateException(string phase, IState<TContext> state, Exception exception)
        {
            LogChannel channel = this.Channel();
            if (!channel.IsEnabled(LogLevel.Error))
            {
                return;
            }

            channel.Error(
                string.Concat("状态 ", state.GetType().Name, " 的 ", phase, " 抛出异常，状态机继续运行。"),
                exception);
        }
    }
}
