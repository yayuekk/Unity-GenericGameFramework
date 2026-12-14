using System;
using System.Collections.Generic;
using GameFramework.Fsm;
using GameFramework.Logging;
using UnityEngine.SceneManagement;

namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// Unity 场景流程模块，位于 Unity 层。内部持有一台 <c>StateMachine&lt;SceneFlowContext&gt;</c>，
    /// 每个场景对应一个状态：切换场景就是切换状态，场景的加载和卸载就是状态的进入和离开。
    /// 这个状态机就是场景管理器，业务不再自己拼「加载中 → 卸载旧场景 → 激活新场景」的流程。
    /// <para>
    /// 职责：登记场景状态、按场景键切换、把每拍转发给状态机、把异步加载和卸载结果送回对应状态。
    /// 底层的 Addressables 句柄仍由 <see cref="SceneModule"/> 持有，加载界面和业务逻辑留在状态里。
    /// </para>
    /// <para>
    /// 驱动：由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，装上 <see cref="SceneFlowService"/>，
    /// 每拍在 PlayerLoop 回调里调用 <see cref="Tick"/> 和 <see cref="LateTick"/>；退出时按逆序关闭。
    /// </para>
    /// <para>
    /// 寿命与分配：状态机注册表、场景键表和脚本场景表在构造时按 <see cref="SceneFlowOptions.StateCapacity"/>
    /// 一次分配，属于启动期长生命；登记、切换、加载和卸载是冷路径，允许分配；<see cref="Tick"/>、
    /// <see cref="IsReady"/>、<see cref="CurrentKey"/>、<see cref="Progress"/> 热路径不分配。
    /// </para>
    /// <para>线程：只在 Unity 主线程调用，没有锁。Addressables 的完成回调也在主线程回到这里。</para>
    /// </summary>
    public sealed class SceneFlowModule : ISceneFlowService
    {
        /// <summary>底层场景加载器，由构造方注入，模块不释放它。</summary>
        private readonly ISceneService _scenes;

        /// <summary>流程配置，构造时复制一次，运行期不变。</summary>
        private readonly SceneFlowOptions _options;

        /// <summary>状态机共享的上下文，构造时创建，与模块同寿命。</summary>
        private readonly SceneFlowContext _context;

        /// <summary>场景管理器状态机。注册表在构造时一次分配。</summary>
        private readonly StateMachine<SceneFlowContext> _machine;

        /// <summary>C# 场景键到状态实例的查找表。注销不支持，随关闭清空。</summary>
        private readonly Dictionary<string, SceneStateBase> _states;

        /// <summary>脚本场景键到登记项的查找表。注销时移除并释放回调。</summary>
        private readonly Dictionary<string, ScriptedSceneEntry> _scripted;

        /// <summary>脚本场景的主状态实例。第一次登记脚本场景时创建并注册。</summary>
        private ScriptedSceneStatePrimary _scriptedPrimary;

        /// <summary>脚本场景的镜像状态实例，与主实例交替使用。第一次登记脚本场景时创建并注册。</summary>
        private ScriptedSceneStateSecondary _scriptedSecondary;

        /// <summary>模块是否已经关闭。关闭后拒绝登记和切换，但允许处理退出时的异步卸载结果。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建场景流程模块。构造属于启动期分配：状态机注册表、两个查找表都在这里一次分配。
        /// </summary>
        /// <param name="scenes">底层场景加载器，不得为 null。模块不释放它。</param>
        /// <param name="options">流程配置，可为 null；null 时使用 <see cref="SceneFlowOptions.Default"/>，本方法只读取。</param>
        /// <exception cref="ArgumentNullException"><paramref name="scenes"/> 为 null。</exception>
        public SceneFlowModule(ISceneService scenes, SceneFlowOptions options = null)
        {
            if (scenes == null)
            {
                throw new ArgumentNullException(nameof(scenes));
            }

            _scenes = scenes;
            _options = options ?? SceneFlowOptions.Default;
            _context = new SceneFlowContext(this, scenes, _options);
            _machine = new StateMachine<SceneFlowContext>(
                _context,
                _options.StateCapacity,
                _options.MaxTransitionsPerCall);
            _states = new Dictionary<string, SceneStateBase>(_options.StateCapacity, StringComparer.Ordinal);
            _scripted = new Dictionary<string, ScriptedSceneEntry>(_options.StateCapacity, StringComparer.Ordinal);
        }

        /// <summary>当前状态是否会话可用。没有当前状态、场景还在加载或加载失败时为 false。</summary>
        public bool IsReady
        {
            get
            {
                SceneStateBase current = CurrentState;
                return current != null && current.IsSceneReady;
            }
        }

        /// <summary>当前状态的场景键；没有当前状态时是空字符串。</summary>
        public string CurrentKey
        {
            get
            {
                SceneStateBase current = CurrentState;
                return current == null ? string.Empty : current.SceneKey;
            }
        }

        /// <summary>当前状态的场景加载进度，0 到 1；没有当前状态时是 0。</summary>
        public float Progress
        {
            get
            {
                SceneStateBase current = CurrentState;
                return current == null ? 0f : current.LoadProgress;
            }
        }

        /// <summary>已登记的场景数量，包含 C# 状态和脚本场景。诊断用。</summary>
        public int StateCount
        {
            get { return _states.Count + _scripted.Count; }
        }

        /// <summary>场景键是否已经登记（C# 状态或脚本场景）。热路径，不分配。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>登记过时返回 true。</returns>
        public bool Contains(string key)
        {
            if (key == null)
            {
                return false;
            }

            return _states.ContainsKey(key) || _scripted.ContainsKey(key);
        }

        /// <summary>
        /// 登记一个 C# 场景状态。注册成功会立即调用状态的 <c>OnInit</c>；键重复、类型重复、
        /// 键为空或模块已关闭时返回 false 并写 Warning，不抛异常。
        /// </summary>
        /// <param name="state">场景状态实例，不得为 null。模块持有引用但不释放实例。</param>
        /// <returns>登记成功返回 true。</returns>
        public bool Register(SceneStateBase state)
        {
            if (state == null || _isShutdown)
            {
                return false;
            }

            string key = state.SceneKey;
            if (string.IsNullOrEmpty(key))
            {
                this.Warning("场景状态的 SceneKey 不能为空：{0}", state.GetType().Name);
                return false;
            }

            if (_states.ContainsKey(key) || _scripted.ContainsKey(key))
            {
                this.Warning("场景键 {0} 已经登记，忽略重复状态 {1}。", key, state.GetType().Name);
                return false;
            }

            if (!_machine.Register(state))
            {
                this.Warning("场景状态 {0} 注册失败：类型已经登记，或 OnInit 抛异常。", state.GetType().Name);
                return false;
            }

            _states.Add(key, state);
            return true;
        }

        /// <summary>
        /// 登记一个脚本驱动的场景。第一次调用会创建两个内部脚本状态实例并注册进状态机，
        /// 之后所有脚本场景共用这两个实例交替运行。
        /// </summary>
        /// <param name="key">场景键，不得为 null 或空字符串。</param>
        /// <param name="address">Addressables 场景地址，可为 null 或空字符串，表示纯逻辑场景。</param>
        /// <param name="unloadOnExit">离开时是否卸载场景。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景。</param>
        /// <param name="callbacks">回调对象，不得为 null。登记表取得回调所有权，注销或关闭时调用一次
        /// <see cref="SceneStateCallbacks.OnSceneDispose"/>。</param>
        /// <returns>登记成功返回 true；参数非法、键重复或模块已关闭时返回 false。</returns>
        public bool RegisterScripted(
            string key,
            string address,
            bool unloadOnExit,
            bool activateOnLoad,
            SceneStateCallbacks callbacks)
        {
            if (callbacks == null || _isShutdown)
            {
                return false;
            }

            if (string.IsNullOrEmpty(key))
            {
                this.Warning("脚本场景的键不能为空。");
                return false;
            }

            if (_states.ContainsKey(key) || _scripted.ContainsKey(key))
            {
                this.Warning("场景键 {0} 已经登记，忽略重复脚本场景。", key);
                return false;
            }

            if (!EnsureScriptedStates())
            {
                return false;
            }

            _scripted.Add(key, new ScriptedSceneEntry(key, address, unloadOnExit, activateOnLoad, callbacks));
            return true;
        }

        /// <summary>
        /// 注销一个脚本场景并调用它的清理回调。当前正在运行这个脚本场景时拒绝注销。
        /// </summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>注销成功返回 true；没有登记、是 C# 状态或正在运行时返回 false。</returns>
        public bool UnregisterScripted(string key)
        {
            if (key == null)
            {
                return false;
            }

            ScriptedSceneEntry entry;
            if (!_scripted.TryGetValue(key, out entry))
            {
                return false;
            }

            ScriptedSceneStateBase current = _machine.CurrentState as ScriptedSceneStateBase;
            if (current != null && ReferenceEquals(current.Entry, entry))
            {
                this.Warning("脚本场景 {0} 正在运行，不能注销；先切换到别的状态。", key);
                return false;
            }

            _scripted.Remove(key);
            entry.Disposed = true;
            entry.Callbacks.OnSceneDispose();
            return true;
        }

        /// <summary>
        /// 按场景键切换。脚本场景在连续切换时交替使用两个内部实例，保证状态机按正常顺序执行
        /// 守卫、退出和进入；切换到同一个脚本场景只返回 <see cref="SceneTransitionResult.AlreadyCurrent"/>。
        /// </summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>切换结果，取值见 <see cref="SceneTransitionResult"/>。</returns>
        public SceneTransitionResult ChangeScene(string key)
        {
            if (_isShutdown)
            {
                return SceneTransitionResult.Unavailable;
            }

            if (key == null)
            {
                return SceneTransitionResult.NotFound;
            }

            SceneStateBase registered;
            if (_states.TryGetValue(key, out registered))
            {
                return ToResult(_machine.ChangeState(registered));
            }

            ScriptedSceneEntry entry;
            if (!_scripted.TryGetValue(key, out entry))
            {
                this.Warning("没有登记场景键 {0}，忽略切换。", key);
                return SceneTransitionResult.NotFound;
            }

            ScriptedSceneStateBase target = PickScriptedState();
            if (target == null)
            {
                return SceneTransitionResult.Unavailable;
            }

            ScriptedSceneStateBase running = _machine.CurrentState as ScriptedSceneStateBase;
            if (running != null && ReferenceEquals(running.Entry, entry))
            {
                return SceneTransitionResult.AlreadyCurrent;
            }

            target.SetEntry(entry);
            return ToResult(_machine.ChangeState(target));
        }

        /// <summary>按状态类型切换。状态必须已经 <see cref="Register"/> 过，否则返回未找到。</summary>
        /// <typeparam name="TState">场景状态的静态类型，必须与注册时的运行时类型一致。</typeparam>
        /// <returns>切换结果，取值见 <see cref="SceneTransitionResult"/>。</returns>
        public SceneTransitionResult ChangeScene<TState>()
            where TState : SceneStateBase
        {
            if (_isShutdown)
            {
                return SceneTransitionResult.Unavailable;
            }

            TState state;
            if (!_machine.TryGetState(out state))
            {
                return SceneTransitionResult.NotFound;
            }

            return ToResult(_machine.ChangeState(state));
        }

        /// <summary>按场景键取回 C# 状态实例。脚本场景不在其中。冷路径，不分配。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <param name="state">取到的状态；没有登记时是 null。调用方不取得所有权。</param>
        /// <returns>找到时返回 true。</returns>
        public bool TryGetState(string key, out SceneStateBase state)
        {
            if (key == null)
            {
                state = null;
                return false;
            }

            return _states.TryGetValue(key, out state);
        }

        /// <summary>
        /// 驱动当前状态的每拍更新。由宿主在 PlayerLoop 回调里调用；关闭后是空操作。
        /// 热路径，不分配。
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数；暂停时宿主传 0。</param>
        public void Tick(float deltaSeconds)
        {
            _machine.Tick(deltaSeconds);
        }

        /// <summary>
        /// 驱动当前状态的晚更新。由宿主在 <see cref="Tick"/> 之后调用；关闭后是空操作。
        /// 热路径，不分配。
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数，与同一拍 <see cref="Tick"/> 收到的一致。</param>
        public void LateTick(float deltaSeconds)
        {
            _machine.LateTick(deltaSeconds);
        }

        /// <summary>
        /// 关闭模块：退出当前状态（发起场景卸载）、对所有状态调用清理回调、清空登记表。
        /// 异步卸载不等待结果，剩下的场景由 <see cref="SceneModule.Shutdown"/> 统一卸载。
        /// 重复调用是空操作，只由 <c>UnityRuntimeBootstrap</c> 调用。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;

            // 先给每份脚本登记发一次清理回调并标记已清理，状态机清理脚本状态时就不会再转发一次。
            foreach (KeyValuePair<string, ScriptedSceneEntry> pair in _scripted)
            {
                pair.Value.Disposed = true;
                pair.Value.Callbacks.OnSceneDispose();
            }

            _scripted.Clear();
            _states.Clear();
            _machine.Dispose();

            _scriptedPrimary = null;
            _scriptedSecondary = null;
        }

        /// <summary>
        /// 判断某个状态是否仍是当前状态。供状态在延迟路径上决定要不要重新加载。
        /// 冷路径，不分配。
        /// </summary>
        /// <param name="state">要比较的状态，不得为 null。</param>
        /// <returns>仍是当前状态时返回 true。</returns>
        internal bool IsCurrent(SceneStateBase state)
        {
            return ReferenceEquals(_machine.CurrentState, state);
        }

        /// <summary>
        /// 模块是否已经关闭。关闭期间状态不再发起卸载，场景由 <see cref="SceneModule.Shutdown"/> 统一卸载。
        /// 热路径，不分配。
        /// </summary>
        internal bool IsShutdown
        {
            get { return _isShutdown; }
        }

        /// <summary>
        /// 为状态发起一次异步叠加加载。模块关闭时直接按失败回调，不抛异常。
        /// 回调在主线程回到对应状态；闭包在加载期间存活，属于冷路径分配。
        /// </summary>
        /// <param name="state">发起加载的状态，不得为 null。回调不改变它的所有权。</param>
        /// <param name="address">Addressables 场景地址，不得为空。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景。</param>
        /// <param name="version">状态记下的加载轮次，回调时原样带回。</param>
        internal void RequestSceneLoad(SceneStateBase state, string address, bool activateOnLoad, int version)
        {
            if (_isShutdown)
            {
                state.OnSceneLoadFailed("场景流程已关闭", version);
                return;
            }

            _scenes.LoadAsync(
                address,
                LoadSceneMode.Additive,
                delegate(UnityEngine.SceneManagement.Scene scene) { state.OnSceneLoadCompleted(scene, version); },
                delegate(string error) { state.OnSceneLoadFailed(error, version); },
                activateOnLoad);
        }

        /// <summary>
        /// 为状态发起一次异步卸载。模块关闭后仍允许发起，退出流程不等待结果。
        /// 回调在主线程回到对应状态；闭包在卸载期间存活，属于冷路径分配。
        /// </summary>
        /// <param name="state">发起卸载的状态，不得为 null。</param>
        /// <param name="address">Addressables 场景地址，不得为空。</param>
        /// <param name="version">状态记下的加载轮次，回调时原样带回。</param>
        internal void RequestSceneUnload(SceneStateBase state, string address, int version)
        {
            _scenes.UnloadAsync(
                address,
                delegate { state.OnSceneUnloadCompleted(version); },
                delegate(string error) { state.OnSceneUnloadFailed(error, version); });
        }

        /// <summary>当前状态，只用于只读查询；没有状态时是 null。</summary>
        private SceneStateBase CurrentState
        {
            get { return _machine.CurrentState as SceneStateBase; }
        }

        /// <summary>
        /// 第一次登记脚本场景时创建两个内部状态实例并注册进状态机。注册失败只写一次 Warning，
        /// 避免每次登记都重复上报。
        /// </summary>
        /// <returns>两个实例都可用时返回 true。</returns>
        private bool EnsureScriptedStates()
        {
            if (_scriptedPrimary != null)
            {
                return true;
            }

            ScriptedSceneStatePrimary primary = new ScriptedSceneStatePrimary();
            ScriptedSceneStateSecondary secondary = new ScriptedSceneStateSecondary();

            if (!_machine.Register(primary) || !_machine.Register(secondary))
            {
                this.Warning("场景流程注册脚本状态实例失败，脚本场景不可用。");
                return false;
            }

            _scriptedPrimary = primary;
            _scriptedSecondary = secondary;
            return true;
        }

        /// <summary>
        /// 选出这次切换要用的脚本状态实例：正在运行的那个不用，另一个接替，
        /// 这样状态机总能看到不同的运行时类型，正常执行切换。
        /// </summary>
        /// <returns>可用实例；脚本状态还没创建时是 null。</returns>
        private ScriptedSceneStateBase PickScriptedState()
        {
            if (_scriptedPrimary == null)
            {
                return null;
            }

            return ReferenceEquals(_machine.CurrentState, _scriptedPrimary) ? _scriptedSecondary : _scriptedPrimary;
        }

        /// <summary>把 Core 状态机的切换结果收窄成场景流程的语义。冷路径，不分配。</summary>
        /// <param name="result">状态机返回的结果。</param>
        /// <returns>对应的场景切换结果。</returns>
        private static SceneTransitionResult ToResult(StateChangeResult result)
        {
            switch (result)
            {
                case StateChangeResult.Changed:
                    return SceneTransitionResult.Started;
                case StateChangeResult.SameState:
                    return SceneTransitionResult.AlreadyCurrent;
                case StateChangeResult.Deferred:
                    return SceneTransitionResult.Queued;
                case StateChangeResult.NotRegistered:
                    return SceneTransitionResult.NotFound;
                case StateChangeResult.RejectedByCurrent:
                case StateChangeResult.RejectedByTarget:
                case StateChangeResult.TransitionLimitReached:
                    return SceneTransitionResult.Rejected;
                case StateChangeResult.InvalidState:
                    return SceneTransitionResult.Invalid;
                default:
                    return SceneTransitionResult.Unavailable;
            }
        }
    }
}
