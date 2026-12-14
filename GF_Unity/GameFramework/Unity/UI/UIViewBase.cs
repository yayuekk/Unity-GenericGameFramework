using System;
using System.Collections.Generic;
using System.Reflection;
using GameFramework.Event;
using GameFramework.Logging;
using GameFramework.Runtime.Event;
using GameFramework.Runtime.Tag;
using GameFramework.Tag;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 所有界面预制体根节点的 C# 基类，位于 Unity 层。层级由派生基类决定，子视图用 <see cref="UIChildView"/>。
    /// <para>
    /// 职责：持有 Lua 视图端口、常驻 Controller 引用、事件袋、组件绑定和子视图树；推进
    /// 初始化、显示、隐藏、每拍更新和卸载。由 <see cref="UIModule"/> 创建和驱动，业务不 <c>new</c>。
    /// </para>
    /// <para>
    /// 生命周期：<see cref="UIModule"/> 实例化成功 → <c>OnInit</c> → 显示 → 每拍 → 隐藏 → 缓存到期或强制关闭
    /// → <c>OnUnload</c> → 实例归还对象池。隐藏时事件、按钮监听和子视图全部清空，重新显示时在
    /// <c>OnShow</c> 里重新登记。
    /// </para>
    /// <para>
    /// 寿命与分配：组件和子节点属于预制体实例，卸载后随实例池复用；事件袋、绑定列表在实例创建时一次分配，
    /// 清空只移除元素不释放列表。打开、关闭、资源实例化是冷路径；每拍回调不分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程访问，没有锁。</para>
    /// </summary>
    public abstract class UIViewBase : MonoBehaviour
    {
        /// <summary>Lua 模块路径，点分格式，例如 <c>app.ui.main_menu.MainMenuView</c>。空表示纯 C# 视图。</summary>
        [SerializeField]
        [Tooltip("Lua 模块路径，例如 app.ui.main_menu.MainMenuView。留空表示纯 C# 视图。")]
        private string _luaModule = string.Empty;

        /// <summary>Lua 源码根目录，编辑器生成脚本时用；运行期不读。</summary>
        [SerializeField]
        [Tooltip("Lua 源码根目录，自动绑定工具按它拼脚本路径。")]
        private string _luaSourceRoot = "Assets/GameFramework/Lua";

        /// <summary>关闭后是否进入缓存。子视图忽略这个值，总是不缓存。</summary>
        [SerializeField]
        [Tooltip("关闭后进入缓存；关闭表示立即卸载。子视图总是立即销毁。")]
        private bool _cacheEnabled = true;

        /// <summary>视图在 <see cref="UIModule"/> 里的打开键，通常是预制体资源键。由模块写入。</summary>
        private string _viewKey = string.Empty;

        /// <summary>当前状态。只由模块和本类型内部推进。</summary>
        private UIViewStatus _status = UIViewStatus.None;

        /// <summary>创建本视图的模块。卸载或场景销毁后为 null。</summary>
        private UIModule _owner;

        /// <summary>父视图；根视图为 null。由模块写入。</summary>
        private UIViewBase _parentView;

        /// <summary>本视图创建的子视图。关闭或卸载时递归拆除。</summary>
        private readonly List<UIViewBase> _children = new List<UIViewBase>(4);

        /// <summary>事件订阅和回调适配器，关闭或卸载时统一清空。</summary>
        private readonly UIEventBag _events = new UIEventBag();

        /// <summary>UGUI 按钮监听，隐藏时移除。</summary>
        private readonly List<ButtonBinding> _buttonBindings = new List<ButtonBinding>(4);

        /// <summary>UGUI 开关监听，隐藏时移除。</summary>
        private readonly List<ToggleBinding> _toggleBindings = new List<ToggleBinding>(4);

        /// <summary>UGUI 滑条监听，隐藏时移除。</summary>
        private readonly List<SliderBinding> _sliderBindings = new List<SliderBinding>(4);

        /// <summary>UGUI 输入框监听，隐藏时移除。</summary>
        private readonly List<InputBinding> _inputBindings = new List<InputBinding>(4);

        /// <summary>UGUI 下拉框监听，隐藏时移除。</summary>
        private readonly List<DropdownBinding> _dropdownBindings = new List<DropdownBinding>(4);

        /// <summary>按字符串派发的 UnityEvent 监听，给 TMP 输入框等使用。</summary>
        private readonly List<StringEventBinding> _stringEventBindings = new List<StringEventBinding>(4);

        /// <summary>按整数派发的 UnityEvent 监听，给 TMP 下拉框等使用。</summary>
        private readonly List<IntEventBinding> _intEventBindings = new List<IntEventBinding>(4);

        /// <summary>滚动视图值变化监听，隐藏时移除。</summary>
        private readonly List<ScrollBinding> _scrollBindings = new List<ScrollBinding>(4);

        /// <summary>输入框结束编辑监听，隐藏时移除。</summary>
        private readonly List<EndEditBinding> _endEditBindings = new List<EndEditBinding>(4);

        /// <summary>指针事件监听，隐藏时从 EventTrigger 上摘除。</summary>
        private readonly List<TriggerBinding> _triggerBindings = new List<TriggerBinding>(4);

        /// <summary>Lua 视图端口；纯 C# 视图为 null。卸载后清空。</summary>
        private IUILuaView _luaView;

        /// <summary>常驻 Lua 控制器；没有 Lua 模块时为 null。</summary>
        private IUILuaController _luaController;

        /// <summary>常驻 Lua 模型；没有 Lua 模块时为 null。视图不直接使用它，只交给控制器。</summary>
        private IUILuaModel _luaModel;

        /// <summary>Lua 模块路径，编辑器工具和打开流程读取。</summary>
        public string LuaModule
        {
            get { return _luaModule; }
        }

        /// <summary>Lua 源码根目录，编辑器工具读取。</summary>
        public string LuaSourceRoot
        {
            get { return _luaSourceRoot; }
        }

        /// <summary>关闭后是否进入缓存。</summary>
        public bool CacheEnabled
        {
            get { return _cacheEnabled; }
        }

        /// <summary>打开键。视图卸载后仍保留，用于诊断和关闭回调。</summary>
        public string ViewKey
        {
            get { return _viewKey; }
        }

        /// <summary>当前状态。Lua 和 C# 只读。</summary>
        public UIViewStatus Status
        {
            get { return _status; }
        }

        /// <summary>本视图所属层级。基类返回 <see cref="UILayer.None"/>，层级基类覆盖它。</summary>
        public virtual UILayer Layer
        {
            get { return UILayer.None; }
        }

        /// <summary>是否是子视图。子视图不占层级，不进入缓存。</summary>
        public bool IsChild
        {
            get { return Layer == UILayer.None; }
        }

        /// <summary>父视图；根视图为 null。</summary>
        public UIViewBase ParentView
        {
            get { return _parentView; }
        }

        /// <summary>本视图的 Lua 视图表；没有 Lua 模块或已卸载时为 null。</summary>
        public object LuaViewHandle
        {
            get { return _luaView == null ? null : _luaView.Handle; }
        }

        /// <summary>本视图的 Lua 控制器端口；没有 Lua 模块时为 null。</summary>
        public IUILuaController LuaController
        {
            get { return _luaController; }
        }

        /// <summary>当前子视图数量，诊断用。</summary>
        public int ChildCount
        {
            get { return _children.Count; }
        }

        /// <summary>是否正在显示。</summary>
        public bool IsShowing
        {
            get { return _status == UIViewStatus.Showing; }
        }

        /// <summary>是否已隐藏或已卸载。</summary>
        public bool IsClosed
        {
            get { return _status == UIViewStatus.Hidden || _status == UIViewStatus.Unloaded; }
        }

        /// <summary>
        /// 模块实例化成功后、显示前调用。写入键和父视图，重置上一次复用的登记；重复调用只重置一次。
        /// </summary>
        /// <param name="key">打开键，不得为空。</param>
        /// <param name="owner">创建本视图的模块，不得为 null。</param>
        /// <param name="parent">父视图，根视图为 null。</param>
        /// <param name="cacheEnabled">关闭后是否进入缓存；子视图忽略。</param>
        internal void Prepare(string key, UIModule owner, UIViewBase parent, bool cacheEnabled)
        {
            _viewKey = key;
            _owner = owner;
            _parentView = parent;
            _cacheEnabled = cacheEnabled;
            _status = UIViewStatus.None;
            _events.Clear();
            ClearBindings();
            _children.Clear();
        }

        /// <summary>
        /// 创建 Lua 视图和常驻 MVC，并执行初始化回调。失败时返回 false，调用方负责归还实例。
        /// </summary>
        /// <param name="bridge">Lua 桥；没有 Lua 模块时可为 null。</param>
        /// <returns>初始化成功返回 true。</returns>
        internal bool InitializeView(IUILuaBridge bridge)
        {
            _status = UIViewStatus.Loading;
            try
            {
                OnInit();
            }
            catch (Exception exception)
            {
                ReportCallbackFailure("OnInit", exception);
            }

            if (!string.IsNullOrEmpty(_luaModule))
            {
                if (bridge == null || !bridge.IsAvailable)
                {
                    Log.Error("UI 视图需要 Lua 模块但 Lua 桥不可用：" + _luaModule);
                    SetStatus(UIViewStatus.Failed);
                    return false;
                }

                _luaView = bridge.CreateView(this, _luaModule, out string viewError);
                if (_luaView == null)
                {
                    Log.Error("UI 视图脚本加载失败：" + _luaModule + "，" + viewError);
                    SetStatus(UIViewStatus.Failed);
                    return false;
                }

                _luaModel = bridge.GetModel(_luaModule + "Model", out _);
                _luaController = bridge.GetController(_luaModule + "Controller", out string controllerError);
                if (_luaController == null)
                {
                    Log.Error("UI 控制器脚本加载失败：" + _luaModule + "Controller，" + controllerError);
                    SetStatus(UIViewStatus.Failed);
                    return false;
                }

                try
                {
                    _luaController.Attach(_luaView, this, _luaModel);
                    _luaController.SetStatus(UIViewStatus.Loading);

                    _luaView.Initialize();
                    _luaView.SetStatus(UIViewStatus.Loading);
                    _luaView.BindComponents();
                }
                catch (Exception exception)
                {
                    // Lua 侧初始化抛错时视图不能留在半初始化状态，交给调用方归还实例。
                    ReportCallbackFailure("Lua Initialize", exception);
                    SetStatus(UIViewStatus.Failed);
                    return false;
                }
            }

            SetStatus(UIViewStatus.Loaded);
            return true;
        }

        /// <summary>
        /// 显示视图。先置为 <see cref="UIViewStatus.Showing"/> 并通知控制器，再执行 C# 和 Lua 的 <c>OnShow</c>。
        /// 重复显示是空操作。
        /// </summary>
        /// <param name="fromCache">true 表示从缓存复活。</param>
        internal void ShowView(bool fromCache)
        {
            if (_status == UIViewStatus.Showing)
            {
                return;
            }

            gameObject.SetActive(true);
            SetStatus(UIViewStatus.Showing);
            try
            {
                OnShow(fromCache);
            }
            catch (Exception exception)
            {
                ReportCallbackFailure("OnShow", exception);
            }

            if (_luaView != null)
            {
                try
                {
                    _luaView.Show(fromCache);
                }
                catch (Exception exception)
                {
                    ReportCallbackFailure("Lua OnShow", exception);
                }
            }
        }

        /// <summary>
        /// 隐藏视图。先置 <see cref="UIViewStatus.Hidden"/> 并通知控制器和模型，再执行 C# 和 Lua 的
        /// <c>OnHide</c>，然后递归卸载子视图、清空事件和绑定，最后停用对象。重复隐藏是空操作。
        /// </summary>
        /// <param name="willCache">true 表示隐藏后进入缓存。</param>
        internal void HideView(bool willCache)
        {
            if (_status == UIViewStatus.Hidden || _status == UIViewStatus.Unloaded)
            {
                return;
            }

            SetStatus(UIViewStatus.Hidden);
            try
            {
                OnHide(willCache);
            }
            catch (Exception exception)
            {
                ReportCallbackFailure("OnHide", exception);
            }

            if (_luaView != null)
            {
                try
                {
                    _luaView.Hide(willCache);
                }
                catch (Exception exception)
                {
                    ReportCallbackFailure("Lua OnHide", exception);
                }
            }

            UnloadChildren();
            ClearBindings();
            _events.Clear();
            gameObject.SetActive(false);
        }

        /// <summary>
        /// 卸载视图。先置 <see cref="UIViewStatus.Unloading"/> 让控制器和模型知道开始卸载，再递归拆除
        /// 子视图和绑定；随后把控制器推进到 <see cref="UIViewStatus.Unloaded"/>，执行 Lua 和 C# 的
        /// <c>OnUnload</c>，最后解除控制器引用。重复卸载是空操作。
        /// </summary>
        internal void UnloadView()
        {
            if (_status == UIViewStatus.Unloaded)
            {
                return;
            }

            SetStatus(UIViewStatus.Unloading);
            UnloadChildren();
            ClearBindings();
            _events.Clear();

            if (_luaController != null)
            {
                _luaController.SetStatus(UIViewStatus.Unloaded);
            }

            if (_luaView != null)
            {
                try
                {
                    _luaView.Unload();
                }
                catch (Exception exception)
                {
                    ReportCallbackFailure("Lua OnUnload", exception);
                }
            }

            try
            {
                OnUnload();
            }
            catch (Exception exception)
            {
                ReportCallbackFailure("OnUnload", exception);
            }

            if (_luaController != null)
            {
                _luaController.Detach();
            }

            _luaView = null;
            _luaController = null;
            _luaModel = null;
            _status = UIViewStatus.Unloaded;
        }

        /// <summary>每拍推进。只在显示中调用，先执行 C# <c>OnUpdate</c>，再执行 Lua 视图和控制器更新。</summary>
        /// <param name="deltaSeconds">本拍秒数，非负。</param>
        internal void Tick(float deltaSeconds)
        {
            if (_status != UIViewStatus.Showing)
            {
                return;
            }

            try
            {
                OnUpdate(deltaSeconds);
            }
            catch (Exception exception)
            {
                ReportCallbackFailure("OnUpdate", exception);
            }

            if (_luaView != null)
            {
                try
                {
                    _luaView.Update(deltaSeconds);
                }
                catch (Exception exception)
                {
                    ReportCallbackFailure("Lua OnUpdate", exception);
                }
            }

            if (_luaController != null)
            {
                try
                {
                    _luaController.Update(deltaSeconds);
                }
                catch (Exception exception)
                {
                    ReportCallbackFailure("Lua Controller OnUpdate", exception);
                }
            }
        }

        /// <summary>把子视图登记到本视图。由模块在子视图初始化成功后调用。</summary>
        /// <param name="child">子视图，不得为 null；本视图保留引用到关闭或卸载。</param>
        internal void AddChild(UIViewBase child)
        {
            if (child == null)
            {
                return;
            }

            child._parentView = this;
            _children.Add(child);
        }

        /// <summary>把子视图从列表移除，不卸载它。由模块在子视图自行销毁时调用。</summary>
        /// <param name="child">子视图，可为 null；为 null 或不在列表时返回 false。</param>
        /// <returns>真正移除了一个子视图返回 true。</returns>
        internal bool RemoveChild(UIViewBase child)
        {
            if (child == null)
            {
                return false;
            }

            int index = _children.IndexOf(child);
            if (index < 0)
            {
                return false;
            }

            _children.RemoveAt(index);
            child._parentView = null;
            return true;
        }

        /// <summary>
        /// 递归卸载全部子视图。从尾部取，避免遍历时删除；子视图实例由模块归还对象池。
        /// 父视图关闭和场景销毁都会走到这里。
        /// </summary>
        internal void UnloadChildren()
        {
            while (_children.Count > 0)
            {
                int last = _children.Count - 1;
                UIViewBase child = _children[last];
                _children.RemoveAt(last);
                if (child == null)
                {
                    continue;
                }

                child._parentView = null;
                if (_owner != null)
                {
                    _owner.UnloadChildView(child);
                }
            }
        }

        /// <summary>由模块在重建映射时读取子视图，不在热路径调用。</summary>
        /// <param name="index">子视图下标。</param>
        /// <returns>对应子视图；越界返回 null。</returns>
        internal UIViewBase GetChild(int index)
        {
            return index >= 0 && index < _children.Count ? _children[index] : null;
        }

        /// <summary>登记一个事件订阅，视图隐藏或卸载时自动取消。</summary>
        /// <param name="subscription">已注册的订阅；无效值忽略。</param>
        public void AddEventSubscription(EventSubscription subscription)
        {
            _events.Add(subscription);
        }

        /// <summary>登记一个可释放对象，视图隐藏或卸载时自动释放。所有权转移给视图。</summary>
        /// <param name="disposable">回调适配器，可为 null。</param>
        public void AddBindingToken(IDisposable disposable)
        {
            _events.Add(disposable);
        }

        /// <summary>
        /// 按主题名订阅事件，订阅凭证放进视图事件袋，隐藏或卸载时自动取消。
        /// 主题必须已经在标签注册表里登记，否则写 Warning 并返回无效订阅。
        /// </summary>
        /// <param name="topicName">点分主题名，例如 <c>Event.UI.BagChanged</c>。</param>
        /// <param name="listener">事件监听器，不得为 null；所有权由事件系统持有到取消。</param>
        /// <returns>订阅凭证；失败返回 <see cref="EventSubscription.Invalid"/>。</returns>
        public EventSubscription Subscribe(string topicName, IEventListener listener)
        {
            if (listener == null)
            {
                Log.Warning("UIViewBase.Subscribe 忽略空监听器。");
                return EventSubscription.Invalid;
            }

            if (string.IsNullOrWhiteSpace(topicName))
            {
                Log.Warning("UIViewBase.Subscribe 收到空白主题名。");
                return EventSubscription.Invalid;
            }

            if (!TagService.TryGetTag(topicName, out TagId topic))
            {
                Log.Warning("UIViewBase 事件主题未登记：" + topicName);
                return EventSubscription.Invalid;
            }

            EventSubscription subscription;
            try
            {
                subscription = EventService.Subscribe(topic, listener);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return EventSubscription.Invalid;
            }

            _events.Add(subscription);
            return subscription;
        }

        /// <summary>按相对路径查找子节点。路径用 <c>/</c> 分隔，相对视图根节点。</summary>
        /// <param name="path">相对路径，不得为空。</param>
        /// <returns>找到的节点；路径为空或找不到时返回 null 并写 Error。</returns>
        public Transform FindTransform(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                Log.Error("UIViewBase 组件路径为空。");
                return null;
            }

            Transform found = transform.Find(path);
            if (found == null)
            {
                Log.Error("UIViewBase 找不到子节点：" + path + "，视图 " + gameObject.name);
            }

            return found;
        }

        /// <summary>按路径取指定类型的组件，找不到时写 Error 并返回 null。</summary>
        /// <typeparam name="T">组件类型。</typeparam>
        /// <param name="path">相对路径。</param>
        /// <returns>组件；找不到时返回 null。</returns>
        public T Bind<T>(string path) where T : Component
        {
            Transform found = FindTransform(path);
            if (found == null)
            {
                return null;
            }

            T component = found.GetComponent<T>();
            if (component == null)
            {
                Log.Error("UIViewBase 节点缺少组件 " + typeof(T).Name + "：" + path);
            }

            return component;
        }

        /// <summary>按路径和运行时类型取组件，供 TMP 等不在 Unity 程序集里引用的类型使用。</summary>
        /// <param name="path">相对路径。</param>
        /// <param name="type">组件类型，不得为 null。</param>
        /// <returns>组件；找不到时返回 null。</returns>
        public Component BindComponent(string path, Type type)
        {
            if (type == null)
            {
                Log.Error("UIViewBase 组件类型为 null。");
                return null;
            }

            Transform found = FindTransform(path);
            if (found == null)
            {
                return null;
            }

            Component component = found.GetComponent(type);
            if (component == null)
            {
                Log.Error("UIViewBase 节点缺少组件 " + type.Name + "：" + path);
            }

            return component;
        }

        /// <summary>按路径取子节点本身，找不到时写 Error 并返回 null。</summary>
        /// <param name="path">相对路径。</param>
        /// <returns>子节点；找不到时返回 null。</returns>
        public GameObject BindObject(string path)
        {
            Transform found = FindTransform(path);
            return found == null ? null : found.gameObject;
        }

        /// <summary>按路径取 Image。</summary>
        public Image BindImage(string path)
        {
            return Bind<Image>(path);
        }

        /// <summary>按路径取 RawImage。</summary>
        public RawImage BindRawImage(string path)
        {
            return Bind<RawImage>(path);
        }

        /// <summary>按路径取 UGUI Text。</summary>
        public Text BindText(string path)
        {
            return Bind<Text>(path);
        }

        /// <summary>按路径取 Button。</summary>
        public Button BindButtonComponent(string path)
        {
            return Bind<Button>(path);
        }

        /// <summary>按路径取 Toggle。</summary>
        public Toggle BindToggleComponent(string path)
        {
            return Bind<Toggle>(path);
        }

        /// <summary>按路径取 Slider。</summary>
        public Slider BindSliderComponent(string path)
        {
            return Bind<Slider>(path);
        }

        /// <summary>按路径取 ScrollRect。</summary>
        public ScrollRect BindScrollRect(string path)
        {
            return Bind<ScrollRect>(path);
        }

        /// <summary>按路径取 UGUI InputField。</summary>
        public InputField BindInputFieldComponent(string path)
        {
            return Bind<InputField>(path);
        }

        /// <summary>按路径取 UGUI Dropdown。</summary>
        public Dropdown BindDropdownComponent(string path)
        {
            return Bind<Dropdown>(path);
        }

        /// <summary>按路径取 CanvasGroup。</summary>
        public CanvasGroup BindCanvasGroup(string path)
        {
            return Bind<CanvasGroup>(path);
        }

        /// <summary>按路径取 Animator。</summary>
        public Animator BindAnimator(string path)
        {
            return Bind<Animator>(path);
        }

        /// <summary>按路径取 RectTransform。</summary>
        public RectTransform BindRectTransform(string path)
        {
            return Bind<RectTransform>(path);
        }

        /// <summary>
        /// 给按钮加点击监听，并登记到视图。隐藏时自动移除，重新显示时在 <c>OnShow</c> 再绑定。
        /// </summary>
        /// <param name="path">按钮节点的相对路径。</param>
        /// <param name="action">点击回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindButton(string path, UnityAction action)
        {
            BindButton(Bind<Button>(path), action);
        }

        /// <summary>
        /// 给已经取到的按钮加点击监听，跳过按路径查找。隐藏时自动移除。
        /// 推荐在 <c>OnBindComponents</c> 里用 <c>BindButtonComponent</c> 取一次并缓存，再在 <c>OnShow</c> 里绑定。
        /// </summary>
        /// <param name="button">按钮组件；null 直接忽略，不写日志。</param>
        /// <param name="action">点击回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindButton(Button button, UnityAction action)
        {
            if (button == null || action == null)
            {
                return;
            }

            button.onClick.AddListener(action);
            _buttonBindings.Add(new ButtonBinding(button, action));
        }

        /// <summary>给开关加值变化监听，隐藏时自动移除。</summary>
        /// <param name="path">开关节点的相对路径。</param>
        /// <param name="action">值变化回调，不得为 null。</param>
        public void BindToggle(string path, UnityAction<bool> action)
        {
            BindToggle(Bind<Toggle>(path), action);
        }

        /// <summary>给已经取到的开关加值变化监听，跳过按路径查找。隐藏时自动移除。</summary>
        /// <param name="toggle">开关组件；null 直接忽略，不写日志。</param>
        /// <param name="action">值变化回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindToggle(Toggle toggle, UnityAction<bool> action)
        {
            if (toggle == null || action == null)
            {
                return;
            }

            toggle.onValueChanged.AddListener(action);
            _toggleBindings.Add(new ToggleBinding(toggle, action));
        }

        /// <summary>给滑条加值变化监听，隐藏时自动移除。</summary>
        /// <param name="path">滑条节点的相对路径。</param>
        /// <param name="action">值变化回调，不得为 null。</param>
        public void BindSlider(string path, UnityAction<float> action)
        {
            BindSlider(Bind<Slider>(path), action);
        }

        /// <summary>给已经取到的滑条加值变化监听，跳过按路径查找。隐藏时自动移除。</summary>
        /// <param name="slider">滑条组件；null 直接忽略，不写日志。</param>
        /// <param name="action">值变化回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindSlider(Slider slider, UnityAction<float> action)
        {
            if (slider == null || action == null)
            {
                return;
            }

            slider.onValueChanged.AddListener(action);
            _sliderBindings.Add(new SliderBinding(slider, action));
        }

        /// <summary>给 UGUI 输入框加文本变化监听，隐藏时自动移除。</summary>
        /// <param name="path">输入框节点的相对路径。</param>
        /// <param name="action">文本变化回调，不得为 null。</param>
        public void BindInputField(string path, UnityAction<string> action)
        {
            BindInputField(Bind<InputField>(path), action);
        }

        /// <summary>给已经取到的 UGUI 输入框加文本变化监听，跳过按路径查找。隐藏时自动移除。</summary>
        /// <param name="input">输入框组件；null 直接忽略，不写日志。</param>
        /// <param name="action">文本变化回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindInputField(InputField input, UnityAction<string> action)
        {
            if (input == null || action == null)
            {
                return;
            }

            input.onValueChanged.AddListener(action);
            _inputBindings.Add(new InputBinding(input, action));
        }

        /// <summary>给 UGUI 下拉框加选项变化监听，隐藏时自动移除。</summary>
        /// <param name="path">下拉框节点的相对路径。</param>
        /// <param name="action">选项变化回调，不得为 null。</param>
        public void BindDropdown(string path, UnityAction<int> action)
        {
            BindDropdown(Bind<Dropdown>(path), action);
        }

        /// <summary>给已经取到的 UGUI 下拉框加选项变化监听，跳过按路径查找。隐藏时自动移除。</summary>
        /// <param name="dropdown">下拉框组件；null 直接忽略，不写日志。</param>
        /// <param name="action">选项变化回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindDropdown(Dropdown dropdown, UnityAction<int> action)
        {
            if (dropdown == null || action == null)
            {
                return;
            }

            dropdown.onValueChanged.AddListener(action);
            _dropdownBindings.Add(new DropdownBinding(dropdown, action));
        }

        /// <summary>给滚动视图加滚动监听，隐藏时自动移除。回调参数是归一化位置。</summary>
        /// <param name="path">滚动视图节点的相对路径。</param>
        /// <param name="action">滚动回调，不得为 null。</param>
        public void BindScroll(string path, UnityAction<Vector2> action)
        {
            BindScroll(Bind<ScrollRect>(path), action);
        }

        /// <summary>给已经取到的滚动视图加滚动监听，跳过按路径查找。隐藏时自动移除。</summary>
        /// <param name="scroll">滚动视图组件；null 直接忽略，不写日志。</param>
        /// <param name="action">滚动回调，参数是归一化位置，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindScroll(ScrollRect scroll, UnityAction<Vector2> action)
        {
            if (scroll == null || action == null)
            {
                return;
            }

            scroll.onValueChanged.AddListener(action);
            _scrollBindings.Add(new ScrollBinding(scroll, action));
        }

        /// <summary>给输入框加结束编辑监听，隐藏时自动移除。回车或失去焦点时触发。</summary>
        /// <param name="path">输入框节点的相对路径。</param>
        /// <param name="action">结束编辑回调，参数是最终文本，不得为 null。</param>
        public void BindInputEndEdit(string path, UnityAction<string> action)
        {
            BindInputEndEdit(Bind<InputField>(path), action);
        }

        /// <summary>给已经取到的输入框加结束编辑监听，跳过按路径查找。隐藏时自动移除。</summary>
        /// <param name="input">输入框组件；null 直接忽略，不写日志。</param>
        /// <param name="action">结束编辑回调，参数是最终文本，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindInputEndEdit(InputField input, UnityAction<string> action)
        {
            if (input == null || action == null)
            {
                return;
            }

            input.onEndEdit.AddListener(action);
            _endEditBindings.Add(new EndEditBinding(input, action));
        }

        /// <summary>
        /// 给节点加指针事件监听，隐藏时从 <see cref="EventTrigger"/> 上摘除。节点没有 EventTrigger 时
        /// 自动补一个，属于打开界面时的冷路径分配。
        /// </summary>
        /// <param name="path">节点相对路径。</param>
        /// <param name="eventType">事件类型，例如 <see cref="EventTriggerType.PointerClick"/>。</param>
        /// <param name="action">无参回调，不得为 null。</param>
        public void BindPointer(string path, EventTriggerType eventType, UnityAction action)
        {
            Transform found = FindTransform(path);
            if (found == null)
            {
                return;
            }

            BindPointer(found.gameObject, eventType, action);
        }

        /// <summary>
        /// 给已经取到的组件所在的节点加指针事件监听，跳过按路径查找。隐藏时自动摘除。
        /// Image、RectTransform 等任何组件都可以作为挂载点。
        /// </summary>
        /// <param name="target">挂载指针事件的组件；null 直接忽略，不写日志。</param>
        /// <param name="eventType">事件类型，例如 <see cref="EventTriggerType.PointerClick"/>。</param>
        /// <param name="action">无参回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindPointer(Component target, EventTriggerType eventType, UnityAction action)
        {
            BindPointer(target == null ? null : target.gameObject, eventType, action);
        }

        /// <summary>
        /// 给节点 GameObject 加指针事件监听，跳过按路径查找。节点没有 EventTrigger 时自动补一个。
        /// </summary>
        /// <param name="target">目标节点；null 直接忽略，不写日志。</param>
        /// <param name="eventType">事件类型，例如 <see cref="EventTriggerType.PointerClick"/>。</param>
        /// <param name="action">无参回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindPointer(GameObject target, EventTriggerType eventType, UnityAction action)
        {
            if (target == null || action == null)
            {
                return;
            }

            EventTrigger trigger = target.GetComponent<EventTrigger>();
            if (trigger == null)
            {
                trigger = target.AddComponent<EventTrigger>();
            }

            EventTrigger.Entry entry = new EventTrigger.Entry { eventID = eventType };
            entry.callback.AddListener(data => action());
            trigger.triggers.Add(entry);
            _triggerBindings.Add(new TriggerBinding(trigger, entry));
        }

        /// <summary>
        /// 按组件类型和事件名给 <c>UnityEvent&lt;string&gt;</c> 加监听，给 TMP 输入框等不在 Unity 程序集里
        /// 直接引用的组件使用。隐藏时自动移除。
        /// </summary>
        /// <param name="path">组件所在节点的相对路径。</param>
        /// <param name="componentType">组件类型，不得为 null。</param>
        /// <param name="eventName">事件属性名，例如 <c>onValueChanged</c>。</param>
        /// <param name="action">回调，不得为 null。</param>
        public void BindStringEvent(string path, Type componentType, string eventName, UnityAction<string> action)
        {
            if (componentType == null)
            {
                Log.Error("UIViewBase 组件类型为 null。");
                return;
            }

            BindStringEvent(BindComponent(path, componentType), eventName, action);
        }

        /// <summary>
        /// 给已经取到的组件的 <c>UnityEvent&lt;string&gt;</c> 加监听，跳过按路径查找。隐藏时自动移除。
        /// 事件属性按组件运行时类型反射获取，不额外传类型。
        /// </summary>
        /// <param name="component">组件；null 直接忽略，不写日志。</param>
        /// <param name="eventName">事件属性名，例如 <c>onValueChanged</c>。</param>
        /// <param name="action">回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindStringEvent(Component component, string eventName, UnityAction<string> action)
        {
            if (component == null || action == null)
            {
                return;
            }

            Type componentType = component.GetType();
            PropertyInfo property = componentType.GetProperty(eventName, BindingFlags.Public | BindingFlags.Instance);
            if (property == null || !(property.GetValue(component, null) is UnityEvent<string> unityEvent))
            {
                Log.Error("UIViewBase 组件 " + componentType.Name + " 没有字符串事件：" + eventName);
                return;
            }

            unityEvent.AddListener(action);
            _stringEventBindings.Add(new StringEventBinding(unityEvent, action));
        }

        /// <summary>
        /// 按组件类型和事件名给 <c>UnityEvent&lt;int&gt;</c> 加监听，给 TMP 下拉框等使用。隐藏时自动移除。
        /// </summary>
        /// <param name="path">组件所在节点的相对路径。</param>
        /// <param name="componentType">组件类型，不得为 null。</param>
        /// <param name="eventName">事件属性名，例如 <c>onValueChanged</c>。</param>
        /// <param name="action">回调，不得为 null。</param>
        public void BindIntEvent(string path, Type componentType, string eventName, UnityAction<int> action)
        {
            if (componentType == null)
            {
                Log.Error("UIViewBase 组件类型为 null。");
                return;
            }

            BindIntEvent(BindComponent(path, componentType), eventName, action);
        }

        /// <summary>
        /// 给已经取到的组件的 <c>UnityEvent&lt;int&gt;</c> 加监听，跳过按路径查找。隐藏时自动移除。
        /// 事件属性按组件运行时类型反射获取，不额外传类型。
        /// </summary>
        /// <param name="component">组件；null 直接忽略，不写日志。</param>
        /// <param name="eventName">事件属性名，例如 <c>onValueChanged</c>。</param>
        /// <param name="action">回调，不得为 null；所有权不转移，隐藏时移除。</param>
        public void BindIntEvent(Component component, string eventName, UnityAction<int> action)
        {
            if (component == null || action == null)
            {
                return;
            }

            Type componentType = component.GetType();
            PropertyInfo property = componentType.GetProperty(eventName, BindingFlags.Public | BindingFlags.Instance);
            if (property == null || !(property.GetValue(component, null) is UnityEvent<int> unityEvent))
            {
                Log.Error("UIViewBase 组件 " + componentType.Name + " 没有整数事件：" + eventName);
                return;
            }

            unityEvent.AddListener(action);
            _intEventBindings.Add(new IntEventBinding(unityEvent, action));
        }

        /// <summary>设置预制体根的激活状态，只切换 GameObject，不推进状态机。给纯表现开关使用。</summary>
        /// <param name="visible">true 显示，false 隐藏 GameObject。</param>
        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
        }

        /// <summary>
        /// 异步创建子视图，走资源模块的实例化接口。子视图挂在父视图下，生命周期跟随父视图；
        /// 父视图关闭或卸载时自动销毁，不进入缓存。
        /// </summary>
        /// <param name="key">子视图预制体资源键，不得为空。</param>
        /// <param name="parent">挂载父节点；为 null 时挂在当前视图根节点。</param>
        /// <param name="onLoaded">创建成功回调，参数是子视图；可为 null。</param>
        /// <param name="onFailed">失败回调，参数是原因；可为 null。</param>
        public void CreateChildAsync(string key, Transform parent, Action<UIViewBase> onLoaded, Action<string> onFailed)
        {
            if (_owner == null || _status == UIViewStatus.Unloaded || _status == UIViewStatus.Hidden)
            {
                if (onFailed != null)
                {
                    onFailed("父视图已经隐藏或卸载，不能创建子视图。");
                }

                return;
            }

            _owner.CreateChildAsync(this, key, parent == null ? transform : parent, onLoaded, onFailed);
        }

        /// <summary>销毁一个直接子视图。子视图实例归还对象池，父视图列表同步移除。</summary>
        /// <param name="child">要销毁的子视图，可为 null；不在列表里时忽略。</param>
        public void DestroyChild(UIViewBase child)
        {
            if (_owner != null)
            {
                _owner.DestroyChild(this, child);
            }
        }

        /// <summary>关闭自己。根视图默认走隐藏和缓存；子视图直接从父视图移除并归还对象池。</summary>
        public void CloseSelf()
        {
            if (IsChild)
            {
                if (_parentView != null)
                {
                    _parentView.DestroyChild(this);
                }

                return;
            }

            if (_owner != null)
            {
                _owner.Close(_viewKey, false);
            }
        }

        /// <summary>关闭自己并立即卸载，不进入缓存。子视图同样从父视图移除。</summary>
        public void CloseSelfImmediate()
        {
            if (IsChild)
            {
                if (_parentView != null)
                {
                    _parentView.DestroyChild(this);
                }

                return;
            }

            if (_owner != null)
            {
                _owner.Close(_viewKey, true);
            }
        }

        /// <summary>初始化回调。C# 子类在这里取组件和做一次性准备；Lua 视图的对应回调是 <c>OnInit</c>。</summary>
        protected virtual void OnInit()
        {
        }

        /// <summary>显示回调。每次显示都执行，事件和按钮监听应在这里绑定。</summary>
        /// <param name="fromCache">true 表示从缓存复活。</param>
        protected virtual void OnShow(bool fromCache)
        {
        }

        /// <summary>隐藏回调。此时事件和子视图还没被清空，可以在这里做收尾。</summary>
        /// <param name="willCache">true 表示隐藏后进入缓存。</param>
        protected virtual void OnHide(bool willCache)
        {
        }

        /// <summary>每拍回调。只在显示中执行。</summary>
        /// <param name="deltaSeconds">本拍秒数，非负。</param>
        protected virtual void OnUpdate(float deltaSeconds)
        {
        }

        /// <summary>卸载回调。Lua 引用、子视图和事件已经或即将被清空，不要在这里再访问它们。</summary>
        protected virtual void OnUnload()
        {
        }

        /// <summary>
        /// 场景销毁或预制体被外部销毁时兜底清理：释放 Lua 引用、事件和绑定，并通知模块从映射里移除。
        /// 模块正常卸载会先把状态置为 <see cref="UIViewStatus.Unloaded"/>，这里不会重复执行。
        /// </summary>
        private void OnDestroy()
        {
            _events.Clear();
            ClearBindings();

            if (_status != UIViewStatus.Unloaded)
            {
                _status = UIViewStatus.Unloaded;
                if (_luaController != null)
                {
                    _luaController.SetStatus(UIViewStatus.Unloaded);
                }

                if (_luaView != null)
                {
                    _luaView.Unload();
                }

                if (_luaController != null)
                {
                    _luaController.Detach();
                }

                _luaView = null;
                _luaController = null;
                _luaModel = null;
            }

            UIModule owner = _owner;
            _owner = null;
            _parentView = null;
            if (owner != null)
            {
                owner.NotifyViewDestroyed(this);
            }
        }

        /// <summary>设置状态并通知控制器；状态没变时不重复通知。</summary>
        /// <param name="status">新状态。</param>
        private void SetStatus(UIViewStatus status)
        {
            if (_status == status)
            {
                return;
            }

            _status = status;
            if (_luaView != null)
            {
                _luaView.SetStatus(status);
            }

            if (_luaController != null)
            {
                _luaController.SetStatus(status);
            }
        }

        /// <summary>
        /// 记录一次生命周期回调抛出的异常，然后让状态机继续推进。位于 Unity 层，只在主线程调用。
        /// 业务回调（C# 覆写或 Lua 钩子）抛错时不能把打开、隐藏、卸载流程打断，否则视图会停在半状态；
        /// 这里只写 Error 日志并带上视图键和回调名，不重抛、不做补偿。
        /// </summary>
        /// <param name="callbackName">回调名，例如 <c>OnShow</c>、<c>Lua OnUpdate</c>，用于定位。</param>
        /// <param name="exception">回调抛出的异常，不得为 null；由日志系统格式化。</param>
        private void ReportCallbackFailure(string callbackName, Exception exception)
        {
            Log.Error("UI 视图 " + _viewKey + "（" + GetType().Name + "）的 " + callbackName + " 回调抛异常。");
            Log.Error(exception);
        }

        /// <summary>移除全部按钮、开关、滑条、输入框和下拉框监听，然后清空列表。重复调用是空操作。</summary>
        private void ClearBindings()
        {
            for (int i = 0; i < _buttonBindings.Count; i++)
            {
                ButtonBinding binding = _buttonBindings[i];
                if (binding.Target != null && binding.Action != null)
                {
                    binding.Target.onClick.RemoveListener(binding.Action);
                }
            }

            _buttonBindings.Clear();

            for (int i = 0; i < _toggleBindings.Count; i++)
            {
                ToggleBinding binding = _toggleBindings[i];
                if (binding.Target != null && binding.Action != null)
                {
                    binding.Target.onValueChanged.RemoveListener(binding.Action);
                }
            }

            _toggleBindings.Clear();

            for (int i = 0; i < _sliderBindings.Count; i++)
            {
                SliderBinding binding = _sliderBindings[i];
                if (binding.Target != null && binding.Action != null)
                {
                    binding.Target.onValueChanged.RemoveListener(binding.Action);
                }
            }

            _sliderBindings.Clear();

            for (int i = 0; i < _inputBindings.Count; i++)
            {
                InputBinding binding = _inputBindings[i];
                if (binding.Target != null && binding.Action != null)
                {
                    binding.Target.onValueChanged.RemoveListener(binding.Action);
                }
            }

            _inputBindings.Clear();

            for (int i = 0; i < _dropdownBindings.Count; i++)
            {
                DropdownBinding binding = _dropdownBindings[i];
                if (binding.Target != null && binding.Action != null)
                {
                    binding.Target.onValueChanged.RemoveListener(binding.Action);
                }
            }

            _dropdownBindings.Clear();

            for (int i = 0; i < _stringEventBindings.Count; i++)
            {
                StringEventBinding binding = _stringEventBindings[i];
                if (binding.Event != null && binding.Action != null)
                {
                    binding.Event.RemoveListener(binding.Action);
                }
            }

            _stringEventBindings.Clear();

            for (int i = 0; i < _intEventBindings.Count; i++)
            {
                IntEventBinding binding = _intEventBindings[i];
                if (binding.Event != null && binding.Action != null)
                {
                    binding.Event.RemoveListener(binding.Action);
                }
            }

            _intEventBindings.Clear();

            for (int i = 0; i < _scrollBindings.Count; i++)
            {
                ScrollBinding binding = _scrollBindings[i];
                if (binding.Target != null && binding.Action != null)
                {
                    binding.Target.onValueChanged.RemoveListener(binding.Action);
                }
            }

            _scrollBindings.Clear();

            for (int i = 0; i < _endEditBindings.Count; i++)
            {
                EndEditBinding binding = _endEditBindings[i];
                if (binding.Target != null && binding.Action != null)
                {
                    binding.Target.onEndEdit.RemoveListener(binding.Action);
                }
            }

            _endEditBindings.Clear();

            for (int i = 0; i < _triggerBindings.Count; i++)
            {
                TriggerBinding binding = _triggerBindings[i];
                if (binding.Target != null && binding.Entry != null)
                {
                    binding.Target.triggers.Remove(binding.Entry);
                }
            }

            _triggerBindings.Clear();
        }

        /// <summary>按钮监听登记项。</summary>
        private readonly struct ButtonBinding
        {
            /// <summary>目标按钮。</summary>
            public readonly Button Target;

            /// <summary>点击回调。</summary>
            public readonly UnityAction Action;

            /// <summary>创建登记项。</summary>
            public ButtonBinding(Button target, UnityAction action)
            {
                Target = target;
                Action = action;
            }
        }

        /// <summary>开关监听登记项。</summary>
        private readonly struct ToggleBinding
        {
            /// <summary>目标开关。</summary>
            public readonly Toggle Target;

            /// <summary>值变化回调。</summary>
            public readonly UnityAction<bool> Action;

            /// <summary>创建登记项。</summary>
            public ToggleBinding(Toggle target, UnityAction<bool> action)
            {
                Target = target;
                Action = action;
            }
        }

        /// <summary>滑条监听登记项。</summary>
        private readonly struct SliderBinding
        {
            /// <summary>目标滑条。</summary>
            public readonly Slider Target;

            /// <summary>值变化回调。</summary>
            public readonly UnityAction<float> Action;

            /// <summary>创建登记项。</summary>
            public SliderBinding(Slider target, UnityAction<float> action)
            {
                Target = target;
                Action = action;
            }
        }

        /// <summary>输入框监听登记项。</summary>
        private readonly struct InputBinding
        {
            /// <summary>目标输入框。</summary>
            public readonly InputField Target;

            /// <summary>文本变化回调。</summary>
            public readonly UnityAction<string> Action;

            /// <summary>创建登记项。</summary>
            public InputBinding(InputField target, UnityAction<string> action)
            {
                Target = target;
                Action = action;
            }
        }

        /// <summary>下拉框监听登记项。</summary>
        private readonly struct DropdownBinding
        {
            /// <summary>目标下拉框。</summary>
            public readonly Dropdown Target;

            /// <summary>选项变化回调。</summary>
            public readonly UnityAction<int> Action;

            /// <summary>创建登记项。</summary>
            public DropdownBinding(Dropdown target, UnityAction<int> action)
            {
                Target = target;
                Action = action;
            }
        }

        /// <summary>字符串 UnityEvent 监听登记项。</summary>
        private readonly struct StringEventBinding
        {
            /// <summary>目标事件。</summary>
            public readonly UnityEvent<string> Event;

            /// <summary>回调。</summary>
            public readonly UnityAction<string> Action;

            /// <summary>创建登记项。</summary>
            public StringEventBinding(UnityEvent<string> unityEvent, UnityAction<string> action)
            {
                Event = unityEvent;
                Action = action;
            }
        }

        /// <summary>整数 UnityEvent 监听登记项。</summary>
        private readonly struct IntEventBinding
        {
            /// <summary>目标事件。</summary>
            public readonly UnityEvent<int> Event;

            /// <summary>回调。</summary>
            public readonly UnityAction<int> Action;

            /// <summary>创建登记项。</summary>
            public IntEventBinding(UnityEvent<int> unityEvent, UnityAction<int> action)
            {
                Event = unityEvent;
                Action = action;
            }
        }

        /// <summary>滚动视图监听登记项。</summary>
        private readonly struct ScrollBinding
        {
            /// <summary>目标滚动视图。</summary>
            public readonly ScrollRect Target;

            /// <summary>滚动回调。</summary>
            public readonly UnityAction<Vector2> Action;

            /// <summary>创建登记项。</summary>
            public ScrollBinding(ScrollRect target, UnityAction<Vector2> action)
            {
                Target = target;
                Action = action;
            }
        }

        /// <summary>输入框结束编辑监听登记项。</summary>
        private readonly struct EndEditBinding
        {
            /// <summary>目标输入框。</summary>
            public readonly InputField Target;

            /// <summary>结束编辑回调。</summary>
            public readonly UnityAction<string> Action;

            /// <summary>创建登记项。</summary>
            public EndEditBinding(InputField target, UnityAction<string> action)
            {
                Target = target;
                Action = action;
            }
        }

        /// <summary>指针事件监听登记项。隐藏时从 EventTrigger 上移除对应条目。</summary>
        private readonly struct TriggerBinding
        {
            /// <summary>目标 EventTrigger。</summary>
            public readonly EventTrigger Target;

            /// <summary>登记的事件条目。</summary>
            public readonly EventTrigger.Entry Entry;

            /// <summary>创建登记项。</summary>
            public TriggerBinding(EventTrigger target, EventTrigger.Entry entry)
            {
                Target = target;
                Entry = entry;
            }
        }
    }
}
