namespace GameFramework.Save
{
    /// <summary>
    /// 存档文档里的一个值，位于 Core。按 <see cref="SaveValueType"/> 决定哪个字段有效：
    /// 整数和布尔用 <see cref="Integer"/>，浮点用 <see cref="Number"/>，文本用 <see cref="Text"/>，字节用 <see cref="Bytes"/>。
    /// <para>
    /// 职责：只做值容器，不带键名，也不做编码。键到值的映射由 <see cref="SaveSection"/> 持有。
    /// </para>
    /// <para>
    /// 寿命与分配：结构体，随所属 section 的字典一起分配；<see cref="Text"/> 和 <see cref="Bytes"/> 的所有权归
    /// 写入方，section 不复制也不释放。存档是冷路径，允许分配。
    /// </para>
    /// <para>
    /// 线程：只在主拍读写，没有锁。
    /// </para>
    /// </summary>
    internal struct SaveValue
    {
        /// <summary>当前值类型。决定下面哪个字段有效。</summary>
        public SaveValueType Type;

        /// <summary>整数、长整数和布尔值；布尔只写 0 或 1。</summary>
        public long Integer;

        /// <summary>单精度和双精度浮点值。</summary>
        public double Number;

        /// <summary>文本值；<see cref="SaveValueType.String"/> 时有效，其余类型为 null。</summary>
        public string? Text;

        /// <summary>字节值；<see cref="SaveValueType.Bytes"/> 时有效，其余类型为 null。</summary>
        public byte[]? Bytes;
    }
}
