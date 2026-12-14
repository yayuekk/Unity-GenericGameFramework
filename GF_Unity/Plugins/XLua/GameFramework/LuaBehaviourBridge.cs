using System;
using GameFramework.Logging;
using GameFramework.Unity.Lua;
using UnityEngine;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 行为的安装入口，位于 XLua 层（编译进 <c>XLua</c> 程序集）。Lua 启动流程在虚拟机可用后调用
    /// <see cref="Install" />，把桥装进 Unity 层的 <see cref="LuaBehaviourService" />；关闭时调用
    /// <see cref="Uninstall" />。业务代码不调用本类型，也不直接保存桥引用。
    /// <para>
    /// 职责：桥的创建、装入和卸载。不创建虚拟机，不创建 GameObject，也不驱动每拍。
    /// </para>
    /// <para>
    /// 寿命与分配：桥在第一次安装时创建一个，属于启动期长生命；安装和卸载属于冷路径，允许分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public static class LuaBehaviourBinder
    {
        /// <summary>当前创建的桥；null 表示还没安装或已经卸载。本类型负责调用它的 <c>Shutdown</c>。</summary>
        private static LuaBehaviourBridgeImpl _bridge;

        /// <summary>
        /// 创建并装入 Lua 行为桥。只在 <c>LuaBridge</c> 已经打开且虚拟机可用时生效；重复调用是空操作，
        /// 已经装入另一个桥时由 <see cref="LuaBehaviourService" /> 抛出异常，由启动流程统一回滚。
        /// </summary>
        public static void Install()
        {
            if (!LuaBridge.IsAlive || LuaBridge.Environment == null)
            {
                return;
            }

            LuaBehaviourBridgeImpl bridge = _bridge;
            if (bridge == null)
            {
                bridge = new LuaBehaviourBridgeImpl();
            }

            LuaBehaviourService.Install(bridge);
            _bridge = bridge;
        }

        /// <summary>
        /// 卸下桥并标记关闭。必须先于 <c>LuaBridge.Close</c> 调用，保证组件销毁时还能释放 Lua 表；
        /// 重复调用是空操作。
        /// </summary>
        public static void Uninstall()
        {
            LuaBehaviourBridgeImpl bridge = _bridge;
            _bridge = null;

            if (LuaBehaviourService.IsInitialized)
            {
                LuaBehaviourService.Uninstall();
            }

            if (bridge != null)
            {
                bridge.Shutdown();
            }
        }
    }

    /// <summary>
    /// Lua 行为桥的实现，位于 XLua 层。加载脚本、把组件绑定快照成 Lua 表，并调用类表的 <c>new</c>
    /// 创建实例；创建失败只写日志并返回 null，不向 Unity 抛异常。
    /// <para>
    /// 寿命与分配：Lua 启动后创建一次，装入 <see cref="LuaBehaviourService" />，Lua 关闭时标记失效。
    /// 每次创建实例会分配一张绑定表和少量 Lua 引用，属于冷路径；本类不缓存实例。
    /// </para>
    /// <para>线程：只在 Unity 主线程调用，没有锁。</para>
    /// </summary>
    internal sealed class LuaBehaviourBridgeImpl : ILuaBehaviourBridge
    {
        /// <summary>桥是否已经关闭。关闭后 <see cref="IsAvailable" /> 为 false，创建一律失败。</summary>
        private bool _isShutdown;

        /// <summary>虚拟机是否可用。Lua 关闭或桥关闭后为 false。</summary>
        public bool IsAvailable
        {
            get { return !_isShutdown && LuaBridge.IsAlive && LuaBridge.Environment != null; }
        }

        /// <summary>
        /// 加载 Lua 类并创建实例。脚本名同时是类名：<c>require</c> 成功后先核对类表声明的
        /// <c>__name</c> 与脚本名是否一致，不一致按失败处理并给出改名建议。
        /// 绑定从 <paramref name="host" /> 读一次，写入新建的 Lua 表；同一键有多条时从后往前写，
        /// 让列表里最靠前的一条胜出。
        /// </summary>
        /// <param name="host">C# 组件，不得为 null；Lua 侧通过 <c>self.host</c> 拿到它。</param>
        /// <param name="scriptName">Lua 脚本名（= 类名），不得为空。</param>
        /// <param name="error">成功时为 null，失败时写入原因；调用方持有返回的字符串。</param>
        /// <returns>创建成功的实例端口；失败返回 null。</returns>
        public ILuaBehaviourView Create(LuaBehaviour host, string scriptName, out string error)
        {
            error = null;
            if (host == null)
            {
                error = "LuaBehaviour 宿主为空。";
                return null;
            }

            if (string.IsNullOrEmpty(scriptName))
            {
                error = "Lua 脚本名为空。";
                return null;
            }

            if (!IsAvailable)
            {
                error = "Lua 虚拟机不可用。";
                return null;
            }

            LuaTable classTable = null;
            LuaFunction constructor = null;
            LuaFunction require = null;
            LuaTable bindingsTable = null;
            LuaTable instance = null;
            try
            {
                LuaEnv environment = LuaBridge.Environment;
                require = environment.Global.Get<LuaFunction>("require");
                if (require == null)
                {
                    error = "Lua 全局缺少 require。";
                    return null;
                }

                object[] requireResult = require.Call(scriptName);
                if (requireResult == null || requireResult.Length == 0 || !(requireResult[0] is LuaTable required))
                {
                    error = "模块没有返回类表：" + scriptName;
                    return null;
                }

                classTable = required;

                string declaredName = classTable.Get<string>("__name");
                string expectedName = LuaScriptPath.GetScriptName(scriptName);
                if (!string.IsNullOrEmpty(declaredName)
                    && !string.IsNullOrEmpty(expectedName)
                    && !string.Equals(declaredName, expectedName, StringComparison.Ordinal))
                {
                    error = "脚本名与类名不一致：脚本 " + expectedName + " 声明的类是 " + declaredName
                        + "。LuaBehaviour 要求脚本名与类名一致，请把文件改名或改 class(...) 的第一个参数。";
                    return null;
                }

                constructor = classTable.Get<LuaFunction>("new");
                if (constructor == null)
                {
                    error = "Lua 模块没有 new：" + scriptName;
                    return null;
                }

                bindingsTable = environment.NewTable();
                FillBindings(host, bindingsTable);

                object[] callResult = constructor.Call(host, bindingsTable);
                if (callResult == null || callResult.Length == 0 || !(callResult[0] is LuaTable created))
                {
                    error = "Lua 模块 new 没有返回实例表：" + scriptName;
                    return null;
                }

                instance = created;
                LuaBehaviourAdapter adapter = new LuaBehaviourAdapter(instance, bindingsTable);

                // 所有权已经转给适配器，finally 不再释放这两张表。
                instance = null;
                bindingsTable = null;
                return adapter;
            }
            catch (Exception exception)
            {
                // 失败原因只在这里组装，由 LuaBehaviour 写一条日志；这里再写会重复刷屏，
                // 而且控制台折叠后只剩脚本名，看不到真正原因。
                error = BuildFailureMessage(scriptName, exception);

                // Lua 抛错的消息里已经带 Lua 调用栈，再打 C# 栈只是噪声；只有 C# 侧异常才补一条栈。
                if (!(exception is LuaException))
                {
                    Log.Error(exception);
                }

                return null;
            }
            finally
            {
                ReleaseFunction(ref require);
                ReleaseFunction(ref constructor);
                ReleaseTable(ref classTable);
                ReleaseTable(ref instance);
                ReleaseTable(ref bindingsTable);
            }
        }

        /// <summary>
        /// 把创建失败的原因整理成一条可读消息，供 <see cref="Create" /> 的调用方写一次日志。
        /// 脚本找不到时提示「只填脚本名，且与类名一致」；填了目录、点号或 <c>.lua</c> 时指出写法错误。
        /// 只在创建失败的冷路径调用，允许分配。
        /// </summary>
        /// <param name="scriptName">检视面板里填的脚本名，不得为 null。</param>
        /// <param name="exception">捕获到的异常，可为 null。</param>
        /// <returns>失败原因文本；带有诊断提示时用句号拼接。</returns>
        private static string BuildFailureMessage(string scriptName, Exception exception)
        {
            string reason = exception == null || string.IsNullOrEmpty(exception.Message)
                ? "Lua 没有返回错误消息"
                : exception.Message;

            string hint = null;
            if (reason.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hint = "这里只填脚本名（= 类名）且不带扩展名，例如 Rotator 对应 Rotator.lua；"
                    + "脚本要先登记进 Addressables 或放在脚本目录里；当前填的是 " + scriptName;
            }
            else if (scriptName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                || scriptName.IndexOf('/') >= 0
                || scriptName.IndexOf('\\') >= 0
                || scriptName.IndexOf('.') >= 0)
            {
                hint = "这里只填脚本名（= 类名），不要写目录、点号或 .lua 后缀，例如 Rotator；当前填的是 "
                    + scriptName;
            }

            return hint == null ? reason : reason + "。" + hint;
        }

        /// <summary>标记桥关闭。之后不再创建实例；已经创建的实例由各自组件在销毁时释放。</summary>
        public void Shutdown()
        {
            _isShutdown = true;
        }

        /// <summary>
        /// 把组件上的键值绑定写进 Lua 表。从后往前遍历，让同一键的第一条覆盖后面的条目；
        /// 空键、空对象和空曲线直接跳过。对象分类写引用，值分类按强类型字段写，数字和布尔不装箱。
        /// 只在创建实例时调用，属于冷路径。
        /// </summary>
        /// <param name="host">C# 组件，不得为 null。</param>
        /// <param name="bindingsTable">目标 Lua 表，不得为 null；由调用方持有并负责释放。</param>
        private static void FillBindings(LuaBehaviour host, LuaTable bindingsTable)
        {
            for (int i = host.BindingCount - 1; i >= 0; i--)
            {
                LuaBehaviourBinding binding = host.GetBindingEntry(i);
                if (binding == null || string.IsNullOrEmpty(binding.Key))
                {
                    continue;
                }

                switch (binding.Category)
                {
                    case LuaBehaviourBindingCategory.Int:
                        bindingsTable.Set(binding.Key, binding.IntValue);
                        break;
                    case LuaBehaviourBindingCategory.Float:
                        bindingsTable.Set(binding.Key, binding.FloatValue);
                        break;
                    case LuaBehaviourBindingCategory.Bool:
                        bindingsTable.Set(binding.Key, binding.BoolValue);
                        break;
                    case LuaBehaviourBindingCategory.String:
                        bindingsTable.Set(binding.Key, binding.StringValue);
                        break;
                    case LuaBehaviourBindingCategory.Color:
                        bindingsTable.Set(binding.Key, binding.ColorValue);
                        break;
                    case LuaBehaviourBindingCategory.Vector2:
                        bindingsTable.Set(binding.Key, binding.Vector2Value);
                        break;
                    case LuaBehaviourBindingCategory.Vector3:
                        bindingsTable.Set(binding.Key, binding.Vector3Value);
                        break;
                    case LuaBehaviourBindingCategory.Vector4:
                        bindingsTable.Set(binding.Key, binding.Vector4Value);
                        break;
                    case LuaBehaviourBindingCategory.Quaternion:
                        bindingsTable.Set(binding.Key, binding.QuaternionValue);
                        break;
                    case LuaBehaviourBindingCategory.Rect:
                        bindingsTable.Set(binding.Key, binding.RectValue);
                        break;
                    case LuaBehaviourBindingCategory.Curve:
                        AnimationCurve curve = binding.CurveValue;
                        if (curve != null)
                        {
                            bindingsTable.Set(binding.Key, curve);
                        }

                        break;
                    default:
                        UnityEngine.Object value = binding.ObjectValue;
                        if (value != null)
                        {
                            bindingsTable.Set(binding.Key, value);
                        }

                        break;
                }
            }
        }

        /// <summary>释放一个 Lua 函数引用；null 安全。虚拟机已经关闭时只清字段，不触碰失效的 Lua 状态。</summary>
        /// <param name="function">函数字段，调用后为 null。</param>
        internal static void ReleaseFunction(ref LuaFunction function)
        {
            LuaBridge.Release(ref function);
        }

        /// <summary>
        /// 安全释放一张 Lua 表引用。虚拟机已经关闭时只清字段，不调用 xLua；
        /// 调用返回后字段为 null，调用方不得再使用这张表。
        /// </summary>
        /// <param name="table">表字段，调用后为 null。</param>
        internal static void ReleaseTable(ref LuaTable table)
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
                Log.Error("释放 LuaBehaviour 表失败：");
                Log.Error(exception);
            }
        }
    }

    /// <summary>
    /// Lua 生命周期调用的统一入口，位于 XLua 层。所有调用先检查虚拟机存活，使用 xLua 的
    /// <c>Action</c> 系列零分配入口，异常写日志后丢弃，不向 Unity 抛出。
    /// <para>线程：只在 Unity 主线程调用。</para>
    /// </summary>
    internal static class LuaBehaviourInvoke
    {
        /// <summary>调用无参数方法，第一个参数是 Lua 表自身。</summary>
        /// <param name="function">Lua 函数，可为 null；为 null 时是空操作。</param>
        /// <param name="self">Lua 实例表，可为 null；为 null 时仍会传入。</param>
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
                Log.Error("LuaBehaviour 回调失败：");
                Log.Error(exception);
            }
        }

        /// <summary>调用带一个参数的方法，第一个参数是 Lua 表自身。</summary>
        /// <typeparam name="T">第二个参数类型。</typeparam>
        /// <param name="function">Lua 函数，可为 null；为 null 时是空操作。</param>
        /// <param name="self">Lua 实例表，可为 null；为 null 时仍会传入。</param>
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
                Log.Error("LuaBehaviour 回调失败：");
                Log.Error(exception);
            }
        }
    }

    /// <summary>
    /// Lua 行为实例适配器，位于 XLua 层。缓存 <c>Awake</c>、<c>OnEnable</c>、<c>Start</c>、<c>Update</c>、
    /// <c>LateUpdate</c>、<c>FixedUpdate</c>、<c>OnDisable</c>、<c>OnDestroy</c> 八个函数，
    /// 按 <see cref="LuaBehaviour" /> 的生命周期调用。
    /// <para>
    /// 寿命：每次成功创建 Lua 实例时创建一个，组件销毁时 <see cref="Unload" /> 释放全部 Lua 引用和两张表
    /// （实例表、绑定表）。释放顺序为先执行 Lua <c>OnDestroy</c>，再释放函数和表。
    /// </para>
    /// <para>线程：只在 Unity 主线程调用，没有锁。</para>
    /// </summary>
    internal sealed class LuaBehaviourAdapter : ILuaBehaviourView
    {
        /// <summary>Lua 实例表。创建时取得所有权，<see cref="Unload" /> 时释放。</summary>
        private LuaTable _table;

        /// <summary>传给 Lua <c>init</c> 的绑定表。实例表会持有它，本适配器同时持有一个引用用于释放。</summary>
        private LuaTable _bindingsTable;

        /// <summary>初始化函数。</summary>
        private LuaFunction _awake;

        /// <summary>启用函数。</summary>
        private LuaFunction _onEnable;

        /// <summary>第一次启动函数。</summary>
        private LuaFunction _start;

        /// <summary>每拍更新函数。</summary>
        private LuaFunction _update;

        /// <summary>每拍晚更新函数。</summary>
        private LuaFunction _lateUpdate;

        /// <summary>固定步长更新函数。</summary>
        private LuaFunction _fixedUpdate;

        /// <summary>停用函数。</summary>
        private LuaFunction _onDisable;

        /// <summary>销毁函数。</summary>
        private LuaFunction _onDestroy;

        /// <summary>是否已经卸载。卸载后所有回调和重复卸载都直接返回。</summary>
        private bool _isUnloaded;

        /// <summary>
        /// 创建适配器并缓存生命周期函数。构造函数取得两张表的所有权；
        /// 调用方在成功后不得再释放它们。
        /// </summary>
        /// <param name="table">Lua 实例表，不得为 null。</param>
        /// <param name="bindingsTable">传给 Lua 的绑定表，不得为 null。</param>
        public LuaBehaviourAdapter(LuaTable table, LuaTable bindingsTable)
        {
            _table = table;
            _bindingsTable = bindingsTable;
            _awake = GetFunction(table, "Awake");
            _onEnable = GetFunction(table, "OnEnable");
            _start = GetFunction(table, "Start");
            _update = GetFunction(table, "Update");
            _lateUpdate = GetFunction(table, "LateUpdate");
            _fixedUpdate = GetFunction(table, "FixedUpdate");
            _onDisable = GetFunction(table, "OnDisable");
            _onDestroy = GetFunction(table, "OnDestroy");
        }

        /// <summary>Lua 实例表，供诊断和 Lua 侧比较引用；<see cref="Unload" /> 之后失效。</summary>
        public object Handle
        {
            get { return _table; }
        }

        /// <summary>执行 Lua <c>Awake</c>；Lua 没有定义时是空操作。</summary>
        public void Awake()
        {
            if (!_isUnloaded)
            {
                LuaBehaviourInvoke.CallSelf(_awake, _table);
            }
        }

        /// <summary>执行 Lua <c>OnEnable</c>；Lua 没有定义时是空操作。</summary>
        public void OnEnable()
        {
            if (!_isUnloaded)
            {
                LuaBehaviourInvoke.CallSelf(_onEnable, _table);
            }
        }

        /// <summary>执行 Lua <c>Start</c>；Lua 没有定义时是空操作。</summary>
        public void Start()
        {
            if (!_isUnloaded)
            {
                LuaBehaviourInvoke.CallSelf(_start, _table);
            }
        }

        /// <summary>执行 Lua <c>Update(deltaSeconds)</c>；每拍调用，不分配。</summary>
        /// <param name="deltaSeconds">本拍秒数，非负。</param>
        public void Update(float deltaSeconds)
        {
            if (!_isUnloaded)
            {
                LuaBehaviourInvoke.CallSelf(_update, _table, deltaSeconds);
            }
        }

        /// <summary>执行 Lua <c>LateUpdate()</c>；每拍调用，不分配。</summary>
        public void LateUpdate()
        {
            if (!_isUnloaded)
            {
                LuaBehaviourInvoke.CallSelf(_lateUpdate, _table);
            }
        }

        /// <summary>执行 Lua <c>FixedUpdate(fixedDeltaSeconds)</c>；固定步长调用，不分配。</summary>
        /// <param name="fixedDeltaSeconds">固定步长秒数，非负。</param>
        public void FixedUpdate(float fixedDeltaSeconds)
        {
            if (!_isUnloaded)
            {
                LuaBehaviourInvoke.CallSelf(_fixedUpdate, _table, fixedDeltaSeconds);
            }
        }

        /// <summary>执行 Lua <c>OnDisable</c>；Lua 没有定义时是空操作。</summary>
        public void OnDisable()
        {
            if (!_isUnloaded)
            {
                LuaBehaviourInvoke.CallSelf(_onDisable, _table);
            }
        }

        /// <summary>
        /// 执行 Lua <c>OnDestroy</c>，然后释放八个函数引用、绑定表和实例表。重复调用是空操作；
        /// 调用后本适配器不得再使用。
        /// </summary>
        public void Unload()
        {
            if (_isUnloaded)
            {
                return;
            }

            LuaBehaviourInvoke.CallSelf(_onDestroy, _table);
            _isUnloaded = true;
            ReleaseFunctions();

            LuaBehaviourBridgeImpl.ReleaseTable(ref _bindingsTable);
            LuaBehaviourBridgeImpl.ReleaseTable(ref _table);
        }

        /// <summary>释放八个生命周期函数引用；null 安全，虚拟机关闭后只清字段。</summary>
        private void ReleaseFunctions()
        {
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _awake);
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _onEnable);
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _start);
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _update);
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _lateUpdate);
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _fixedUpdate);
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _onDisable);
            LuaBehaviourBridgeImpl.ReleaseFunction(ref _onDestroy);
        }

        /// <summary>从 Lua 实例表取函数；字段不存在或类型不对时返回 null 并写 Warning。</summary>
        /// <param name="table">Lua 实例表，不得为 null。</param>
        /// <param name="name">函数字段名。</param>
        /// <returns>函数引用或 null；返回非 null 时由适配器负责释放。</returns>
        private static LuaFunction GetFunction(LuaTable table, string name)
        {
            try
            {
                return table.Get<LuaFunction>(name);
            }
            catch (Exception exception)
            {
                Log.Warning("LuaBehaviour 字段不是函数：" + name);
                Log.Error(exception);
                return null;
            }
        }
    }
}
