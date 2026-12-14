namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// 单个 Lua 行为实例的端口，位于 Unity 层。由 XLua 层的适配器实现，<see cref="LuaBehaviour" /> 只通过它
    /// 推进生命周期，不引用 xLua 类型。
    /// <para>
    /// 职责：把 C# 的 MonoBehaviour 回调转发给 Lua 类，并在卸载时释放 Lua 表和函数引用。
    /// 不创建 GameObject，不加载资源，不决定绑定什么模块。
    /// </para>
    /// <para>
    /// 寿命与分配：每次成功创建 Lua 实例时创建一个，组件的 <see cref="LuaBehaviour" /> 从创建到销毁持有它；
    /// <see cref="Unload" /> 之后失效。回调路径不分配，异常由实现捕获并写日志，不向 Unity 抛出。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public interface ILuaBehaviourView
    {
        /// <summary>Lua 实例表，供诊断和 Lua 侧比较引用；<see cref="Unload" /> 之后失效。</summary>
        object Handle { get; }

        /// <summary>执行 Lua <c>Awake</c>。实例创建后只调用一次，早于其它生命周期回调。</summary>
        void Awake();

        /// <summary>执行 Lua <c>OnEnable</c>。每次组件启用调用一次，必须与 <see cref="OnDisable" /> 配对。</summary>
        void OnEnable();

        /// <summary>执行 Lua <c>Start</c>。只调用一次，晚于 <see cref="Awake" /> 和第一次 <see cref="OnEnable" />。</summary>
        void Start();

        /// <summary>执行 Lua <c>Update(deltaTime)</c>。每拍调用，实现里不得分配。</summary>
        /// <param name="deltaSeconds">本拍秒数，非负。</param>
        void Update(float deltaSeconds);

        /// <summary>执行 Lua <c>LateUpdate()</c>。每拍在 <see cref="Update" /> 之后调用，实现里不得分配。</summary>
        void LateUpdate();

        /// <summary>执行 Lua <c>FixedUpdate(fixedDeltaTime)</c>。固定步长回调，实现里不得分配。</summary>
        /// <param name="fixedDeltaSeconds">固定步长秒数，非负。</param>
        void FixedUpdate(float fixedDeltaSeconds);

        /// <summary>执行 Lua <c>OnDisable</c>。组件停用时调用，和上一次 <see cref="OnEnable" /> 一一对应。</summary>
        void OnDisable();

        /// <summary>
        /// 执行 Lua <c>OnDestroy</c> 并释放 Lua 表和函数引用。组件销毁时调用一次，
        /// 重复调用是空操作；调用后本端口不得再使用。
        /// </summary>
        void Unload();
    }

    /// <summary>
    /// <see cref="LuaBehaviour" /> 与 Lua 的端口，位于 Unity 层。由 XLua 层的桥实现，组件通过它创建 Lua 实例；
    /// Unity 程序集因此不引用 xLua。
    /// <para>
    /// 职责：加载 Lua 类模块、把组件的键值绑定快照成 Lua 表、调用 <c>Class.new(host, bindings)</c>
    /// 创建实例。不创建 GameObject，不推进生命周期，不释放虚拟机。
    /// </para>
    /// <para>
    /// 寿命与分配：Lua 启动后创建一次，装入 <see cref="LuaBehaviourService" />，Lua 关闭时卸载；
    /// 本接口不拥有虚拟机。创建实例、<c>require</c> 和错误日志属于冷路径，允许分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public interface ILuaBehaviourBridge
    {
        /// <summary>虚拟机是否可用。为 false 时 <see cref="Create" /> 返回 null，组件留到后续生命周期再试。</summary>
        bool IsAvailable { get; }

        /// <summary>
        /// 加载脚本并创建一个 Lua 行为实例。绑定数据在调用时从 <paramref name="host" /> 读一次，
        /// 写入新建的 Lua 表；之后组件再改绑定不会影响已经创建的实例。
        /// 脚本名同时是类名，实现必须核对类表声明的类名与 <paramref name="scriptName" /> 一致。
        /// </summary>
        /// <param name="host">C# 组件，不得为 null；Lua 侧通过 <c>self.host</c> 拿到这个对象。</param>
        /// <param name="scriptName">Lua 脚本名（= 类名），例如 <c>Rotator</c>，不得为空。</param>
        /// <param name="error">成功时为 null；失败时写入原因。调用方持有返回的字符串。</param>
        /// <returns>创建成功的实例端口；脚本缺失、类名不一致、没有 <c>new</c>、返回值不是表或虚拟机不可用时返回 null。</returns>
        ILuaBehaviourView Create(LuaBehaviour host, string scriptName, out string error);

        /// <summary>标记桥关闭。之后 <see cref="Create" /> 一律失败；只由 Lua 启动流程在虚拟机释放前调用。</summary>
        void Shutdown();
    }
}
