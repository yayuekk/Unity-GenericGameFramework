namespace GameFramework.Tag
{
    /// <summary>
    /// 一个已注册标签的只读描述，位于 Core。由 <see cref="TagRegistry"/> 在注册时创建并持有，
    /// 通过 <see cref="TagRegistry.TryGetDefinition(TagId, out TagDefinition)"/> 取出。
    /// <para>
    /// 层与寿命：完整名字字符串和描述数组都由注册表在启动期一次分配并持有，本结构体只复制四个字段，
    /// 不转移 <see cref="Name"/> 的所有权。结构体不产生堆分配。
    /// </para>
    /// <para>线程：只在主线程读取。</para>
    /// </summary>
    public readonly struct TagDefinition
    {
        /// <summary>完整标签名。注册表在启动期创建并持有，调用方不得修改；默认结构体读到空字符串。</summary>
        private readonly string? _name;

        /// <summary>创建标签描述。只由 <see cref="TagRegistry"/> 在登记新标签时调用。</summary>
        /// <param name="id">标签句柄，必须有效。</param>
        /// <param name="parent">父标签句柄；根标签传 <see cref="TagId.Invalid"/>。</param>
        /// <param name="depth">到根标签的层数，根标签为 0。</param>
        /// <param name="name">完整标签名，不得为 null。字符串由注册表持有。</param>
        internal TagDefinition(TagId id, TagId parent, int depth, string name)
        {
            Id = id;
            Parent = parent;
            Depth = depth;
            _name = name;
        }

        /// <summary>标签句柄。</summary>
        public TagId Id { get; }

        /// <summary>父标签句柄；根标签为 <see cref="TagId.Invalid"/>。</summary>
        public TagId Parent { get; }

        /// <summary>到根标签的层数。根标签为 0，每多一个点分段加 1。</summary>
        public int Depth { get; }

        /// <summary>完整标签名，例如 <c>Unit.Player.Local</c>。字符串由注册表持有，调用方不得修改。</summary>
        public string Name
        {
            get { return _name ?? string.Empty; }
        }
    }
}
