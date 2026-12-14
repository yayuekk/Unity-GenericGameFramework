namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// 场景流程状态机共享的上下文，位于 Unity 层。由 <see cref="SceneFlowModule"/> 在构造时创建一次，
    /// 交给 Core 的 <c>StateMachine&lt;SceneFlowContext&gt;</c>，所有场景状态通过基类访问它。
    /// <para>
    /// 职责：把场景流程模块和底层场景加载器暴露给状态，让状态自己决定叠加加载、查询进度或读取已加载场景。
    /// 不保存当前场景状态，当前状态由状态机持有。
    /// </para>
    /// <para>
    /// 寿命与分配：模块构造时一次创建，属于启动期长生命，随模块存活；状态机只持有引用，不释放它。
    /// 本类型不创建集合、不分配。
    /// </para>
    /// <para>线程：只在 Unity 主线程读取，没有锁。</para>
    /// </summary>
    public sealed class SceneFlowContext
    {
        /// <summary>所属的场景流程模块。由模块构造时写入，存活期不变。</summary>
        private readonly SceneFlowModule _flow;

        /// <summary>底层场景加载器。由模块构造时写入，存活期不变。</summary>
        private readonly ISceneService _scenes;

        /// <summary>流程配置。与模块共享同一份实例，只读。</summary>
        private readonly SceneFlowOptions _options;

        /// <summary>
        /// 创建上下文。只由 <see cref="SceneFlowModule"/> 在构造时调用，业务不创建。
        /// </summary>
        /// <param name="flow">所属流程模块，不得为 null。上下文不持有它的所有权。</param>
        /// <param name="scenes">底层场景加载器，不得为 null。</param>
        /// <param name="options">流程配置，不得为 null。</param>
        internal SceneFlowContext(SceneFlowModule flow, ISceneService scenes, SceneFlowOptions options)
        {
            _flow = flow;
            _scenes = scenes;
            _options = options;
        }

        /// <summary>所属的场景流程模块。状态用它查询当前是否轮到自己，或读取流程信息。</summary>
        internal SceneFlowModule Flow
        {
            get { return _flow; }
        }

        /// <summary>
        /// 底层场景加载器。状态需要额外叠加加载资源场景、查询进度或直接激活场景时使用；
        /// 状态自己的主场景由基类负责加载和卸载。
        /// </summary>
        public ISceneService Scenes
        {
            get { return _scenes; }
        }

        /// <summary>流程配置。与 <see cref="SceneFlowModule"/> 共享同一份实例，只读。</summary>
        public SceneFlowOptions Options
        {
            get { return _options; }
        }
    }
}
