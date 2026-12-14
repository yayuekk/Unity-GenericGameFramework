using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Runtime.Event;
using GameFramework.Unity.UI;
using UnityEngine;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// UI 的 Lua 桥实现，位于 XLua 层（编译进 <c>XLua</c> 程序集）。把 <see cref="UIViewBase"/> 的生命周期
    /// 转发给 Lua 视图、控制器和模型，并缓存常驻 MVC。
    /// <para>
    /// 职责：模块加载、实例创建、生命周期函数缓存、Lua 回调适配器、常驻 Controller/Model 缓存和释放。
    /// 不创建视图、不决定层级、不操作资源；这些由 <see cref="UIModule"/> 负责。
    /// </para>
    /// <para>
    /// 寿命与分配：桥在 Lua 启动后创建一次，属于启动期长生命；Controller 和 Model 每个 Lua 模块一份，
    /// 常驻到桥关闭。视图适配器每次实例化创建一个，卸载时释放。Lua 回调用 <c>Action</c> 系列零分配入口；
    /// 模块加载、创建实例和错误日志是冷路径，允许分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    internal sealed class LuaUIBridge : IUILuaBridge
    {
        /// <summary>常驻控制器缓存，键是控制器模块路径。桥关闭时全部释放。</summary>
        private readonly Dictionary<string, LuaUIControllerAdapter> _controllers =
            new Dictionary<string, LuaUIControllerAdapter>(16);

        /// <summary>常驻模型缓存，键是模型模块路径。桥关闭时全部释放。</summary>
        private readonly Dictionary<string, LuaUIModelAdapter> _models =
            new Dictionary<string, LuaUIModelAdapter>(16);

        /// <summary>桥是否已经关闭。关闭后不再创建视图或 MVC。</summary>
        private bool _isShutdown;

        /// <summary>虚拟机是否可用。Lua 关闭后为 false。</summary>
        public bool IsAvailable
        {
            get { return !_isShutdown && LuaBridge.IsAlive && LuaBridge.Environment != null; }
        }

        /// <summary>加载 Lua 视图模块并创建实例。</summary>
        /// <param name="host">C# 视图，不得为 null。</param>
        /// <param name="modulePath">Lua 模块路径，不得为空。</param>
        /// <param name="error">失败原因；成功时为 null。</param>
        /// <returns>视图适配器；失败返回 null。</returns>
        public IUILuaView CreateView(UIViewBase host, string modulePath, out string error)
        {
            error = null;
            if (host == null)
            {
                error = "C# 视图为空。";
                return null;
            }

            if (!IsAvailable)
            {
                error = "Lua 虚拟机不可用。";
                return null;
            }

            if (!TryRequireClass(modulePath, out LuaTable classTable, out error))
            {
                return null;
            }

            LuaFunction constructor = null;
            try
            {
                constructor = classTable.Get<LuaFunction>("new");
                if (constructor == null)
                {
                    error = "Lua 模块没有 new：" + modulePath;
                    return null;
                }

                object[] result = constructor.Call(host);
                if (result == null || result.Length == 0 || !(result[0] is LuaTable instance))
                {
                    error = "Lua 模块 new 没有返回视图表：" + modulePath;
                    return null;
                }

                return new LuaUIViewAdapter(instance);
            }
            catch (Exception exception)
            {
                error = exception.Message;
                Log.Error("创建 Lua UI 视图失败：" + modulePath);
                Log.Error(exception);
                return null;
            }
            finally
            {
                DisposeLuaFunction(ref constructor);
                DisposeTable(ref classTable);
            }
        }

        /// <summary>取常驻控制器，不存在时加载并创建；<c>OnInit</c> 在第一次 Attach 时执行。</summary>
        /// <param name="modulePath">控制器模块路径。</param>
        /// <param name="error">失败原因；成功时为 null。</param>
        /// <returns>控制器适配器；失败返回 null。</returns>
        public IUILuaController GetController(string modulePath, out string error)
        {
            error = null;
            if (_isShutdown)
            {
                error = "Lua UI 桥已经关闭。";
                return null;
            }

            LuaUIControllerAdapter cached;
            if (_controllers.TryGetValue(modulePath, out cached))
            {
                return cached;
            }

            if (!TryCreateSingleton(modulePath, out LuaTable table, out error))
            {
                return null;
            }

            LuaUIControllerAdapter adapter = new LuaUIControllerAdapter(table);
            _controllers.Add(modulePath, adapter);
            return adapter;
        }

        /// <summary>取常驻模型，不存在时加载并创建；创建后立即执行 <c>OnInit</c>。</summary>
        /// <param name="modulePath">模型模块路径。</param>
        /// <param name="error">失败原因；成功时为 null。</param>
        /// <returns>模型适配器；失败返回 null。</returns>
        public IUILuaModel GetModel(string modulePath, out string error)
        {
            error = null;
            if (_isShutdown)
            {
                error = "Lua UI 桥已经关闭。";
                return null;
            }

            LuaUIModelAdapter cached;
            if (_models.TryGetValue(modulePath, out cached))
            {
                return cached;
            }

            if (!TryCreateSingleton(modulePath, out LuaTable table, out error))
            {
                return null;
            }

            LuaUIModelAdapter adapter = new LuaUIModelAdapter(table);
            _models.Add(modulePath, adapter);
            adapter.Initialize();
            return adapter;
        }

        /// <summary>释放全部常驻 Controller 和 Model。先关控制器，再关模型，重复调用是空操作。</summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;

            foreach (KeyValuePair<string, LuaUIControllerAdapter> pair in _controllers)
            {
                pair.Value.Shutdown();
            }

            _controllers.Clear();

            foreach (KeyValuePair<string, LuaUIModelAdapter> pair in _models)
            {
                pair.Value.Shutdown();
            }

            _models.Clear();
        }

        /// <summary>加载模块并确认返回类表。</summary>
        /// <param name="modulePath">模块路径。</param>
        /// <param name="classTable">成功时写入类表，调用方负责 Dispose。</param>
        /// <param name="error">失败原因。</param>
        /// <returns>加载成功返回 true。</returns>
        private static bool TryRequireClass(string modulePath, out LuaTable classTable, out string error)
        {
            classTable = null;
            error = null;

            if (string.IsNullOrEmpty(modulePath))
            {
                error = "Lua UI 模块路径为空。";
                return false;
            }

            LuaEnv environment = LuaBridge.Environment;
            if (environment == null)
            {
                error = "Lua 虚拟机不可用。";
                return false;
            }

            try
            {
                object[] result = environment.DoString(
                    "return require('" + modulePath + "')",
                    modulePath,
                    null);
                if (result == null || result.Length == 0 || !(result[0] is LuaTable table))
                {
                    error = "模块没有返回类表：" + modulePath;
                    return false;
                }

                classTable = table;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                Log.Error("加载 Lua UI 模块失败：" + modulePath);
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>加载单例模块并调用类上的 <c>Instance(cls)</c> 取实例。</summary>
        /// <param name="modulePath">模块路径。</param>
        /// <param name="table">成功时写入实例表，调用方负责 Dispose。</param>
        /// <param name="error">失败原因。</param>
        /// <returns>创建成功返回 true。</returns>
        private static bool TryCreateSingleton(string modulePath, out LuaTable table, out string error)
        {
            table = null;
            if (!TryRequireClass(modulePath, out LuaTable classTable, out error))
            {
                return false;
            }

            LuaFunction instanceFunction = null;
            try
            {
                instanceFunction = classTable.Get<LuaFunction>("Instance");
                if (instanceFunction == null)
                {
                    error = "Lua UI 单例模块没有 Instance：" + modulePath;
                    Log.Error(error);
                    return false;
                }

                object[] result = instanceFunction.Call(classTable);
                if (result == null || result.Length == 0 || !(result[0] is LuaTable instance))
                {
                    error = "Lua UI 单例 Instance 没有返回表：" + modulePath;
                    Log.Error(error);
                    return false;
                }

                table = instance;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                Log.Error("创建 Lua UI 单例失败：" + modulePath);
                Log.Error(exception);
                return false;
            }
            finally
            {
                DisposeLuaFunction(ref instanceFunction);
                DisposeTable(ref classTable);
            }
        }

        /// <summary>释放一个 Lua 函数引用；null 安全。</summary>
        /// <param name="function">函数字段，调用后为 null。</param>
        internal static void DisposeLuaFunction(ref LuaFunction function)
        {
            LuaBridge.Release(ref function);
        }

        /// <summary>
        /// 安全释放一个 Lua 表引用。虚拟机已经销毁时只清引用、不回调 xLua，避免在已释放的
        /// <c>LuaEnv</c> 上继续操作引用表。调用返回后该字段为 null，调用方不得再使用这张表。
        /// </summary>
        /// <param name="table">表字段，调用后为 null。</param>
        internal static void DisposeTable(ref LuaTable table)
        {
            LuaTable current = table;
            table = null;
            if (current == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                current.Dispose();
            }
            catch (Exception exception)
            {
                Log.Error("释放 Lua UI 表失败：");
                Log.Error(exception);
            }
        }
    }

    /// <summary>
    /// Lua 回调和生命周期调用的统一入口，位于 XLua 层。所有调用先检查虚拟机存活，
    /// 用 xLua 的 <c>Action</c> 系列零分配入口，异常写日志不向 Unity 抛出。
    /// <para>线程：只在 Unity 主线程调用。</para>
    /// </summary>
    internal static class LuaUIInvoke
    {
        /// <summary>调用无参数方法，第一个参数是 Lua 表自身。</summary>
        /// <param name="function">Lua 函数，可为 null。</param>
        /// <param name="self">Lua 表，可为 null。</param>
        public static void CallSelf(LuaFunction function, LuaTable self)
        {
            if (function == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                function.Action(self);
            }
            catch (Exception exception)
            {
                Log.Error("Lua UI 回调失败：");
                Log.Error(exception);
            }
        }

        /// <summary>调用带一个参数的方法，第一个参数是 Lua 表自身。</summary>
        /// <typeparam name="T">第二个参数类型。</typeparam>
        /// <param name="function">Lua 函数，可为 null。</param>
        /// <param name="self">Lua 表，可为 null。</param>
        /// <param name="argument">第二个参数。</param>
        public static void CallSelf<T>(LuaFunction function, LuaTable self, T argument)
        {
            if (function == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                function.Action(self, argument);
            }
            catch (Exception exception)
            {
                Log.Error("Lua UI 回调失败：");
                Log.Error(exception);
            }
        }

        /// <summary>调用无参数、无 self 的函数。</summary>
        /// <param name="function">Lua 函数，可为 null。</param>
        public static void Call(LuaFunction function)
        {
            if (function == null || !LuaBridge.IsAlive)
            {
                return;
            }

            try
            {
                function.Call();
            }
            catch (Exception exception)
            {
                Log.Error("Lua UI 回调失败：");
                Log.Error(exception);
            }
        }
    }

    /// <summary>
    /// Lua 视图适配器，位于 XLua 层。缓存 <c>OnInit</c>、<c>OnBindComponents</c>、<c>OnShow</c>、
    /// <c>OnHide</c>、<c>OnUpdate</c>、<c>OnUnload</c> 六个函数，生命周期按 <see cref="UIViewBase"/> 的推进调用。
    /// <para>寿命：每次实例化创建一个，<see cref="Unload"/> 后释放全部 Lua 引用和表句柄。</para>
    /// <para>线程：只在 Unity 主线程调用。</para>
    /// </summary>
    internal sealed class LuaUIViewAdapter : IUILuaView
    {
        /// <summary>Lua 视图表。</summary>
        private LuaTable _table;

        /// <summary>初始化函数。</summary>
        private LuaFunction _onInit;

        /// <summary>自动生成的组件绑定函数。</summary>
        private LuaFunction _onBindComponents;

        /// <summary>状态变化函数。</summary>
        private LuaFunction _onStateChanged;

        /// <summary>显示函数。</summary>
        private LuaFunction _onShow;

        /// <summary>隐藏函数。</summary>
        private LuaFunction _onHide;

        /// <summary>每拍更新函数。</summary>
        private LuaFunction _onUpdate;

        /// <summary>卸载函数。</summary>
        private LuaFunction _onUnload;

        /// <summary>是否已经卸载。</summary>
        private bool _isUnloaded;

        /// <summary>创建适配器并缓存生命周期函数。</summary>
        /// <param name="table">Lua 视图表，不得为 null，本类型取得表句柄的所有权。</param>
        public LuaUIViewAdapter(LuaTable table)
        {
            _table = table;
            _onInit = GetFunction(table, "OnInit");
            _onBindComponents = GetFunction(table, "OnBindComponents");
            _onStateChanged = GetFunction(table, "OnStateChanged");
            _onShow = GetFunction(table, "OnShow");
            _onHide = GetFunction(table, "OnHide");
            _onUpdate = GetFunction(table, "OnUpdate");
            _onUnload = GetFunction(table, "OnUnload");
        }

        /// <summary>Lua 视图表。</summary>
        public object Handle
        {
            get { return _table; }
        }

        /// <summary>执行 <c>OnInit</c>。</summary>
        public void Initialize()
        {
            if (!_isUnloaded)
            {
                LuaUIInvoke.CallSelf(_onInit, _table);
            }
        }

        /// <summary>执行 <c>OnBindComponents</c>。</summary>
        public void BindComponents()
        {
            if (!_isUnloaded)
            {
                LuaUIInvoke.CallSelf(_onBindComponents, _table);
            }
        }

        /// <summary>执行 <c>OnStateChanged(status)</c>；Lua 未定义时是空操作。</summary>
        /// <param name="status">新状态。</param>
        public void SetStatus(UIViewStatus status)
        {
            if (!_isUnloaded)
            {
                LuaUIInvoke.CallSelf(_onStateChanged, _table, status);
            }
        }

        /// <summary>执行 <c>OnShow(fromCache)</c>。</summary>
        /// <param name="fromCache">是否从缓存复活。</param>
        public void Show(bool fromCache)
        {
            if (!_isUnloaded)
            {
                LuaUIInvoke.CallSelf(_onShow, _table, fromCache);
            }
        }

        /// <summary>执行 <c>OnHide(willCache)</c>。</summary>
        /// <param name="willCache">是否进入缓存。</param>
        public void Hide(bool willCache)
        {
            if (!_isUnloaded)
            {
                LuaUIInvoke.CallSelf(_onHide, _table, willCache);
            }
        }

        /// <summary>执行 <c>OnUpdate(deltaSeconds)</c>。</summary>
        /// <param name="deltaSeconds">本拍秒数。</param>
        public void Update(float deltaSeconds)
        {
            if (!_isUnloaded)
            {
                LuaUIInvoke.CallSelf(_onUpdate, _table, deltaSeconds);
            }
        }

        /// <summary>执行 <c>OnUnload</c> 并释放全部 Lua 引用。重复调用是空操作。</summary>
        public void Unload()
        {
            if (_isUnloaded)
            {
                return;
            }

            LuaUIInvoke.CallSelf(_onUnload, _table);
            _isUnloaded = true;
            ReleaseFunctions();

            LuaUIBridge.DisposeTable(ref _table);
        }

        /// <summary>释放六个生命周期函数引用。</summary>
        private void ReleaseFunctions()
        {
            LuaUIBridge.DisposeLuaFunction(ref _onInit);
            LuaUIBridge.DisposeLuaFunction(ref _onBindComponents);
            LuaUIBridge.DisposeLuaFunction(ref _onStateChanged);
            LuaUIBridge.DisposeLuaFunction(ref _onShow);
            LuaUIBridge.DisposeLuaFunction(ref _onHide);
            LuaUIBridge.DisposeLuaFunction(ref _onUpdate);
            LuaUIBridge.DisposeLuaFunction(ref _onUnload);
        }

        /// <summary>从 Lua 表取函数；不存在或类型不对时返回 null。</summary>
        /// <param name="table">Lua 表。</param>
        /// <param name="name">字段名。</param>
        /// <returns>函数引用或 null；返回非 null 时由适配器负责释放。</returns>
        private static LuaFunction GetFunction(LuaTable table, string name)
        {
            try
            {
                return table.Get<LuaFunction>(name);
            }
            catch (Exception exception)
            {
                Log.Warning("Lua UI 视图字段不是函数：" + name);
                Log.Error(exception);
                return null;
            }
        }
    }

    /// <summary>
    /// Lua 控制器适配器，位于 XLua 层。持有 Lua 控制器表和生命周期函数，跨视图隐藏和卸载常驻；
    /// 视图卸载时只解除引用，桥关闭时才执行 <c>OnShutdown</c>。
    /// <para>线程：只在 Unity 主线程调用。</para>
    /// </summary>
    internal sealed class LuaUIControllerAdapter : IUILuaController
    {
        /// <summary>Lua 控制器表。</summary>
        private LuaTable _table;

        /// <summary>第一次 Attach 时执行的初始化函数。</summary>
        private LuaFunction _onInit;

        /// <summary>状态变化时执行的基础函数，负责清事件后再调用用户覆盖。</summary>
        private LuaFunction _onStatus;

        /// <summary>用户覆盖的状态回调，基础函数缺失时退回它。</summary>
        private LuaFunction _onStatusChanged;

        /// <summary>每拍更新函数。</summary>
        private LuaFunction _onUpdate;

        /// <summary>关闭函数，基础函数缺失时退回它。</summary>
        private LuaFunction _onShutdown;

        /// <summary>基础关闭函数，负责先清事件再调用用户覆盖。</summary>
        private LuaFunction _onShutdownBase;

        /// <summary>是否已经执行过 <c>OnInit</c>。</summary>
        private bool _isInitialized;

        /// <summary>是否已经关闭。</summary>
        private bool _isShutdown;

        /// <summary>当前绑定的模型，可为 null。</summary>
        private IUILuaModel _model;

        /// <summary>创建适配器并缓存函数。</summary>
        /// <param name="table">Lua 控制器表，不得为 null，本类型取得表句柄所有权。</param>
        public LuaUIControllerAdapter(LuaTable table)
        {
            _table = table;
            _onInit = GetFunction(table, "OnInit");
            _onStatus = GetFunction(table, "_OnStatus");
            _onStatusChanged = GetFunction(table, "OnViewStatusChanged");
            _onUpdate = GetFunction(table, "OnUpdate");
            _onShutdown = GetFunction(table, "OnShutdown");
            _onShutdownBase = GetFunction(table, "_OnShutdown");
        }

        /// <summary>Lua 控制器表。</summary>
        public object Handle
        {
            get { return _table; }
        }

        /// <summary>把视图、C# 宿主和模型写入 Lua 表，并在第一次绑定时执行 <c>OnInit</c>。</summary>
        /// <param name="view">Lua 视图端口，不得为 null。</param>
        /// <param name="host">C# 视图，不得为 null。</param>
        /// <param name="model">模型端口，可为 null。</param>
        public void Attach(IUILuaView view, UIViewBase host, IUILuaModel model)
        {
            if (_isShutdown || _table == null)
            {
                return;
            }

            _model = model;
            _table.Set<string, object>("view", view == null ? null : view.Handle);
            _table.Set<string, UIViewBase>("host", host);
            _table.Set<string, object>("model", model == null ? null : model.Handle);

            if (!_isInitialized)
            {
                _isInitialized = true;
                LuaUIInvoke.CallSelf(_onInit, _table);
            }
        }

        /// <summary>解除视图引用，保留控制器实例。卸载视图时调用。</summary>
        public void Detach()
        {
            _model = null;
            if (_isShutdown || _table == null)
            {
                return;
            }

            _table.Set<string, object>("view", null);
            _table.Set<string, object>("host", null);
            _table.Set<string, object>("model", null);
        }

        /// <summary>把状态通知给 Lua，并同步给模型。</summary>
        /// <param name="status">新状态。</param>
        public void SetStatus(UIViewStatus status)
        {
            if (_isShutdown)
            {
                return;
            }

            int value = (int)status;
            if (_onStatus != null)
            {
                LuaUIInvoke.CallSelf(_onStatus, _table, value);
            }
            else
            {
                LuaUIInvoke.CallSelf(_onStatusChanged, _table, value);
            }

            if (_model != null)
            {
                _model.SetStatus(status);
            }
        }

        /// <summary>执行 <c>OnUpdate(deltaSeconds)</c>。</summary>
        /// <param name="deltaSeconds">本拍秒数。</param>
        public void Update(float deltaSeconds)
        {
            if (!_isShutdown)
            {
                LuaUIInvoke.CallSelf(_onUpdate, _table, deltaSeconds);
            }
        }

        /// <summary>执行 <c>OnShutdown</c> 并释放全部 Lua 引用。重复调用是空操作。</summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            LuaUIInvoke.CallSelf(_onShutdownBase ?? _onShutdown, _table);
            _isShutdown = true;
            _model = null;
            ReleaseFunctions();

            LuaUIBridge.DisposeTable(ref _table);
        }

        /// <summary>释放全部函数引用。</summary>
        private void ReleaseFunctions()
        {
            LuaUIBridge.DisposeLuaFunction(ref _onInit);
            LuaUIBridge.DisposeLuaFunction(ref _onStatus);
            LuaUIBridge.DisposeLuaFunction(ref _onStatusChanged);
            LuaUIBridge.DisposeLuaFunction(ref _onUpdate);
            LuaUIBridge.DisposeLuaFunction(ref _onShutdown);
            LuaUIBridge.DisposeLuaFunction(ref _onShutdownBase);
        }

        /// <summary>从 Lua 表取函数；不存在或类型不对时返回 null。</summary>
        private static LuaFunction GetFunction(LuaTable table, string name)
        {
            try
            {
                return table.Get<LuaFunction>(name);
            }
            catch (Exception exception)
            {
                Log.Warning("Lua UI 控制器字段不是函数：" + name);
                Log.Error(exception);
                return null;
            }
        }
    }

    /// <summary>
    /// Lua 模型适配器，位于 XLua 层。常驻保存模型表，第一次创建时执行 <c>OnInit</c>，
    /// 视图状态由控制器转发，桥关闭时执行 <c>OnShutdown</c>。
    /// <para>线程：只在 Unity 主线程调用。</para>
    /// </summary>
    internal sealed class LuaUIModelAdapter : IUILuaModel
    {
        /// <summary>Lua 模型表。</summary>
        private LuaTable _table;

        /// <summary>初始化函数。</summary>
        private LuaFunction _onInit;

        /// <summary>基础状态函数，负责清事件后再调用用户覆盖。</summary>
        private LuaFunction _onStatus;

        /// <summary>用户覆盖的状态回调。</summary>
        private LuaFunction _onStatusChanged;

        /// <summary>关闭函数，基础函数缺失时退回它。</summary>
        private LuaFunction _onShutdown;

        /// <summary>基础关闭函数，负责先清事件再调用用户覆盖。</summary>
        private LuaFunction _onShutdownBase;

        /// <summary>是否已经初始化。</summary>
        private bool _isInitialized;

        /// <summary>是否已经关闭。</summary>
        private bool _isShutdown;

        /// <summary>创建适配器并缓存函数。</summary>
        /// <param name="table">Lua 模型表，不得为 null，本类型取得表句柄所有权。</param>
        public LuaUIModelAdapter(LuaTable table)
        {
            _table = table;
            _onInit = GetFunction(table, "OnInit");
            _onStatus = GetFunction(table, "_OnStatus");
            _onStatusChanged = GetFunction(table, "OnViewStatusChanged");
            _onShutdown = GetFunction(table, "OnShutdown");
            _onShutdownBase = GetFunction(table, "_OnShutdown");
        }

        /// <summary>Lua 模型表。</summary>
        public object Handle
        {
            get { return _table; }
        }

        /// <summary>执行 <c>OnInit</c>。只在第一次创建时调用一次。</summary>
        public void Initialize()
        {
            if (_isShutdown || _isInitialized)
            {
                return;
            }

            _isInitialized = true;
            LuaUIInvoke.CallSelf(_onInit, _table);
        }

        /// <summary>把视图状态通知给 Lua。</summary>
        /// <param name="status">新状态。</param>
        public void SetStatus(UIViewStatus status)
        {
            if (_isShutdown)
            {
                return;
            }

            int value = (int)status;
            if (_onStatus != null)
            {
                LuaUIInvoke.CallSelf(_onStatus, _table, value);
            }
            else
            {
                LuaUIInvoke.CallSelf(_onStatusChanged, _table, value);
            }
        }

        /// <summary>执行 <c>OnShutdown</c> 并释放全部 Lua 引用。重复调用是空操作。</summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            LuaUIInvoke.CallSelf(_onShutdownBase ?? _onShutdown, _table);
            _isShutdown = true;
            ReleaseFunctions();

            LuaUIBridge.DisposeTable(ref _table);
        }

        /// <summary>释放全部函数引用。</summary>
        private void ReleaseFunctions()
        {
            LuaUIBridge.DisposeLuaFunction(ref _onInit);
            LuaUIBridge.DisposeLuaFunction(ref _onStatus);
            LuaUIBridge.DisposeLuaFunction(ref _onStatusChanged);
            LuaUIBridge.DisposeLuaFunction(ref _onShutdown);
            LuaUIBridge.DisposeLuaFunction(ref _onShutdownBase);
        }

        /// <summary>从 Lua 表取函数；不存在或类型不对时返回 null。</summary>
        private static LuaFunction GetFunction(LuaTable table, string name)
        {
            try
            {
                return table.Get<LuaFunction>(name);
            }
            catch (Exception exception)
            {
                Log.Warning("Lua UI 模型字段不是函数：" + name);
                Log.Error(exception);
                return null;
            }
        }
    }
}
