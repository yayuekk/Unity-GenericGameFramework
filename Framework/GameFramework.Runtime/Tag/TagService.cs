using System;
using GameFramework.Tag;

namespace GameFramework.Runtime.Tag
{
    /// <summary>
    /// 标签模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器都通过本类型登记标签、
    /// 把字符串换成 <see cref="TagId"/>、读取名字和父子关系，不持有 <see cref="TagModule"/>，
    /// 也不自己创建 <see cref="TagRegistry"/>。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入。
    /// 标签模块不做每拍工作，本类型不暴露 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，
    /// 不释放模块。所有成员只做一次转发，运行期查询热路径零分配。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class TagService
    {
        /// <summary>已装入的标签服务。为 null 表示组合根还没初始化。</summary>
        private static ITagService? _service;

        /// <summary>是否已装入标签服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>已登记的标签数量，包含自动补齐的隐式父标签。</summary>
        public static int TagCount
        {
            get { return CurrentOrThrow.TagCount; }
        }

        /// <summary>可登记的标签数量上限，由组合根在启动期确定，不扩容。</summary>
        public static int TagCapacity
        {
            get { return CurrentOrThrow.TagCapacity; }
        }

        /// <summary>
        /// 登记一个点分标签名并返回句柄。冷路径，只在启动期或配置加载时调用；已登记时（忽略大小写）
        /// 返回原句柄，缺失的父标签自动补齐。
        /// </summary>
        /// <param name="fullName">完整标签名，例如 <c>Unit.Player.Local</c>，不得为 null 或空。</param>
        /// <returns>标签句柄；容量不足时返回 <see cref="TagId.Invalid"/> 并写 Warning。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="fullName"/> 为空或格式不合法。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static TagId Register(string fullName)
        {
            return CurrentOrThrow.Register(fullName);
        }

        /// <summary>按完整名字查找标签。冷路径；热路径把句柄缓存到字段。</summary>
        /// <param name="fullName">完整标签名，不得为 null。空字符串按未找到处理。</param>
        /// <param name="tag">找到时写入句柄，否则写入 <see cref="TagId.Invalid"/>。</param>
        /// <returns>名字已登记时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool TryGetTag(string fullName, out TagId tag)
        {
            return CurrentOrThrow.TryGetTag(fullName, out tag);
        }

        /// <summary>按完整名字取标签，未登记时写 Warning 并返回 <see cref="TagId.Invalid"/>。冷路径。</summary>
        /// <param name="fullName">完整标签名，不得为 null。</param>
        /// <returns>标签句柄；未登记时返回 <see cref="TagId.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static TagId GetTag(string fullName)
        {
            return CurrentOrThrow.GetTag(fullName);
        }

        /// <summary>取标签的完整名字。无效句柄返回空字符串，不抛异常。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>完整标签名；无效句柄返回空字符串。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static string GetName(TagId tag)
        {
            return CurrentOrThrow.GetName(tag);
        }

        /// <summary>取父标签句柄。根标签或无效句柄返回 <see cref="TagId.Invalid"/>。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>父标签句柄或 <see cref="TagId.Invalid"/>。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static TagId GetParent(TagId tag)
        {
            return CurrentOrThrow.GetParent(tag);
        }

        /// <summary>取标签到根标签的层数。根标签为 0，无效句柄返回 -1。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>层数；无效句柄返回 -1。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int GetDepth(TagId tag)
        {
            return CurrentOrThrow.GetDepth(tag);
        }

        /// <summary>查询句柄是否属于当前注册表。热路径，不分配。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>句柄有效且已登记时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Contains(TagId tag)
        {
            return CurrentOrThrow.Contains(tag);
        }

        /// <summary>
        /// 判断标签是否匹配查询条件：相等，或是查询标签的后代。热路径，O(层数)，不分配。
        /// </summary>
        /// <param name="tag">被检查的标签。</param>
        /// <param name="query">查询条件。</param>
        /// <returns>相等或后代关系时返回 true；任一无效时返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Matches(TagId tag, TagId query)
        {
            return CurrentOrThrow.Matches(tag, query);
        }

        /// <summary>判断严格父子关系：<paramref name="child"/> 是 <paramref name="ancestor"/> 的后代。</summary>
        /// <param name="child">子标签。</param>
        /// <param name="ancestor">祖先标签。</param>
        /// <returns>严格后代关系时返回 true；相等、无效或方向相反时返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsDescendantOf(TagId child, TagId ancestor)
        {
            return CurrentOrThrow.IsDescendantOf(child, ancestor);
        }

        /// <summary>
        /// 装入标签服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">标签服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(ITagService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("标签服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下标签服务。只由组合根在停止 Tick 之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检，
        /// 避免一个模块装上、另一个模块冲突时留下半装状态。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(ITagService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static ITagService CurrentOrThrow
        {
            get
            {
                ITagService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "标签服务未初始化：Runtime 组合根先调用 TagService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
