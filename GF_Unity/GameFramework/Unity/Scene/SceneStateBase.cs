using GameFramework.Fsm;

namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// 场景状态基类，位于 Unity 层。把一个场景的加载和卸载收进状态机的生命周期：
    /// 进入状态时发起 Addressables 场景加载，加载完成后回调业务；离开状态时卸载场景。
    /// 派生类只写场景进入前后的业务逻辑，不自己调用 <c>SceneManager</c> 或 Addressables。
    /// <para>
    /// 职责：拥有自己那一个场景的加载、激活和卸载，并把结果转成场景回调。不负责切换目标
    /// （由 <see cref="SceneFlowModule"/> 决定）、不负责加载界面，也不接管叠加加载的其它场景。
    /// </para>
    /// <para>
    /// 驱动：由 <see cref="SceneFlowModule"/> 创建、注册进 <c>StateMachine&lt;SceneFlowContext&gt;</c>，
    /// 每拍由宿主经模块调用 <c>Tick</c>。状态实例与模块同寿命，属于启动期长生命；
    /// 加载和卸载是冷路径，允许分配；<see cref="LoadProgress"/>、<see cref="IsSceneReady"/> 和每拍更新不分配。
    /// </para>
    /// <para>
    /// 线程：全部生命周期回调只在 Unity 主线程调用，Addressables 的完成回调也在主线程回到这里。
    /// </para>
    /// </summary>
    public abstract class SceneStateBase : StateBase<SceneFlowContext>
    {
        /// <summary>所属流程模块。进入状态时从上下文缓存，用于发起加载和卸载、判断当前状态。</summary>
        private SceneFlowModule _flow;

        /// <summary>底层场景加载器。进入状态时从上下文缓存，用于查询加载进度。</summary>
        private ISceneService _scenes;

        /// <summary>
        /// 加载轮次。每次发起加载和每次离开状态自增，用来丢弃上一轮迟到的加载回调；
        /// 卸载请求也带上它，保证旧轮次的回调不会改到新轮次的状态。
        /// </summary>
        private int _loadVersion;

        /// <summary>是否正在加载自己的场景。为 true 时进度从底层场景模块读取。</summary>
        private bool _isLoading;

        /// <summary>场景是否已经加载完成并且仍由本状态持有。</summary>
        private bool _isReady;

        /// <summary>是否正在卸载自己的场景。卸载完成前不会发起新的加载。</summary>
        private bool _isUnloading;

        /// <summary>是否持有一个已加载场景，离开状态时据此决定要不要发起卸载。</summary>
        private bool _hasScene;

        /// <summary>加载未完成就离开了状态：等加载回调到达后立刻卸载这次加载。</summary>
        private bool _unloadWhenLoaded;

        /// <summary>卸载未完成时又重新进入了状态：等卸载完成后按当前目标重新加载。</summary>
        private bool _reloadWhenUnloaded;

        /// <summary>状态是否已经清理。为 true 后不再回调业务，不再处理迟到的加载和卸载结果。</summary>
        private bool _isDisposed;

        /// <summary>最近一次加载失败的原因；进入状态时清空。</summary>
        private string _lastError;

        /// <summary>最近一次加载完成的场景；纯逻辑状态和卸载完成后是默认值。</summary>
        private UnityEngine.SceneManagement.Scene _loadedScene;

        /// <summary>
        /// 本状态的唯一键，也是 <see cref="ISceneFlowService.ChangeScene(string)"/> 使用的名字。
        /// 同一个模块里不能重复；状态实例按运行时类型注册，所以一个场景对应一个状态类型。
        /// </summary>
        public abstract string SceneKey { get; }

        /// <summary>
        /// 本状态要加载的 Addressables 场景地址。默认等于 <see cref="SceneKey"/>；
        /// 返回 null 或空字符串表示这是纯逻辑状态，进入时立即就绪，不加载任何场景。
        /// </summary>
        public virtual string SceneAddress
        {
            get { return SceneKey; }
        }

        /// <summary>
        /// 离开状态时是否卸载自己的场景。默认 true；叠加加载的资源场景或常驻场景可以改成 false，
        /// 由业务自己管理生命周期。加载未完成就离开时不受这个开关影响，加载完成后仍会卸载。
        /// </summary>
        public virtual bool UnloadOnExit
        {
            get { return true; }
        }

        /// <summary>
        /// 场景加载完成后是否设为激活场景。默认 true；叠加的界面或资源场景设为 false，
        /// 让主场景继续保持激活。由底层 <see cref="ISceneService.LoadAsync"/> 的激活开关实现。
        /// </summary>
        public virtual bool ActivateOnLoad
        {
            get { return true; }
        }

        /// <summary>场景是否已经加载完成并保持就绪。纯逻辑状态在进入后立即为 true。</summary>
        public bool IsSceneReady
        {
            get { return _isReady; }
        }

        /// <summary>是否正在加载场景。热路径查询，不分配。</summary>
        public bool IsSceneLoading
        {
            get { return _isLoading; }
        }

        /// <summary>
        /// 场景加载进度，0 到 1。未开始加载、纯逻辑状态或已就绪时分别是 0、0 和 1；
        /// 从底层场景模块读取，热路径不分配。
        /// </summary>
        public float LoadProgress
        {
            get
            {
                if (_isReady)
                {
                    return 1f;
                }

                ISceneService scenes = _scenes;
                string address = SceneAddress;
                if (scenes == null || string.IsNullOrEmpty(address) || !_isLoading)
                {
                    return 0f;
                }

                return scenes.GetProgress(address);
            }
        }

        /// <summary>最近一次加载完成的场景；没有加载完成或已经卸载时是默认值。</summary>
        public UnityEngine.SceneManagement.Scene LoadedScene
        {
            get { return _loadedScene; }
        }

        /// <summary>最近一次加载失败的原因；重新进入状态时清空。</summary>
        public string LastError
        {
            get { return _lastError; }
        }

        /// <summary>
        /// 进入状态：缓存流程模块和加载器，回调 <see cref="OnSceneEnter"/>，然后发起场景加载。
        /// 由状态机调用，派生类不要重写；场景加载完成或失败分别转成
        /// <see cref="OnSceneLoaded"/> 与 <see cref="OnSceneFailed"/>。
        /// </summary>
        public sealed override void OnEnter()
        {
            _isDisposed = false;

            SceneFlowContext context = Context;
            _flow = context.Flow;
            _scenes = context.Scenes;

            OnSceneEnter();
            BeginLoad();
        }

        /// <summary>
        /// 离开状态：回调 <see cref="OnSceneExit"/>，让加载回调失效，然后按 <see cref="UnloadOnExit"/>
        /// 发起卸载。加载还没完成时等它完成后立刻卸载，避免场景留在内存里。
        /// 由状态机调用，派生类不要重写。
        /// </summary>
        public sealed override void OnExit()
        {
            OnSceneExit();

            _loadVersion++;
            _isReady = false;
            _lastError = null;

            string address = SceneAddress;
            if (string.IsNullOrEmpty(address))
            {
                _isLoading = false;
                return;
            }

            if (_isLoading)
            {
                _unloadWhenLoaded = true;
                return;
            }

            if (!UnloadOnExit)
            {
                return;
            }

            BeginUnload();
        }

        /// <summary>
        /// 状态机清空时调用：让所有迟到的加载和卸载回调失效，再回调 <see cref="OnSceneDispose"/>。
        /// 场景本身的卸载由进入时的离开流程或场景模块关闭负责。由状态机调用，派生类不要重写。
        /// </summary>
        public sealed override void OnDispose()
        {
            _isDisposed = true;
            _loadVersion++;
            _isLoading = false;
            _isUnloading = false;
            _isReady = false;
            _unloadWhenLoaded = false;
            _reloadWhenUnloaded = false;
            OnSceneDispose();
        }

        /// <summary>
        /// 状态已经进入、场景加载已经发起时回调，早于 <see cref="OnSceneLoaded"/>。
        /// 适合显示加载界面或准备状态数据；此时 <see cref="IsSceneReady"/> 仍为 false。
        /// 默认空实现，只在主线程调用。
        /// </summary>
        protected virtual void OnSceneEnter()
        {
        }

        /// <summary>
        /// 场景加载完成并且已经激活时回调一次。没有场景地址的纯逻辑状态在进入的同一拍收到本回调，
        /// 参数是默认值。回调抛异常由状态机捕获并写 Error，流程继续。
        /// </summary>
        /// <param name="scene">加载好的场景；纯逻辑状态是默认值，读取前先判断 <c>IsValid()</c>。</param>
        protected virtual void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene)
        {
        }

        /// <summary>
        /// 场景加载失败时回调一次。失败后本状态仍是当前状态，<see cref="LastError"/> 保存原因，
        /// 业务可以选择展示错误或切换到备用状态。
        /// </summary>
        /// <param name="error">失败原因，不得为 null。</param>
        protected virtual void OnSceneFailed(string error)
        {
        }

        /// <summary>
        /// 状态即将离开时回调，早于卸载请求。适合关闭界面、取消订阅和归还资源。
        /// 默认空实现，只在主线程调用。
        /// </summary>
        protected virtual void OnSceneExit()
        {
        }

        /// <summary>
        /// 场景卸载完成时回调。此时状态机可能已经进入别的状态，或者是整个流程正在关闭；
        /// <see cref="UnloadOnExit"/> 为 false 或没有加载场景时不会调用。
        /// </summary>
        protected virtual void OnSceneUnloaded()
        {
        }

        /// <summary>
        /// 状态被注销或流程关闭时回调一次，用来释放状态自己持有的资源。
        /// 场景的卸载已经由离开流程发起，这里只清理状态内部引用。实现必须可重复调用。
        /// </summary>
        protected virtual void OnSceneDispose()
        {
        }

        /// <summary>
        /// 接收底层加载成功的结果。版本一致时标记就绪并回调业务；版本过期说明这次加载已被离开流程放弃，
        /// 只在需要时把它卸载掉。
        /// </summary>
        /// <param name="scene">加载好的场景，不得为默认值。</param>
        /// <param name="version">发起加载时记下的轮次。</param>
        internal void OnSceneLoadCompleted(UnityEngine.SceneManagement.Scene scene, int version)
        {
            if (_isDisposed)
            {
                return;
            }

            if (version != _loadVersion)
            {
                _isLoading = false;
                if (_unloadWhenLoaded)
                {
                    _unloadWhenLoaded = false;
                    _hasScene = true;
                    _loadedScene = scene;
                    BeginUnload();
                }

                return;
            }

            _isLoading = false;
            _isReady = true;
            _hasScene = true;
            _loadedScene = scene;
            OnSceneLoaded(scene);
        }

        /// <summary>
        /// 接收底层加载失败的结果。版本一致时记录原因并回调业务；版本过期时只清理标记，
        /// 卸载未完成的重进请求会在这里重新发起加载。
        /// </summary>
        /// <param name="error">失败原因，不得为 null。</param>
        /// <param name="version">发起加载时记下的轮次。</param>
        internal void OnSceneLoadFailed(string error, int version)
        {
            if (_isDisposed)
            {
                return;
            }

            _isLoading = false;

            if (version != _loadVersion)
            {
                _unloadWhenLoaded = false;
                TryReload();
                return;
            }

            _isReady = false;
            _lastError = error;
            OnSceneFailed(error);
        }

        /// <summary>
        /// 接收底层卸载完成的结果：清掉持有标记、回调业务，并处理重进期间挂起的重新加载。
        /// </summary>
        /// <param name="version">发起卸载时记下的轮次。</param>
        internal void OnSceneUnloadCompleted(int version)
        {
            _isUnloading = false;
            _hasScene = false;
            _loadedScene = default;

            if (_isDisposed)
            {
                return;
            }

            OnSceneUnloaded();
            TryReload();
        }

        /// <summary>
        /// 接收底层卸载失败的结果：不再认为自己持有场景，避免下一次进入跳过加载；
        /// 失败原因由底层场景模块写日志，这里只处理重进期间挂起的重新加载。
        /// </summary>
        /// <param name="error">失败原因，不得为 null。</param>
        /// <param name="version">发起卸载时记下的轮次。</param>
        internal void OnSceneUnloadFailed(string error, int version)
        {
            _isUnloading = false;
            _hasScene = false;
            _loadedScene = default;

            if (_isDisposed)
            {
                return;
            }

            TryReload();
        }

        /// <summary>
        /// 发起这一轮的场景加载。纯逻辑状态直接标记就绪并回调业务；卸载还没结束时挂起，等卸载完成再加载。
        /// </summary>
        private void BeginLoad()
        {
            _loadVersion++;
            _isReady = false;
            _lastError = null;
            _loadedScene = default;
            _unloadWhenLoaded = false;

            string address = SceneAddress;
            if (string.IsNullOrEmpty(address))
            {
                _isLoading = false;
                _isReady = true;
                OnSceneLoaded(default);
                return;
            }

            if (_isUnloading)
            {
                _reloadWhenUnloaded = true;
                return;
            }

            StartLoad(address);
        }

        /// <summary>
        /// 向流程模块发起一次异步加载。模块在加载期间关闭时按失败处理，不抛异常。
        /// </summary>
        /// <param name="address">Addressables 场景地址，不得为空。</param>
        private void StartLoad(string address)
        {
            SceneFlowModule flow = _flow;
            if (flow == null)
            {
                _isLoading = false;
                _lastError = "场景流程未初始化";
                OnSceneFailed(_lastError);
                return;
            }

            _isLoading = true;
            _reloadWhenUnloaded = false;
            flow.RequestSceneLoad(this, address, ActivateOnLoad, _loadVersion);
        }

        /// <summary>
        /// 发起卸载。没有持有场景时直接跳到重进检查；模块已经关闭时只清标记，场景由场景模块统一卸载。
        /// 关闭期间不再发起卸载，避免和 <see cref="SceneModule.Shutdown"/> 重复卸载同一个场景。
        /// </summary>
        private void BeginUnload()
        {
            if (_isUnloading)
            {
                return;
            }

            if (!_hasScene)
            {
                TryReload();
                return;
            }

            SceneFlowModule flow = _flow;
            string address = SceneAddress;
            if (flow == null || string.IsNullOrEmpty(address) || flow.IsShutdown)
            {
                _hasScene = false;
                _loadedScene = default;
                if (!_isDisposed)
                {
                    OnSceneUnloaded();
                }

                TryReload();
                return;
            }

            _isUnloading = true;
            _loadVersion++;
            flow.RequestSceneUnload(this, address, _loadVersion);
        }

        /// <summary>
        /// 卸载未完成时重新进入了状态：等卸载完成后，如果自己仍是当前状态就按当前目标重新加载。
        /// </summary>
        private void TryReload()
        {
            if (!_reloadWhenUnloaded)
            {
                return;
            }

            _reloadWhenUnloaded = false;
            if (!_isDisposed && IsCurrentState())
            {
                BeginLoad();
            }
        }

        /// <summary>判断本状态是否仍是流程模块的当前状态。用于丢弃过期回调发起的重加载。</summary>
        /// <returns>仍是当前状态时返回 true。</returns>
        private bool IsCurrentState()
        {
            SceneFlowModule flow = _flow;
            return flow != null && flow.IsCurrent(this);
        }
    }
}
