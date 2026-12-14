using System;
using System.Collections.Generic;
using GameFramework.Logging;
using UnityEngine;
using UnityEngine.Serialization;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// 把 GameObject 上的 MonoBehaviour 生命周期和检视面板键值绑定交给一个 Lua 类，位于 Unity 层。
    /// 组件挂到普通节点或预制体上，填好 Lua 脚本名；对象实例化后组件创建对应的 Lua 实例，
    /// 并像 <c>MonoBehaviour</c> 一样推进 <c>Awake</c> / <c>OnEnable</c> / <c>Start</c> / <c>Update</c> /
    /// <c>LateUpdate</c> / <c>FixedUpdate</c> / <c>OnDisable</c> / <c>OnDestroy</c>。
    /// <para>
    /// 职责：读取绑定、创建 Lua 实例、转发生命周期、销毁时释放 Lua 引用。不加载资源和预制体，
    /// 不决定 Lua 业务逻辑，也不管理场景层级；由 Unity 通过 <c>AddComponent</c> 或预制体创建和销毁。
    /// </para>
    /// <para>
    /// 绑定：检视面板按分类添加任意数量的键值。对象分类的值是拖入的 <see cref="UnityEngine.Object" />，
    /// 值分类（<c>Int</c> / <c>Float</c> / <c>Bool</c> / <c>String</c> / <c>Color</c> / <c>Vector2</c> /
    /// <c>Vector3</c> / <c>Vector4</c> / <c>Quaternion</c> / <c>Curve</c> / <c>Rect</c>）在面板上直接填写。
    /// 创建 Lua 实例时把绑定快照成 Lua 表，Lua 基类用 <c>self:Get(key)</c> 取值；之后改 C# 列表不会影响
    /// 已经创建的实例，需要实时查询对象绑定时调用 <see cref="GetBinding" />。
    /// </para>
    /// <para>
    /// 热更：这里只存脚本名（同时是类名），不存文件路径或资源引用。实例化时才 <c>require</c>，
    /// 脚本先按名字在 Addressables 里定位（可被远端目录的内容更新覆盖），取不到再走
    /// <c>persistentDataPath</c> 等文件目录按文件名查找。因此改 Lua 代码不需要重编 C# 或重打预制体，
    /// 脚本名保持不变即可命中热更后的脚本；内容新增的脚本只要类名和这里填的一致就能直接被旧预制体加载。
    /// </para>
    /// <para>
    /// 寿命与分配：绑定列表随组件序列化，属于启动期或实例化期长生命；Lua 实例在第一次成功绑定后
    /// 创建，组件销毁时释放。每次实例化会分配一个 Lua 实例表、一张绑定表和少量回调引用，属于冷路径；
    /// <c>Update</c> / <c>LateUpdate</c> / <c>FixedUpdate</c> 只做一次转发，正常路径零分配。
    /// </para>
    /// <para>
    /// 线程：只在 Unity 主线程回调，没有锁。Lua 服务和桥还没安装时，<c>Awake</c> 只记录状态，
    /// 延迟到 <c>Start</c> 再绑定；<c>Start</c> 仍不可用时写一次 Error，不把异常抛给 PlayerLoop。
    /// </para>
    /// </summary>
    [AddComponentMenu("GameFramework/Lua Behaviour")]
    [DisallowMultipleComponent]
    public sealed class LuaBehaviour : MonoBehaviour
    {
        /// <summary>
        /// Lua 脚本名，同时是类名，例如 <c>Rotator</c>。空字符串表示不绑定 Lua。
        /// 只填名字，不带目录、点号或 <c>.lua</c> 后缀；脚本在哪一层目录由脚本来源按名字查找。
        /// </summary>
        [SerializeField]
        [FormerlySerializedAs("_luaModule")]
        [Tooltip("Lua 脚本名（= 类名），例如 Rotator。只填名字，不要写目录或后缀；留空表示不绑定 Lua。")]
        private string _luaScript = string.Empty;

        /// <summary>
        /// 键值绑定列表。检视面板按分类写入，创建 Lua 实例时从后往前读一次；
        /// 同一键有多条时取列表里最靠前的一条。列表归本组件所有，不传给 Lua 持有。
        /// </summary>
        [SerializeField]
        [Tooltip("Lua 侧用 self:Get(key) 取值的绑定；同一键有多条时取最靠前的一条。")]
        private List<LuaBehaviourBinding> _bindings = new List<LuaBehaviourBinding>(4);

        /// <summary>Lua 实例端口；未绑定、绑定失败或已经销毁时为 null。</summary>
        private ILuaBehaviourView _view;

        /// <summary>是否已经执行过 Lua <c>Awake</c>。延迟绑定时用来补一次，避免重复。</summary>
        private bool _awakeForwarded;

        /// <summary>是否已经执行过 Lua <c>Start</c>。延迟绑定时用来补一次，避免重复。</summary>
        private bool _startForwarded;

        /// <summary>Lua <c>OnEnable</c> 是否已经执行且还没有配对的 <c>OnDisable</c>。</summary>
        private bool _enableForwarded;

        /// <summary>Unity 已经调用过 <c>OnEnable</c>、但当时 Lua 实例还没创建；绑定成功后补一次 <c>OnEnable</c>。</summary>
        private bool _enableBeforeBind;

        /// <summary>Unity 是否已经调用过 <c>Start</c>；延迟绑定时用来决定是否补 <c>Start</c>。</summary>
        private bool _startCalled;

        /// <summary>是否已经尝试过绑定并失败。失败后不再每拍重试，避免日志和 <c>require</c> 风暴。</summary>
        private bool _bindingFailed;

        /// <summary>组件是否已经进入销毁流程，防止 Lua 回调里销毁对象造成重入。</summary>
        private bool _destroyed;

        /// <summary>Lua 脚本名（= 类名）；空字符串表示组件不创建 Lua 实例。业务只读，改动请回检视面板。</summary>
        public string LuaScript
        {
            get { return _luaScript; }
        }

        /// <summary>Lua 实例是否已经创建。绑定失败或脚本名为空时一直为 false。</summary>
        public bool IsBound
        {
            get { return _view != null; }
        }

        /// <summary>绑定条数，供 XLua 桥在创建实例时按索引读取；不分配。</summary>
        public int BindingCount
        {
            get { return _bindings == null ? 0 : _bindings.Count; }
        }

        /// <summary>
        /// Unity 创建组件后调用。Lua 服务已经安装时立即创建 Lua 实例并执行 <c>Awake</c>；
        /// 还没安装时什么也不做，留给 <c>Start</c> 补绑定。
        /// </summary>
        private void Awake()
        {
            TryBind();
        }

        /// <summary>
        /// Unity 启用组件后调用。已经绑定则转发 Lua <c>OnEnable</c>；还没绑定先记下来，
        /// 等 <c>Start</c> 创建实例后补发，保证 Lua 侧看到成对的启用和停用。
        /// </summary>
        private void OnEnable()
        {
            if (_destroyed)
            {
                return;
            }

            if (_view == null)
            {
                _enableBeforeBind = true;
                return;
            }

            ForwardEnable();
        }

        /// <summary>
        /// Unity 第一次调用 <c>Start</c> 时再尝试一次绑定，用于首个场景在 Lua 安装前就完成了
        /// <c>Awake</c> / <c>OnEnable</c> 的对象；绑定成功后补发 <c>Awake</c>、<c>OnEnable</c> 和 <c>Start</c>。
        /// 仍不可用时写一次 Error，之后不再重试。
        /// </summary>
        private void Start()
        {
            if (_destroyed)
            {
                return;
            }

            _startCalled = true;
            if (_view == null && !_bindingFailed)
            {
                TryBind();
            }

            if (_view == null && !_bindingFailed && !string.IsNullOrEmpty(_luaScript))
            {
                _bindingFailed = true;
                Log.Error("LuaBehaviour 未绑定 Lua 脚本：" + _luaScript + "，Lua 服务不可用或桥没有安装。");
            }

            ForwardStart();
        }

        /// <summary>每拍调用，转发 Lua <c>Update(deltaTime)</c>；只在绑定完成且 <c>Start</c> 已经执行后进入。</summary>
        private void Update()
        {
            if (_destroyed || _view == null || !_startForwarded)
            {
                return;
            }

            _view.Update(UnityEngine.Time.deltaTime);
        }

        /// <summary>每拍晚于 <c>Update</c> 调用，转发 Lua <c>LateUpdate()</c>；只做一次方法调用，不分配。</summary>
        private void LateUpdate()
        {
            if (_destroyed || _view == null || !_startForwarded)
            {
                return;
            }

            _view.LateUpdate();
        }

        /// <summary>固定步长调用，转发 Lua <c>FixedUpdate(fixedDeltaTime)</c>；只做一次方法调用，不分配。</summary>
        private void FixedUpdate()
        {
            if (_destroyed || _view == null || !_startForwarded)
            {
                return;
            }

            _view.FixedUpdate(UnityEngine.Time.fixedDeltaTime);
        }

        /// <summary>
        /// Unity 停用组件后调用。转发一次 Lua <c>OnDisable</c>，清掉「启用中」标记；
        /// 还没绑定时只清掉待补发标记，避免对象停用期间创建实例。
        /// </summary>
        private void OnDisable()
        {
            _enableBeforeBind = false;

            if (_destroyed || _view == null || !_enableForwarded)
            {
                return;
            }

            _enableForwarded = false;
            _view.OnDisable();
        }

        /// <summary>
        /// Unity 销毁组件前调用。标记销毁并释放 Lua 实例：先执行 Lua <c>OnDestroy</c>，
        /// 再释放表与函数引用。异常只写 Error，不打断 Unity 的销毁流程。
        /// </summary>
        private void OnDestroy()
        {
            if (_destroyed)
            {
                return;
            }

            _destroyed = true;
            ILuaBehaviourView view = _view;
            _view = null;

            if (view == null)
            {
                return;
            }

            try
            {
                view.Unload();
            }
            catch (Exception exception)
            {
                Log.Error("LuaBehaviour 释放 Lua 实例失败：" + _luaScript);
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 按索引取整条绑定，供 XLua 桥构造 Lua 表。索引越界或条目为空时返回 null，不分配；
        /// 返回的条目只读，调用方不得改它的字段。
        /// </summary>
        /// <param name="index">绑定下标，从 0 开始。</param>
        /// <returns>绑定条目；越界或条目为空时返回 null。</returns>
        public LuaBehaviourBinding GetBindingEntry(int index)
        {
            if (_bindings == null || index < 0 || index >= _bindings.Count)
            {
                return null;
            }

            return _bindings[index];
        }

        /// <summary>
        /// 按键取第一个非空的对象绑定。同一键有多条时取列表里最靠前的一条；键为空时返回 null。
        /// 只匹配对象分类，值分类（数字、字符串、颜色、曲线等）不在这里返回。
        /// </summary>
        /// <param name="key">Lua 侧使用的键，可为 null 或空。</param>
        /// <returns>第一个匹配的 Unity 对象；没有匹配或对象已销毁时返回 null。</returns>
        public UnityEngine.Object GetBinding(string key)
        {
            if (_bindings == null || string.IsNullOrEmpty(key))
            {
                return null;
            }

            for (int i = 0; i < _bindings.Count; i++)
            {
                LuaBehaviourBinding binding = _bindings[i];
                if (binding != null
                    && binding.ObjectValue != null
                    && string.Equals(binding.Key, key, StringComparison.Ordinal))
                {
                    return binding.ObjectValue;
                }
            }

            return null;
        }

        /// <summary>
        /// 按键取全部非空的对象绑定，保持列表顺序。属于冷路径，每次调用分配一个数组；
        /// Lua 侧对应 <c>self:GetAll(key)</c>，不要在 <c>Update</c> 里反复调用。值分类不参与匹配。
        /// </summary>
        /// <param name="key">Lua 侧使用的键，可为 null 或空。</param>
        /// <returns>匹配对象数组；没有匹配时返回空数组，调用方持有返回的数组。</returns>
        public UnityEngine.Object[] GetBindings(string key)
        {
            if (_bindings == null || string.IsNullOrEmpty(key))
            {
                return Array.Empty<UnityEngine.Object>();
            }

            int count = 0;
            for (int i = 0; i < _bindings.Count; i++)
            {
                LuaBehaviourBinding binding = _bindings[i];
                if (binding != null
                    && binding.ObjectValue != null
                    && string.Equals(binding.Key, key, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            if (count == 0)
            {
                return Array.Empty<UnityEngine.Object>();
            }

            UnityEngine.Object[] result = new UnityEngine.Object[count];
            int cursor = 0;
            for (int i = 0; i < _bindings.Count; i++)
            {
                LuaBehaviourBinding binding = _bindings[i];
                if (binding != null
                    && binding.ObjectValue != null
                    && string.Equals(binding.Key, key, StringComparison.Ordinal))
                {
                    result[cursor] = binding.ObjectValue;
                    cursor++;
                }
            }

            return result;
        }

        /// <summary>键上是否存在非空的对象绑定。等价于 <see cref="GetBinding" /> 不为 null，不分配；值分类不算。</summary>
        /// <param name="key">Lua 侧使用的键，可为 null 或空。</param>
        /// <returns>至少有一个匹配的非空对象时返回 true。</returns>
        public bool HasBinding(string key)
        {
            return GetBinding(key) != null;
        }

        /// <summary>
        /// 尝试创建 Lua 实例。桥不可用或虚拟机未就绪时安静返回，留给 <c>Start</c> 再试；
        /// 创建成功后补发已经错过的 <c>Awake</c>、<c>OnEnable</c> 和 <c>Start</c>。
        /// 脚本名首尾空白在绑定前去掉，空白串按未配置处理，不报错。只在绑定的冷路径分配。
        /// </summary>
        private void TryBind()
        {
            if (_destroyed || _view != null)
            {
                return;
            }

            string scriptName = _luaScript == null ? string.Empty : _luaScript.Trim();
            if (scriptName.Length == 0)
            {
                return;
            }

            ILuaBehaviourBridge bridge = LuaBehaviourService.Bridge;
            if (bridge == null || !bridge.IsAvailable)
            {
                return;
            }

            ILuaBehaviourView view = bridge.Create(this, scriptName, out string error);
            if (view == null)
            {
                _bindingFailed = true;
                Log.Error("LuaBehaviour 创建 Lua 实例失败：" + scriptName + "，原因："
                    + (string.IsNullOrEmpty(error) ? "未知" : error));
                return;
            }

            _view = view;
            ForwardAwake();

            if (_destroyed)
            {
                return;
            }

            if (_enableBeforeBind)
            {
                ForwardEnable();
            }

            if (_startCalled)
            {
                ForwardStart();
            }
        }

        /// <summary>转发 Lua <c>Awake</c>，只执行一次；Lua 回调里销毁对象时不再继续。不分配。</summary>
        private void ForwardAwake()
        {
            if (_awakeForwarded || _view == null)
            {
                return;
            }

            _awakeForwarded = true;
            _view.Awake();
        }

        /// <summary>转发 Lua <c>OnEnable</c>，和 <c>OnDisable</c> 成对；未绑定时是空操作。不分配。</summary>
        private void ForwardEnable()
        {
            if (_enableForwarded || _view == null)
            {
                return;
            }

            _enableForwarded = true;
            _enableBeforeBind = false;
            _view.OnEnable();
        }

        /// <summary>转发 Lua <c>Start</c>，只执行一次；未绑定时是空操作。不分配。</summary>
        private void ForwardStart()
        {
            if (_startForwarded || _view == null)
            {
                return;
            }

            _startForwarded = true;
            _view.Start();
        }
    }
}
