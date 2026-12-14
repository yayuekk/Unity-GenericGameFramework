using System;
using UnityEngine;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// 一条 <see cref="LuaBehaviour"/> 键值绑定，位于 Unity 层。由检视面板写入并随组件或预制体序列化；
    /// 创建 Lua 实例时由 XLua 桥读一次，写进传给 Lua 的绑定表，之后本对象不再被 Lua 持有。
    /// <para>
    /// 职责：保存键、分类和该分类对应的一个值。对象分类存一个 <see cref="UnityEngine.Object" /> 引用，
    /// 值分类各存一个强类型字段；同一时刻只有分类对应的那个字段有效，其余字段保留但不读取。
    /// 不负责加载资源，也不决定对象的释放：引用的对象归 Unity 资产或场景管理。
    /// </para>
    /// <para>
    /// 寿命与分配：随组件和预制体保存，属于启动期或实例化期长生命；创建实例时只读字段，
    /// 不复制、不装箱、不分配。字符串和曲线是为本条目创建的对象，随组件一起释放。
    /// </para>
    /// <para>线程：只在 Unity 主线程读写，没有锁。</para>
    /// </summary>
    [Serializable]
    public sealed class LuaBehaviourBinding
    {
        /// <summary>键，Lua 侧用同一个字符串取值。空键在创建 Lua 实例时跳过。</summary>
        [SerializeField]
        private string _key = string.Empty;

        /// <summary>值分类，决定检视面板控件、拖入过滤和写进 Lua 表的类型。</summary>
        [SerializeField]
        private LuaBehaviourBindingCategory _category;

        /// <summary>
        /// 对象分类的值；其他分类不使用。对象被销毁后按 Unity 的假 null 规则读到 null。
        /// 组件分类在检视面板里还没选定组件时，这里会暂时是一个 GameObject，由编辑器提示「组件待选择」。
        /// </summary>
        [SerializeField]
        private UnityEngine.Object _objectValue;

        /// <summary><see cref="LuaBehaviourBindingCategory.Int" /> 分类的值。</summary>
        [SerializeField]
        private int _intValue;

        /// <summary><see cref="LuaBehaviourBindingCategory.Float" /> 分类的值。</summary>
        [SerializeField]
        private float _floatValue;

        /// <summary><see cref="LuaBehaviourBindingCategory.Bool" /> 分类的值。</summary>
        [SerializeField]
        private bool _boolValue;

        /// <summary><see cref="LuaBehaviourBindingCategory.String" /> 分类的值；空字符串是有效值。</summary>
        [SerializeField]
        private string _stringValue = string.Empty;

        /// <summary><see cref="LuaBehaviourBindingCategory.Color" /> 分类的值。</summary>
        [SerializeField]
        private Color _colorValue;

        /// <summary><see cref="LuaBehaviourBindingCategory.Vector2" /> 分类的值。</summary>
        [SerializeField]
        private Vector2 _vector2Value;

        /// <summary><see cref="LuaBehaviourBindingCategory.Vector3" /> 分类的值。</summary>
        [SerializeField]
        private Vector3 _vector3Value;

        /// <summary><see cref="LuaBehaviourBindingCategory.Vector4" /> 分类的值。</summary>
        [SerializeField]
        private Vector4 _vector4Value;

        /// <summary><see cref="LuaBehaviourBindingCategory.Quaternion" /> 分类的值；默认单位旋转。</summary>
        [SerializeField]
        private Quaternion _quaternionValue = Quaternion.identity;

        /// <summary><see cref="LuaBehaviourBindingCategory.Curve" /> 分类的值；为 null 时创建实例会跳过这一条。</summary>
        [SerializeField]
        private AnimationCurve _curveValue;

        /// <summary><see cref="LuaBehaviourBindingCategory.Rect" /> 分类的值。</summary>
        [SerializeField]
        private Rect _rectValue;

        /// <summary>给 Unity 反序列化和检视面板使用的无参构造函数。</summary>
        public LuaBehaviourBinding()
        {
        }

        /// <summary>
        /// 创建一条对象绑定，供编辑器工具或运行期代码使用；本类型只保存引用，不接管对象所有权。
        /// </summary>
        /// <param name="key">Lua 侧取值用的键，可为 null 或空；为空时创建实例会跳过这一条。</param>
        /// <param name="value">拖入的 Unity 对象，可为 null；为 null 时创建实例会跳过这一条。</param>
        /// <param name="category">对象分类，决定检视面板分组和拖入过滤。</param>
        public LuaBehaviourBinding(string key, UnityEngine.Object value, LuaBehaviourBindingCategory category)
        {
            _key = key ?? string.Empty;
            _objectValue = value;
            _category = category;
        }

        /// <summary>Lua 侧取值用的键；空字符串表示这条绑定无效。由检视面板写入，随组件序列化。</summary>
        public string Key
        {
            get { return _key; }
        }

        /// <summary>值分类，决定创建实例时写进 Lua 表的类型和值。</summary>
        public LuaBehaviourBindingCategory Category
        {
            get { return _category; }
        }

        /// <summary>对象分类的值；其他分类返回 null。引用归资产或场景所有，本类型不释放。</summary>
        public UnityEngine.Object ObjectValue
        {
            get { return _objectValue; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Int" /> 分类的值；其他分类返回 0。</summary>
        public int IntValue
        {
            get { return _intValue; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Float" /> 分类的值；其他分类返回 0。</summary>
        public float FloatValue
        {
            get { return _floatValue; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Bool" /> 分类的值；其他分类返回 false。</summary>
        public bool BoolValue
        {
            get { return _boolValue; }
        }

        /// <summary>
        /// <see cref="LuaBehaviourBindingCategory.String" /> 分类的值；其他分类返回空字符串，
        /// 从不返回 null，Lua 侧拿到的一定是 string。
        /// </summary>
        public string StringValue
        {
            get { return _stringValue ?? string.Empty; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Color" /> 分类的值；其他分类返回默认颜色。</summary>
        public Color ColorValue
        {
            get { return _colorValue; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Vector2" /> 分类的值；其他分类返回零向量。</summary>
        public Vector2 Vector2Value
        {
            get { return _vector2Value; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Vector3" /> 分类的值；其他分类返回零向量。</summary>
        public Vector3 Vector3Value
        {
            get { return _vector3Value; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Vector4" /> 分类的值；其他分类返回零向量。</summary>
        public Vector4 Vector4Value
        {
            get { return _vector4Value; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Quaternion" /> 分类的值；其他分类返回单位旋转。</summary>
        public Quaternion QuaternionValue
        {
            get { return _quaternionValue; }
        }

        /// <summary>
        /// <see cref="LuaBehaviourBindingCategory.Curve" /> 分类的值；为 null 表示这一条无效，
        /// 创建实例时跳过。曲线归本条目所有，随组件一起释放。
        /// </summary>
        public AnimationCurve CurveValue
        {
            get { return _curveValue; }
        }

        /// <summary><see cref="LuaBehaviourBindingCategory.Rect" /> 分类的值；其他分类返回零矩形。</summary>
        public Rect RectValue
        {
            get { return _rectValue; }
        }
    }
}
