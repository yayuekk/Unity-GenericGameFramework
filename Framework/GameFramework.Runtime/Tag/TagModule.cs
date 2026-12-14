using System;
using GameFramework.Logging;
using GameFramework.Tag;

namespace GameFramework.Runtime.Tag
{
    /// <summary>
    /// 标签模块门面，位于 Runtime。持有一个 Core 的 <see cref="TagRegistry"/>，把标签登记、字符串查询、
    /// 名字和父子关系读取接到组合根上，对上层只暴露 <see cref="ITagService"/>。
    /// <para>
    /// 层：Runtime 只做组装和未命中提示，不复制 Core 的驻留表、前缀拆分和父链遍历算法。
    /// 模块不做每拍工作，不实现 <see cref="Tick.ITickable"/>，也不占用 tick 预算。
    /// </para>
    /// <para>
    /// 寿命：由 Runtime 组合根 <see cref="GameRuntime"/> 在启动期创建并持有。注册表的名字字典和描述数组
    /// 都在构造时一次分配，属于启动期长生命；登记新标签是冷路径，按需分配完整名字字符串。
    /// </para>
    /// <para>
    /// 线程：只允许主拍调用，没有锁。标签集合应在启动期定型；运行期再登记只适合低频配置加载。
    /// </para>
    /// </summary>
    public sealed class TagModule : ITagService
    {
        /// <summary>Core 标签注册表。由本模块创建并持有，不对外暴露。</summary>
        private readonly TagRegistry _registry;

        /// <summary>
        /// 创建标签模块并按容量一次分配注册表。构造属于启动期分配，之后登记和查询不再扩容。
        /// </summary>
        /// <param name="tagCapacity">可登记的不同标签数量上限，必须大于 0，包含隐式父标签。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="tagCapacity"/> 小于等于 0。</exception>
        public TagModule(int tagCapacity = 512)
        {
            _registry = new TagRegistry(tagCapacity);
        }

        /// <summary>
        /// Core 标签注册表，供组合根把同一份注册表交给事件模块，让事件主题和玩法标签共享句柄空间。
        /// 只在本程序集内可见；上层只能通过 <see cref="ITagService"/> 和 <see cref="TagService"/> 使用标签。
        /// </summary>
        internal TagRegistry Registry
        {
            get { return _registry; }
        }

        /// <inheritdoc />
        public int TagCount
        {
            get { return _registry.Count; }
        }

        /// <inheritdoc />
        public int TagCapacity
        {
            get { return _registry.Capacity; }
        }

        /// <inheritdoc />
        public TagId Register(string fullName)
        {
            return _registry.Register(fullName);
        }

        /// <inheritdoc />
        public bool TryGetTag(string fullName, out TagId tag)
        {
            return _registry.TryGetTag(fullName, out tag);
        }

        /// <summary>
        /// 按完整名字取标签，未登记时写 Warning 并返回 <see cref="TagId.Invalid"/>。
        /// 冷路径，不做每拍查询；热路径缓存句柄。
        /// </summary>
        /// <param name="fullName">完整标签名，不得为 null。</param>
        /// <returns>标签句柄；未登记时返回 <see cref="TagId.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        public TagId GetTag(string fullName)
        {
            TagId tag;
            if (_registry.TryGetTag(fullName, out tag))
            {
                return tag;
            }

            this.Warning("标签未登记：{0}", fullName);
            return TagId.Invalid;
        }

        /// <inheritdoc />
        public string GetName(TagId tag)
        {
            return _registry.GetName(tag);
        }

        /// <inheritdoc />
        public TagId GetParent(TagId tag)
        {
            return _registry.GetParent(tag);
        }

        /// <inheritdoc />
        public int GetDepth(TagId tag)
        {
            return _registry.GetDepth(tag);
        }

        /// <inheritdoc />
        public bool Contains(TagId tag)
        {
            return _registry.Contains(tag);
        }

        /// <inheritdoc />
        public bool Matches(TagId tag, TagId query)
        {
            return _registry.Matches(tag, query);
        }

        /// <inheritdoc />
        public bool IsDescendantOf(TagId child, TagId ancestor)
        {
            return _registry.IsDescendantOf(child, ancestor);
        }
    }
}
