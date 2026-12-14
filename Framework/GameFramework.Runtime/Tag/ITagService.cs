using GameFramework.Tag;

namespace GameFramework.Runtime.Tag
{
    /// <summary>
    /// 对上层暴露的标签服务，位于 Runtime。Unity、XLua、Lua 和服务器通过静态类 <see cref="TagService"/>
    /// 取用，不持有 <see cref="TagRegistry"/>，也不自己维护标签名字符串。
    /// <para>
    /// 能力范围：启动期登记点分标签名、字符串到 <see cref="TagId"/> 的查询、名字和父子关系读取、
    /// 相等或后代的匹配判断。运行期比较只用整数句柄，不查哈希表、不拼字符串。
    /// </para>
    /// <para>
    /// 实现由 Runtime 组合根在启动期创建并持有。标签模块不做每拍工作，因此没有 <c>Tick</c>，
    /// 也不注册到 tick 驱动器。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。<see cref="Register(string)"/> 属于冷路径，只在启动期或
    /// 配置加载时调用；<see cref="TryGetTag"/>、<see cref="Contains"/>、<see cref="Matches"/> 等查询
    /// 正常路径不分配。容量不足返回 <see cref="TagId.Invalid"/> 或 false，不抛异常。
    /// </para>
    /// </summary>
    public interface ITagService
    {
        /// <summary>已登记的标签数量，包含自动补齐的隐式父标签。</summary>
        int TagCount { get; }

        /// <summary>可登记的标签数量上限，由组合根在启动期确定，不扩容。</summary>
        int TagCapacity { get; }

        /// <summary>
        /// 登记一个点分标签名并返回句柄。冷路径，只在启动期或配置加载时调用；已登记时（忽略大小写）
        /// 返回原句柄，缺失的父标签会自动补齐。
        /// </summary>
        /// <param name="fullName">完整标签名，例如 <c>Unit.Player.Local</c>，不得为 null 或空。</param>
        /// <returns>标签句柄；容量不足时返回 <see cref="TagId.Invalid"/> 并写 Warning。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        /// <exception cref="System.ArgumentException"><paramref name="fullName"/> 为空或格式不合法。</exception>
        TagId Register(string fullName);

        /// <summary>
        /// 按完整名字查找标签。冷路径，只用于配置加载、Lua 传字符串等低频入口；
        /// 热路径请把返回的句柄缓存到字段。
        /// </summary>
        /// <param name="fullName">完整标签名，不得为 null。空字符串按未找到处理。</param>
        /// <param name="tag">找到时写入句柄，否则写入 <see cref="TagId.Invalid"/>。</param>
        /// <returns>名字已登记时返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        bool TryGetTag(string fullName, out TagId tag);

        /// <summary>
        /// 按完整名字取标签，未登记时写 Warning 并返回 <see cref="TagId.Invalid"/>。
        /// 冷路径；配置表里的标签建议先用 <see cref="TryGetTag"/> 校验，避免每帧刷警告。
        /// </summary>
        /// <param name="fullName">完整标签名，不得为 null。</param>
        /// <returns>标签句柄；未登记时返回 <see cref="TagId.Invalid"/>。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        TagId GetTag(string fullName);

        /// <summary>取标签的完整名字。无效句柄返回空字符串，不抛异常，便于直接写日志或界面。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>完整标签名；无效句柄返回空字符串。字符串由注册表持有。</returns>
        string GetName(TagId tag);

        /// <summary>取父标签句柄。根标签或无效句柄返回 <see cref="TagId.Invalid"/>。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>父标签句柄或 <see cref="TagId.Invalid"/>。</returns>
        TagId GetParent(TagId tag);

        /// <summary>取标签到根标签的层数。根标签为 0，无效句柄返回 -1。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>层数；无效句柄返回 -1。</returns>
        int GetDepth(TagId tag);

        /// <summary>查询句柄是否属于当前注册表。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>句柄有效且已登记时返回 true。</returns>
        bool Contains(TagId tag);

        /// <summary>
        /// 判断标签是否匹配查询条件：相等，或是查询标签的后代。热路径，O(层数)，不分配。
        /// 例如 <c>Unit.Player.Local</c> 匹配 <c>Unit.Player</c> 和 <c>Unit</c>。
        /// </summary>
        /// <param name="tag">被检查的标签。</param>
        /// <param name="query">查询条件。</param>
        /// <returns>相等或后代关系时返回 true；任一无效时返回 false。</returns>
        bool Matches(TagId tag, TagId query);

        /// <summary>
        /// 判断严格父子关系：<paramref name="child"/> 是 <paramref name="ancestor"/> 的后代，相等时返回 false。
        /// 热路径，O(层数)，不分配。
        /// </summary>
        /// <param name="child">子标签。</param>
        /// <param name="ancestor">祖先标签。</param>
        /// <returns>严格后代关系时返回 true。</returns>
        bool IsDescendantOf(TagId child, TagId ancestor);
    }
}
