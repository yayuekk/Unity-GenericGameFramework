namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// 一份脚本场景登记，位于 Unity 层。保存键、Addressables 地址、卸载和激活开关，以及回调对象。
    /// 由 <see cref="SceneFlowModule"/> 在 <see cref="ISceneFlowService.RegisterScripted(string, string, bool, bool, SceneStateCallbacks)"/>
    /// 时创建，注销或流程关闭时随回调一起丢弃。
    /// <para>线程：只在 Unity 主线程读写，没有锁。</para>
    /// </summary>
    internal sealed class ScriptedSceneEntry
    {
        /// <summary>场景键，用作切换名字。登记后不变。</summary>
        public readonly string Key;

        /// <summary>Addressables 场景地址，可为 null 或空字符串，表示纯逻辑场景。</summary>
        public readonly string Address;

        /// <summary>离开时是否卸载场景。</summary>
        public readonly bool UnloadOnExit;

        /// <summary>加载完成后是否设为激活场景。</summary>
        public readonly bool ActivateOnLoad;

        /// <summary>回调对象。由登记方创建，注销或流程关闭时收到一次 <see cref="SceneStateCallbacks.OnSceneDispose"/>。</summary>
        public readonly SceneStateCallbacks Callbacks;

        /// <summary>
        /// 是否已经收到过清理回调。注销或流程关闭时先置为 true 再回调，脚本状态看到它就不再转发，
        /// 保证每份登记只清理一次。
        /// </summary>
        public bool Disposed;

        /// <summary>
        /// 创建一份脚本场景登记。只由 <see cref="SceneFlowModule"/> 调用。
        /// </summary>
        /// <param name="key">场景键，不得为空。</param>
        /// <param name="address">Addressables 场景地址，可为 null 或空字符串。</param>
        /// <param name="unloadOnExit">离开时是否卸载。</param>
        /// <param name="activateOnLoad">加载完成后是否激活。</param>
        /// <param name="callbacks">回调对象，不得为 null。登记表取得它的回调所有权，实例本身由登记方持有。</param>
        public ScriptedSceneEntry(
            string key,
            string address,
            bool unloadOnExit,
            bool activateOnLoad,
            SceneStateCallbacks callbacks)
        {
            Key = key;
            Address = address;
            UnloadOnExit = unloadOnExit;
            ActivateOnLoad = activateOnLoad;
            Callbacks = callbacks;
        }
    }

    /// <summary>
    /// 脚本驱动的场景状态基类，位于 Unity 层。把 <see cref="SceneStateCallbacks"/> 的每个回调转给当前登记的
    /// 脚本场景，让 Lua 这类不能写 C# 状态类的一方也走同一套场景生命周期。
    /// <para>
    /// 为什么需要两个派生类型：Core 状态机按运行时类型注册状态，同一类型只能有一个实例。
    /// 模块持有两个子类实例并交替使用，切换脚本场景时状态机总能看见不同的类型，
    /// 从而正常执行守卫、退出和进入，不需要绕过状态机。
    /// </para>
    /// <para>
    /// 寿命与分配：两个实例由 <see cref="SceneFlowModule"/> 在第一次登记脚本场景时创建并注册，
    /// 属于启动期长生命；切换目标只写一个字段，每拍更新只做一次空检查和一次虚调用。
    /// </para>
    /// <para>线程：只在 Unity 主线程调用，没有锁。</para>
    /// </summary>
    internal abstract class ScriptedSceneStateBase : SceneStateBase
    {
        /// <summary>当前目标登记。切换时由模块写入，存活期不变；注销后指向的登记被丢弃。</summary>
        private ScriptedSceneEntry _entry;

        /// <summary>当前目标的场景键；没有目标时是空字符串。</summary>
        public override string SceneKey
        {
            get { return _entry == null ? string.Empty : _entry.Key; }
        }

        /// <summary>当前目标的 Addressables 地址；没有目标时是 null。</summary>
        public override string SceneAddress
        {
            get { return _entry == null ? null : _entry.Address; }
        }

        /// <summary>当前目标登记的卸载开关；没有目标时是 true。</summary>
        public override bool UnloadOnExit
        {
            get { return _entry == null || _entry.UnloadOnExit; }
        }

        /// <summary>当前目标登记的激活开关；没有目标时是 true。</summary>
        public override bool ActivateOnLoad
        {
            get { return _entry == null || _entry.ActivateOnLoad; }
        }

        /// <summary>当前目标登记；没有目标时为 null。只给模块判断「正在运行的脚本场景」用。</summary>
        internal ScriptedSceneEntry Entry
        {
            get { return _entry; }
        }

        /// <summary>
        /// 设置当前目标。只由 <see cref="SceneFlowModule"/> 在切换前调用，此时状态还没有进入，
        /// 上一轮的生命周期已经结束。
        /// </summary>
        /// <param name="entry">新的目标登记，不得为 null。状态不持有它的所有权。</param>
        /// <returns>同一个目标重复设置时返回 false；真正换了目标返回 true。</returns>
        public bool SetEntry(ScriptedSceneEntry entry)
        {
            if (ReferenceEquals(_entry, entry))
            {
                return false;
            }

            _entry = entry;
            return true;
        }

        /// <summary>把进入回调转给当前目标。没有目标时什么也不做。</summary>
        protected override void OnSceneEnter()
        {
            SceneStateCallbacks callbacks = GetCallbacks();
            if (callbacks != null)
            {
                callbacks.OnSceneEnter();
            }
        }

        /// <summary>把加载完成回调转给当前目标。</summary>
        /// <param name="scene">加载好的场景；纯逻辑场景是默认值。</param>
        protected override void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene)
        {
            SceneStateCallbacks callbacks = GetCallbacks();
            if (callbacks != null)
            {
                callbacks.OnSceneLoaded(scene);
            }
        }

        /// <summary>把加载失败回调转给当前目标。</summary>
        /// <param name="error">失败原因。</param>
        protected override void OnSceneFailed(string error)
        {
            SceneStateCallbacks callbacks = GetCallbacks();
            if (callbacks != null)
            {
                callbacks.OnSceneFailed(error);
            }
        }

        /// <summary>把离开回调转给当前目标。</summary>
        protected override void OnSceneExit()
        {
            SceneStateCallbacks callbacks = GetCallbacks();
            if (callbacks != null)
            {
                callbacks.OnSceneExit();
            }
        }

        /// <summary>把卸载完成回调转给当前目标。</summary>
        protected override void OnSceneUnloaded()
        {
            SceneStateCallbacks callbacks = GetCallbacks();
            if (callbacks != null)
            {
                callbacks.OnSceneUnloaded();
            }
        }

        /// <summary>把清理回调转给当前目标，并清掉目标引用。</summary>
        protected override void OnSceneDispose()
        {
            SceneStateCallbacks callbacks = GetCallbacks();
            _entry = null;
            if (callbacks != null)
            {
                callbacks.OnSceneDispose();
            }
        }

        /// <summary>每拍把更新转给当前目标。热路径，只做一次空检查和一次虚调用。</summary>
        /// <param name="deltaTime">距离上一拍的秒数。</param>
        public override void OnUpdate(float deltaTime)
        {
            SceneStateCallbacks callbacks = GetCallbacks();
            if (callbacks != null)
            {
                callbacks.OnSceneUpdate(deltaTime);
            }
        }

        /// <summary>取当前目标的回调对象；没有目标或已经清理时返回 null。</summary>
        /// <returns>回调对象或 null，调用方不取得所有权。</returns>
        private SceneStateCallbacks GetCallbacks()
        {
            ScriptedSceneEntry entry = _entry;
            if (entry == null || entry.Disposed)
            {
                return null;
            }

            return entry.Callbacks;
        }
    }

    /// <summary>
    /// 脚本场景状态的主实例，位于 Unity 层。与 <see cref="ScriptedSceneStateSecondary"/> 交替使用，
    /// 让状态机在连续切换脚本场景时看到不同的运行时类型。只由 <see cref="SceneFlowModule"/> 创建和使用。
    /// <para>线程：只在 Unity 主线程调用。</para>
    /// </summary>
    internal sealed class ScriptedSceneStatePrimary : ScriptedSceneStateBase
    {
    }

    /// <summary>
    /// 脚本场景状态的镜像实例，位于 Unity 层。用途见 <see cref="ScriptedSceneStatePrimary"/>。
    /// 只由 <see cref="SceneFlowModule"/> 创建和使用。
    /// <para>线程：只在 Unity 主线程调用。</para>
    /// </summary>
    internal sealed class ScriptedSceneStateSecondary : ScriptedSceneStateBase
    {
    }
}
