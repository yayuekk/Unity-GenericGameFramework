namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// <see cref="LuaBehaviour"/> 绑定项的值分类，位于 Unity 层。分类同时决定三件事：检视面板把条目放在哪一组、
    /// 拖入或填写时用什么控件、创建 Lua 实例时写进绑定表的值的类型。
    /// <para>
    /// 前五个是对象分类，统一保存一个 <see cref="UnityEngine.Object" /> 引用，彼此只在编辑器过滤上不同；
    /// 其余是值分类，各自保存一个强类型字段，运行期按字段原样写进 Lua 表，不做装箱。
    /// </para>
    /// <para>
    /// 分类随组件序列化进预制体或场景，属于启动期或实例化期的长生命数据。新增分类需要同时补
    /// <see cref="LuaBehaviourBinding"/> 的字段、XLua 桥的写入分支和检视面板的控件；旧数据里出现未知分类时
    /// 按对象引用处理，值为空则跳过这一条。
    /// </para>
    /// <para>线程：只在 Unity 主线程读写，没有锁。</para>
    /// </summary>
    public enum LuaBehaviourBindingCategory
    {
        /// <summary>场景对象或预制体，检视面板只接受 <see cref="UnityEngine.GameObject" />。</summary>
        GameObject = 0,

        /// <summary>
        /// 任意组件，检视面板接受组件或 GameObject。拖入 GameObject 时绑定值先保持 GameObject，
        /// 由检视面板右侧的下拉框列出该对象身上的全部组件让用户选，选定后写入组件本身；
        /// 选中前这条绑定按 GameObject 传给 Lua，检视面板底部会提示「组件待选择」。
        /// </summary>
        Component = 1,

        /// <summary>ScriptableObject 资源，检视面板只接受 <see cref="UnityEngine.ScriptableObject" />。</summary>
        ScriptableObject = 2,

        /// <summary>普通资源，例如贴图、材质、音频、动画和字体；检视面板接受任意对象。</summary>
        Asset = 3,

        /// <summary>不做类型过滤，任意 <see cref="UnityEngine.Object" /> 都能拖入。</summary>
        Any = 4,

        /// <summary>32 位整数，Lua 侧拿到 number。</summary>
        Int = 5,

        /// <summary>单精度浮点数，Lua 侧拿到 number。</summary>
        Float = 6,

        /// <summary>布尔值，Lua 侧拿到 boolean。</summary>
        Bool = 7,

        /// <summary>字符串，Lua 侧拿到 string；空字符串是有效值。</summary>
        String = 8,

        /// <summary>颜色，Lua 侧拿到 userdata，字段 r / g / b / a 可读，可直接传给 Unity 接口。</summary>
        Color = 9,

        /// <summary>二维向量，Lua 侧拿到 userdata，字段 x / y 可读。</summary>
        Vector2 = 10,

        /// <summary>三维向量，Lua 侧拿到 userdata，字段 x / y / z 可读。</summary>
        Vector3 = 11,

        /// <summary>四维向量，Lua 侧拿到 userdata，字段 x / y / z / w 可读。</summary>
        Vector4 = 12,

        /// <summary>旋转，检视面板按 x / y / z / w 填写；Lua 侧拿到 userdata。</summary>
        Quaternion = 13,

        /// <summary>动画曲线，Lua 侧拿到 userdata，可以调用 <c>Evaluate(time)</c>。</summary>
        Curve = 14,

        /// <summary>矩形，Lua 侧拿到 userdata，字段 x / y / width / height 可读。</summary>
        Rect = 15,
    }
}
