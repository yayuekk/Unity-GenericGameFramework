namespace GameFramework.Net
{
    /// <summary>
    /// Protobuf 线格式的字段类型，位于 Core.Net。值就是线格式里的 3 位类型码，
    /// <see cref="ProtoWriter"/> 和 <see cref="ProtoReader"/> 用它决定后面跟的是变长整数、
    /// 定长数值还是长度前缀字节块。
    /// <para>
    /// 层：Core.Net 的协议编解码原语。只描述线格式，不知道任何业务消息。
    /// </para>
    /// <para>
    /// 寿命与分配：枚举，值类型，不分配。
    /// </para>
    /// </summary>
    public enum ProtoWireType : byte
    {
        /// <summary>变长整数，包括 int32、int64、uint32、uint64、sint32、sint64、bool 和枚举。</summary>
        Varint = 0,

        /// <summary>8 字节定长，包括 fixed64、sfixed64 和 double。</summary>
        Fixed64 = 1,

        /// <summary>长度前缀字节块，包括 string、bytes、嵌套消息和 packed 重复字段。</summary>
        LengthDelimited = 2,

        /// <summary>已废弃的组开始标记。本框架不写也不读组，遇到按不支持处理。</summary>
        StartGroup = 3,

        /// <summary>已废弃的组结束标记。本框架不写也不读组，遇到按不支持处理。</summary>
        EndGroup = 4,

        /// <summary>4 字节定长，包括 fixed32、sfixed32 和 float。</summary>
        Fixed32 = 5,
    }
}
