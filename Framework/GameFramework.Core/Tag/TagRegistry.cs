using System;
using System.Collections.Generic;
using GameFramework.Logging;

namespace GameFramework.Tag
{
    /// <summary>
    /// 标签驻留表与层级注册表，位于 Core。启动期把 <c>Unit.Player.Local</c> 这样的点分名字登记成
    /// <see cref="TagId"/>，同时补齐隐式父标签并预计算父句柄和层数；运行期所有比较只走整数。
    /// <para>
    /// 层：Core 原语。不知道 Runtime、Unity、XLua 或服务器，不建线程，不参与每拍 Tick。
    /// 由宿主或 Runtime 的标签模块在启动期创建并持有，注册和字符串查询是冷路径。
    /// </para>
    /// <para>
    /// 分配：名字字典和描述数组在构造时按容量一次分配，属于启动期长生命；注册新标签时只为新增的
    /// 完整名字分配字符串，属于冷路径。<see cref="TryGetTag"/>、<see cref="Contains"/>、
    /// <see cref="GetName"/>、<see cref="GetParent"/>、<see cref="GetDepth"/>、<see cref="Matches"/>、
    /// <see cref="IsDescendantOf"/> 正常路径零分配。
    /// </para>
    /// <para>
    /// 线程：只允许主线程创建、注册和查询，没有锁。运行期不建议再注册，标签集合应在启动期定型。
    /// 名字按不区分大小写去重，同一个标签只分配一个槽位。
    /// </para>
    /// </summary>
    public sealed class TagRegistry
    {
        /// <summary>名字到句柄的驻留表。构造时按容量建立，之后只增不删；键和值都由本注册表持有。</summary>
        private readonly Dictionary<string, TagId> _tagsByName;

        /// <summary>
        /// 句柄到描述的数组，下标就是槽位号，0 号不使用。构造时一次分配，
        /// 每个新标签只写一个元素，已登记的描述不再修改。
        /// </summary>
        private readonly TagDefinition[] _definitions;

        /// <summary>已登记的标签数量，也是最后一个有效槽位号。</summary>
        private int _count;

        /// <summary>
        /// 创建标签注册表并按容量预分配名字字典和描述数组。构造属于启动期分配，之后不再扩容。
        /// </summary>
        /// <param name="tagCapacity">可登记的不同标签数量上限，必须大于 0。包含隐式父标签。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="tagCapacity"/> 小于等于 0。</exception>
        public TagRegistry(int tagCapacity = 256)
        {
            if (tagCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tagCapacity), "标签容量必须大于 0。");
            }

            _tagsByName = new Dictionary<string, TagId>(tagCapacity, StringComparer.OrdinalIgnoreCase);
            _definitions = new TagDefinition[tagCapacity + 1];
        }

        /// <summary>可登记的不同标签数量上限，包含隐式父标签，构造时确定，不扩容。</summary>
        public int Capacity
        {
            get { return _definitions.Length - 1; }
        }

        /// <summary>已登记的标签数量，包含自动补齐的隐式父标签。</summary>
        public int Count
        {
            get { return _count; }
        }

        /// <summary>
        /// 登记一个点分标签名并返回句柄。已经登记过（忽略大小写）时直接返回原句柄，不重复占用槽位。
        /// 冷路径，只在启动期或配置加载时调用；新名字会为每个缺失的前缀登记一个隐式父标签。
        /// <para>
        /// 前缀按从左到右的顺序登记，父句柄和层数在登记时算好，运行期不再拼字符串或切分。
        /// 容量不足时返回 <see cref="TagId.Invalid"/> 并写 Warning；本次调用中已经登记的前缀保留为
        /// 独立标签，不会回滚。
        /// </para>
        /// </summary>
        /// <param name="fullName">完整标签名，例如 <c>Unit.Player.Local</c>。不得为 null 或空，不能以点开头或结尾，不能有连续的点、空白或控制字符。</param>
        /// <returns>标签句柄；容量不足时返回 <see cref="TagId.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="fullName"/> 为空或格式不合法。</exception>
        public TagId Register(string fullName)
        {
            ValidateName(fullName);

            TagId existing;
            if (_tagsByName.TryGetValue(fullName, out existing))
            {
                return existing;
            }

            TagId parent = TagId.Invalid;
            int depth = 0;
            int start = 0;

            // 逐段处理 "A.B.C"：先登记 A，再登记 A.B，最后登记 A.B.C。每个前缀只查一次字典，
            // 缺失时用同一个字符串同时作为字典键和描述里的完整名字，冷路径只分配这一段。
            while (true)
            {
                int dot = fullName.IndexOf('.', start);
                int end = dot < 0 ? fullName.Length : dot;
                string candidate = end == fullName.Length ? fullName : fullName.Substring(0, end);

                TagId id;
                if (!_tagsByName.TryGetValue(candidate, out id))
                {
                    if (_count >= Capacity)
                    {
                        this.Warning("标签注册表已满，标签未登记：{0}", fullName);
                        return TagId.Invalid;
                    }

                    int index = _count + 1;
                    id = new TagId(index);
                    _definitions[index] = new TagDefinition(id, parent, depth, candidate);
                    _tagsByName.Add(candidate, id);
                    _count++;
                }

                if (dot < 0)
                {
                    return id;
                }

                parent = id;
                depth++;
                start = dot + 1;
            }
        }

        /// <summary>
        /// 按完整名字查找已登记的标签。冷路径：只用于配置加载、Lua 传字符串等低频入口；
        /// 热路径请缓存返回的 <see cref="TagId"/>。
        /// </summary>
        /// <param name="fullName">完整标签名，不得为 null。空字符串按未找到处理。</param>
        /// <param name="tag">找到时写入句柄，否则写入 <see cref="TagId.Invalid"/>。</param>
        /// <returns>名字已登记时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        public bool TryGetTag(string fullName, out TagId tag)
        {
            if (fullName == null)
            {
                throw new ArgumentNullException(nameof(fullName));
            }

            if (fullName.Length == 0)
            {
                tag = TagId.Invalid;
                return false;
            }

            return _tagsByName.TryGetValue(fullName, out tag);
        }

        /// <summary>
        /// 查询句柄的槽位是否落在当前注册表范围内。只在主拍调用，不分配。
        /// 句柄只保存槽位号；框架内只有一份共享注册表，用本方法确认句柄可用。
        /// </summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>句柄有效且槽位号不超过已登记数量时返回 true。</returns>
        public bool Contains(TagId tag)
        {
            return tag.IsValid && tag.Index <= _count;
        }

        /// <summary>取标签的完整名字。句柄无效时返回空字符串，不抛异常，方便直接写日志或界面。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>完整标签名；无效句柄返回 <see cref="string.Empty"/>。字符串由注册表持有。</returns>
        public string GetName(TagId tag)
        {
            return tag.IsValid && tag.Index <= _count ? _definitions[tag.Index].Name : string.Empty;
        }

        /// <summary>取父标签句柄。根标签或无效句柄返回 <see cref="TagId.Invalid"/>。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>父标签句柄或 <see cref="TagId.Invalid"/>。</returns>
        public TagId GetParent(TagId tag)
        {
            return tag.IsValid && tag.Index <= _count ? _definitions[tag.Index].Parent : TagId.Invalid;
        }

        /// <summary>取标签到根标签的层数。根标签为 0，无效句柄返回 -1。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>层数；无效句柄返回 -1。</returns>
        public int GetDepth(TagId tag)
        {
            return tag.IsValid && tag.Index <= _count ? _definitions[tag.Index].Depth : -1;
        }

        /// <summary>
        /// 取完整描述。属于查询路径，按值复制四个字段，不分配。
        /// </summary>
        /// <param name="tag">标签句柄。</param>
        /// <param name="definition">找到时写入描述，否则写入默认值。</param>
        /// <returns>句柄属于当前注册表时返回 true。</returns>
        public bool TryGetDefinition(TagId tag, out TagDefinition definition)
        {
            if (!tag.IsValid || tag.Index > _count)
            {
                definition = default;
                return false;
            }

            definition = _definitions[tag.Index];
            return true;
        }

        /// <summary>取完整描述。句柄无效属于编程错误，直接抛出，避免调用方拿到空名字继续运行。</summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>标签描述。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="tag"/> 不属于当前注册表。</exception>
        public TagDefinition GetDefinition(TagId tag)
        {
            if (!tag.IsValid || tag.Index > _count)
            {
                throw new ArgumentOutOfRangeException(nameof(tag), "标签句柄不在当前注册表中。");
            }

            return _definitions[tag.Index];
        }

        /// <summary>
        /// 判断 <paramref name="tag"/> 是否匹配查询条件：相等，或是查询标签的后代。
        /// 热路径，只沿预计算的父链走，代价是 O(层数)，不拼字符串、不分配。
        /// </summary>
        /// <param name="tag">被检查的标签，例如当前单位身上的 <c>Unit.Player.Local</c>。</param>
        /// <param name="query">查询条件，例如 <c>Unit.Player</c> 或 <c>Unit</c>。</param>
        /// <returns>相等或后代关系时返回 true；任一无效时返回 false。</returns>
        public bool Matches(TagId tag, TagId query)
        {
            if (!tag.IsValid || !query.IsValid)
            {
                return false;
            }

            return tag == query || IsDescendantOf(tag, query);
        }

        /// <summary>
        /// 判断严格的父子关系：<paramref name="child"/> 是 <paramref name="ancestor"/> 的后代，
        /// 相等时返回 false。热路径，O(层数)，不分配。相等或后代都算匹配时用 <see cref="Matches"/>。
        /// </summary>
        /// <param name="child">子标签。</param>
        /// <param name="ancestor">祖先标签。</param>
        /// <returns>child 在 ancestor 的父链上时返回 true；相等、无效或方向相反时返回 false。</returns>
        public bool IsDescendantOf(TagId child, TagId ancestor)
        {
            if (!child.IsValid || !ancestor.IsValid || child == ancestor ||
                child.Index > _count || ancestor.Index > _count)
            {
                return false;
            }

            TagId current = _definitions[child.Index].Parent;
            while (current.IsValid)
            {
                if (current == ancestor)
                {
                    return true;
                }

                current = _definitions[current.Index].Parent;
            }

            return false;
        }

        /// <summary>
        /// 校验标签名的格式：非空，不以点开头或结尾，没有连续的点、空白或控制字符。
        /// 段内字符不限制，中文和符号都可以作为标签名。只由注册和查询入口调用。
        /// </summary>
        /// <param name="fullName">待校验的完整标签名。</param>
        /// <exception cref="ArgumentNullException"><paramref name="fullName"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="fullName"/> 为空或格式不合法。</exception>
        private static void ValidateName(string fullName)
        {
            if (fullName == null)
            {
                throw new ArgumentNullException(nameof(fullName));
            }

            if (fullName.Length == 0)
            {
                throw new ArgumentException("标签名不能为空。", nameof(fullName));
            }

            bool previousDot = false;
            for (int i = 0; i < fullName.Length; i++)
            {
                char c = fullName[i];
                if (c == '.')
                {
                    if (i == 0 || i == fullName.Length - 1 || previousDot)
                    {
                        throw new ArgumentException(
                            "标签名不能以点开头或结尾，也不能出现连续的点。", nameof(fullName));
                    }

                    previousDot = true;
                    continue;
                }

                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    throw new ArgumentException("标签名不能包含空白或控制字符。", nameof(fullName));
                }

                previousDot = false;
            }
        }
    }
}
