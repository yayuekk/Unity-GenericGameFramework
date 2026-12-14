namespace GameFramework.Event
{
    /// <summary>
    /// 事件参数槽的类型标记，位于 Core。由 <see cref="EventArg"/> 在创建时写入，读取时用来校验取值方式。
    /// 值类型，不装箱；默认值 <see cref="None"/> 表示槽位没有内容。
    /// </summary>
    public enum EventArgType : byte
    {
        /// <summary>空槽，没有值。默认 <see cref="EventArg"/> 的类型。</summary>
        None = 0,

        /// <summary>布尔值，存在参数槽的低位。</summary>
        Bool = 1,

        /// <summary>32 位有符号整数。</summary>
        Int = 2,

        /// <summary>64 位有符号整数。</summary>
        Long = 3,

        /// <summary>单精度浮点数，按位保存。</summary>
        Float = 4,

        /// <summary>双精度浮点数，按位保存。</summary>
        Double = 5,

        /// <summary>字符串引用，可为 null。</summary>
        String = 6,

        /// <summary>任意引用类型，可为 null。</summary>
        Object = 7,
    }
}
