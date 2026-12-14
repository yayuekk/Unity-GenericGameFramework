namespace GameFramework.Unity.UI
{
    /// <summary>
    /// Lua 视图端口，位于 Unity 层。由 XLua 层的 <c>LuaUIBridge</c> 实现，<see cref="UIViewBase"/> 只通过这个接口
    /// 推进 Lua 生命周期，不直接引用 xLua。
    /// <para>
    /// 寿命：每次实例化成功创建一个，视图卸载时 <see cref="Unload"/> 后由桥释放 Lua 引用。
    /// 线程：Unity 主线程调用；实现里不得阻塞。
    /// </para>
    /// </summary>
    public interface IUILuaView
    {
        /// <summary>Lua 视图表，供打开回调和 Controller 引用。视图卸载后失效。</summary>
        object Handle { get; }

        /// <summary>执行 Lua <c>OnInit</c>。只在初始化时调用一次。</summary>
        void Initialize();

        /// <summary>执行 Lua <c>OnBindComponents</c>。只在初始化时调用一次，执行自动生成段。</summary>
        void BindComponents();

        /// <summary>
        /// 把视图状态变化通知给 Lua <c>OnStateChanged(state)</c>。初始化完成前也会收到一次
        /// <see cref="UIViewStatus.Loading"/>，之后的每次状态推进都会调用。
        /// </summary>
        /// <param name="status">新状态。</param>
        void SetStatus(UIViewStatus status);

        /// <summary>执行 Lua <c>OnShow</c>。</summary>
        /// <param name="fromCache">true 表示从缓存复活，没有重新执行 <c>OnInit</c>。</param>
        void Show(bool fromCache);

        /// <summary>执行 Lua <c>OnHide</c>。此时事件和子视图还没被清空。</summary>
        /// <param name="willCache">true 表示隐藏后进入缓存。</param>
        void Hide(bool willCache);

        /// <summary>执行 Lua <c>OnUpdate</c>，只在显示中每拍调用。</summary>
        /// <param name="deltaSeconds">本拍秒数，非负。</param>
        void Update(float deltaSeconds);

        /// <summary>执行 Lua <c>OnUnload</c> 并释放 Lua 引用。重复调用是空操作。</summary>
        void Unload();
    }

    /// <summary>
    /// Lua 控制器端口，位于 Unity 层。Controller 是常驻单例，跨视图的隐藏和卸载保留，只在桥关闭时
    /// <see cref="Shutdown"/>。由 <see cref="UIViewBase"/> 在初始化时 <see cref="Attach"/>。
    /// <para>线程：Unity 主线程调用。</para>
    /// </summary>
    public interface IUILuaController
    {
        /// <summary>Lua 控制器表，供视图反向取 Controller 和 Lua 侧比较引用。关闭后失效。</summary>
        object Handle { get; }

        /// <summary>把视图和模型交给控制器，并写入初始状态。重复绑定前先 <see cref="Detach"/>。</summary>
        /// <param name="view">本界面的 Lua 视图端口，不得为 null，控制器只读它。</param>
        /// <param name="host">本界面的 C# 视图，不得为 null，控制器只读它。</param>
        /// <param name="model">本界面的模型端口，可为 null；非 null 时控制器通过它访问数据。</param>
        void Attach(IUILuaView view, UIViewBase host, IUILuaModel model);

        /// <summary>解除视图引用，保留控制器实例。卸载视图时调用。</summary>
        void Detach();

        /// <summary>把视图状态通知给 Lua <c>OnViewStatusChanged</c>。</summary>
        /// <param name="status">新状态。</param>
        void SetStatus(UIViewStatus status);

        /// <summary>执行 Lua <c>OnUpdate</c>，只在显示中每拍调用。</summary>
        /// <param name="deltaSeconds">本拍秒数，非负。</param>
        void Update(float deltaSeconds);

        /// <summary>执行 Lua <c>OnShutdown</c> 并释放 Lua 引用。只由桥在关闭时调用，重复调用是空操作。</summary>
        void Shutdown();
    }

    /// <summary>
    /// Lua 模型端口，位于 Unity 层。Model 是常驻单例，只保存数据和处理数据事件；视图不直接持有它。
    /// <para>线程：Unity 主线程调用。</para>
    /// </summary>
    public interface IUILuaModel
    {
        /// <summary>Lua 模型表，供控制器和诊断读取。关闭后失效。</summary>
        object Handle { get; }

        /// <summary>执行 Lua <c>OnInit</c>。只在桥第一次创建该模型时调用一次。</summary>
        void Initialize();

        /// <summary>把视图状态通知给 Lua <c>OnViewStatusChanged</c>。没有绑定视图时是空操作。</summary>
        /// <param name="status">新状态。</param>
        void SetStatus(UIViewStatus status);

        /// <summary>执行 Lua <c>OnShutdown</c> 并释放 Lua 引用。只由桥在关闭时调用，重复调用是空操作。</summary>
        void Shutdown();
    }

    /// <summary>
    /// UI 与 Lua 的端口，位于 Unity 层。组合根把 XLua 层的实现装进 <see cref="UIService"/>，
    /// <see cref="UIModule"/> 通过它创建视图和常驻 MVC，不在 Unity 程序集里引用 xLua。
    /// <para>
    /// 寿命：由 XLua 启动流程创建并安装，关闭时卸载；本接口不拥有 Lua 虚拟机。
    /// 线程：只在 Unity 主线程调用，不建线程、不加锁。
    /// </para>
    /// </summary>
    public interface IUILuaBridge
    {
        /// <summary>虚拟机是否可用。为 false 时打开带 Lua 模块的界面会失败。</summary>
        bool IsAvailable { get; }

        /// <summary>加载模块并创建一个 Lua 视图实例。</summary>
        /// <param name="host">C# 视图，不得为 null；Lua 初始化时拿到这个对象。</param>
        /// <param name="modulePath">Lua 模块路径，不得为空。</param>
        /// <param name="error">失败时写入原因，成功时写入 null。</param>
        /// <returns>创建成功的视图端口；失败返回 null。</returns>
        IUILuaView CreateView(UIViewBase host, string modulePath, out string error);

        /// <summary>取常驻控制器，不存在时创建。</summary>
        /// <param name="modulePath">控制器模块路径，例如 <c>app.ui.main_menu.MainMenuController</c>。</param>
        /// <param name="error">失败时写入原因，成功时写入 null。</param>
        /// <returns>控制器端口；模块不存在或虚拟机不可用时返回 null。</returns>
        IUILuaController GetController(string modulePath, out string error);

        /// <summary>取常驻模型，不存在时创建。</summary>
        /// <param name="modulePath">模型模块路径，例如 <c>app.ui.main_menu.MainMenuModel</c>。</param>
        /// <param name="error">失败时写入原因，成功时写入 null。</param>
        /// <returns>模型端口；模块不存在或虚拟机不可用时返回 null。</returns>
        IUILuaModel GetModel(string modulePath, out string error);

        /// <summary>释放全部常驻 Controller 和 Model。由 UI 模块关闭或 Lua 关闭时调用，重复调用是空操作。</summary>
        void Shutdown();
    }
}
