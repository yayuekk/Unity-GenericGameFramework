using System;

namespace GameFramework.Tag
{
    /// <summary>
    /// 标签句柄，位于 Core。由 <see cref="TagRegistry"/> 在注册或查询时分配，运行期的标签比较都是
    /// 一次 4 字节整数比较，不碰字符串、不查哈希表。
    /// <para>
    /// 层：Core 原语的一部分，不依赖 Runtime、Unity 或服务器。完整名字和父子关系由
    /// <see cref="TagRegistry"/> 持有，句柄只保存注册表槽位号。
    /// </para>
    /// <para>
    /// 线程：只在主线程创建和使用。结构体，不产生堆分配，可以直接放进数组、
    /// <see cref="TagContainer"/> 和 <see cref="TagMask"/>。
    /// </para>
    /// </summary>
    public readonly struct TagId : IEquatable<TagId>
    {
        /// <summary>标签在注册表中的槽位号，从 1 开始。0 留给 <see cref="Invalid"/>。</summary>
        internal int Index { get; }

        /// <summary>不指向任何标签的句柄。查询、容器和掩码都把它当作「没有标签」。</summary>
        public static TagId Invalid
        {
            get { return default; }
        }

        /// <summary>
        /// 是否携带一个非零槽位号。句柄是否仍可用由 <see cref="TagRegistry.Contains"/> 校验；
        /// 注册表在启动期一次性建立，正常使用中不会失效。
        /// </summary>
        public bool IsValid
        {
            get { return Index > 0; }
        }

        /// <summary>创建标签句柄。只由 <see cref="TagRegistry.Register(string)"/> 在登记新标签时调用。</summary>
        /// <param name="index">注册表槽位号，必须大于 0。注册表内部保证不重复使用槽位。</param>
        internal TagId(int index)
        {
            Index = index;
        }

        /// <inheritdoc />
        public bool Equals(TagId other)
        {
            return Index == other.Index;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is TagId other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return Index;
        }

        /// <summary>判断两个句柄是否指向同一个标签。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>槽位号相同时返回 true。</returns>
        public static bool operator ==(TagId left, TagId right)
        {
            return left.Index == right.Index;
        }

        /// <summary>判断两个句柄是否指向不同标签。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>槽位号不同时返回 true。</returns>
        public static bool operator !=(TagId left, TagId right)
        {
            return left.Index != right.Index;
        }

        /// <summary>
        /// 返回诊断用文本，包含槽位号。属于冷路径，会分配字符串；
        /// 需要完整标签名时用 <see cref="TagRegistry.GetName(TagId)"/>。
        /// </summary>
        /// <returns>形如 <c>TagId(3)</c> 的文本。</returns>
        public override string ToString()
        {
            return "TagId(" + Index + ")";
        }
    }
}
