using System;
using GameFramework.Logging;

namespace GameFramework.Tag
{
    /// <summary>
    /// 定容标签容器，位于 Core。按插入顺序保存一组 <see cref="TagId"/>，元素是 4 字节整数，
    /// 精确包含、任意包含和全部包含都是紧凑数组上的整数比较，不需要哈希表。
    /// <para>
    /// 层：Core 原语，由宿主、Runtime 模块或业务在启动期或冷路径创建并持有。容量在构造时确定，
    /// 不扩容；满了以后 <see cref="Add(TagId)"/> 返回 false 并写 Warning。
    /// </para>
    /// <para>
    /// 分配：构造时按容量一次分配数组，属于启动期长生命或冷路径；<see cref="Add(TagId)"/>、
    /// <see cref="Remove(TagId)"/>、<see cref="Contains(TagId)"/>、<see cref="ContainsAny"/>、
    /// <see cref="ContainsAll"/>、<see cref="Matches"/> 和枚举正常路径零分配。
    /// 需要反复做全部包含判断时，用 <see cref="TagMask"/> 把候选集合压成位图。
    /// </para>
    /// <para>
    /// 线程：只在主线程使用，没有锁。容器不持有标签名或注册表的所有权；
    /// 判断父子关系时把注册表作为参数传入，不缓存注册表字段。
    /// </para>
    /// </summary>
    public sealed class TagContainer
    {
        /// <summary>标签数组。构造时按容量一次分配，之后不扩容；有效长度由 <see cref="_count"/> 给出。</summary>
        private readonly TagId[] _tags;

        /// <summary>当前标签数量，也是 <see cref="_tags"/> 的有效长度。</summary>
        private int _count;

        /// <summary>
        /// 创建定容标签容器并一次分配标签数组。构造属于启动期或冷路径分配，之后添加不再分配。
        /// </summary>
        /// <param name="capacity">可同时保存的标签数量上限，必须大于 0。创建后不扩容。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public TagContainer(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "标签容器容量必须大于 0。");
            }

            _tags = new TagId[capacity];
        }

        /// <summary>可同时保存的标签数量上限，构造时确定，不扩容。</summary>
        public int Capacity
        {
            get { return _tags.Length; }
        }

        /// <summary>当前标签数量。添加重复标签不增加，移除后减少。</summary>
        public int Count
        {
            get { return _count; }
        }

        /// <summary>
        /// 按钮插入顺序访问标签。热路径，不分配。
        /// </summary>
        /// <param name="index">标签下标，必须落在 <c>0..Count-1</c>。</param>
        /// <returns>该位置的标签句柄。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> 超出当前数量。</exception>
        public TagId this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index), "标签下标超出当前数量。");
                }

                return _tags[index];
            }
        }

        /// <summary>
        /// 添加一个标签。已存在时返回 true 且不重复添加；句柄无效时返回 false，不写日志。
        /// 热路径，正常路径零分配；容量已满时写 Warning 并返回 false。
        /// </summary>
        /// <param name="tag">要添加的标签句柄。容器只保存句柄，不持有字符串或注册表。</param>
        /// <returns>标签已在容器中或本次添加成功时返回 true；句柄无效或容量已满返回 false。</returns>
        public bool Add(TagId tag)
        {
            if (!tag.IsValid)
            {
                return false;
            }

            for (int i = 0; i < _count; i++)
            {
                if (_tags[i] == tag)
                {
                    return true;
                }
            }

            if (_count == _tags.Length)
            {
                this.Warning("标签容器已满，新的标签被忽略。");
                return false;
            }

            _tags[_count++] = tag;
            return true;
        }

        /// <summary>
        /// 移除一个标签。用表尾元素换到空位，O(1)，不搬动后面全部元素。热路径，不分配。
        /// </summary>
        /// <param name="tag">要移除的标签句柄。</param>
        /// <returns>找到并移除时返回 true；容器里没有该标签返回 false。</returns>
        public bool Remove(TagId tag)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_tags[i] != tag)
                {
                    continue;
                }

                int last = --_count;
                if (i != last)
                {
                    _tags[i] = _tags[last];
                }

                _tags[last] = default;
                return true;
            }

            return false;
        }

        /// <summary>精确判断容器是否含某个标签，不展开父子关系。热路径，线性扫描，不分配。</summary>
        /// <param name="tag">要查的标签句柄。</param>
        /// <returns>容器里有完全相同的句柄时返回 true。</returns>
        public bool Contains(TagId tag)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_tags[i] == tag)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>判断容器是否至少含 <paramref name="other"/> 里的一个标签。热路径，不分配。</summary>
        /// <param name="other">候选标签集合，不得为 null。本容器不持有它。</param>
        /// <returns>有交集时返回 true；任一容器为空返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="other"/> 为 null。</exception>
        public bool ContainsAny(TagContainer other)
        {
            if (other == null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            if (_count == 0 || other._count == 0)
            {
                return false;
            }

            for (int i = 0; i < _count; i++)
            {
                TagId tag = _tags[i];
                for (int j = 0; j < other._count; j++)
                {
                    if (tag == other._tags[j])
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 判断容器是否含 <paramref name="other"/> 的全部标签。热路径，先比数量再逐项精确比较，不分配。
        /// </summary>
        /// <param name="other">要求的标签集合，不得为 null。本容器不持有它。</param>
        /// <returns>全部包含或 <paramref name="other"/> 为空时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="other"/> 为 null。</exception>
        public bool ContainsAll(TagContainer other)
        {
            if (other == null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            if (other._count == 0)
            {
                return true;
            }

            if (_count < other._count)
            {
                return false;
            }

            for (int i = 0; i < other._count; i++)
            {
                if (!Contains(other._tags[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 判断容器里是否有任意标签匹配查询条件：相等，或是查询标签的后代。
        /// 热路径，代价是 O(数量 × 层数)，不拼字符串、不分配。
        /// <para>
        /// 与 <see cref="Contains(TagId)"/> 的区别：容器里存的是 <c>Unit.Player.Local</c> 时，
        /// 查询 <c>Unit.Player</c> 也会返回 true。需要精确匹配时用 <see cref="Contains(TagId)"/>。
        /// </para>
        /// </summary>
        /// <param name="query">查询条件，例如 <c>Unit.Player</c>。</param>
        /// <param name="registry">提供父子关系的注册表，不得为 null。本容器不持有它。</param>
        /// <returns>有标签相等或位于 query 之下时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="registry"/> 为 null。</exception>
        public bool Matches(TagId query, TagRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            for (int i = 0; i < _count; i++)
            {
                if (registry.Matches(_tags[i], query))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>清空容器，保留数组和容量。热路径，不分配；元素是值类型，不需要清引用。</summary>
        public void Clear()
        {
            _count = 0;
        }

        /// <summary>
        /// 暴露当前标签的只读视图，用于 <c>for</c> 循环或 <see cref="Span{T}"/> 操作。
        /// 返回的视图指向容器内部数组，容器增删后立即失效，不得长期持有。
        /// </summary>
        /// <returns>长度为 <see cref="Count"/> 的只读视图，不分配。</returns>
        public ReadOnlySpan<TagId> AsSpan()
        {
            return new ReadOnlySpan<TagId>(_tags, 0, _count);
        }

        /// <summary>
        /// 取结构体枚举器。在具体类型上 <c>foreach</c> 时不会装箱，也不会分配。
        /// </summary>
        /// <returns>指向当前内容的枚举器。</returns>
        public Enumerator GetEnumerator()
        {
            return new Enumerator(_tags, _count);
        }

        /// <summary>
        /// 标签容器的结构体枚举器，位于 Core。由 <see cref="GetEnumerator"/> 创建，
        /// 只在当次遍历内有效；容器增删会让遍历结果不稳定。
        /// </summary>
        public struct Enumerator
        {
            /// <summary>被遍历的标签数组，由容器持有。枚举器不释放它。</summary>
            private readonly TagId[] _tags;

            /// <summary>遍历开始时容器里的标签数量。</summary>
            private readonly int _count;

            /// <summary>当前下标，初始为 -1。</summary>
            private int _index;

            /// <summary>创建枚举器。只由 <see cref="TagContainer.GetEnumerator"/> 调用。</summary>
            /// <param name="tags">标签数组，不得为 null。</param>
            /// <param name="count">有效长度，必须落在数组范围内。</param>
            internal Enumerator(TagId[] tags, int count)
            {
                _tags = tags;
                _count = count;
                _index = -1;
            }

            /// <summary>当前标签。只在 <see cref="MoveNext"/> 返回 true 后读取。</summary>
            public TagId Current
            {
                get { return _tags[_index]; }
            }

            /// <summary>移动到下一个标签。热路径，只做一次下标比较，不分配。</summary>
            /// <returns>还有元素时返回 true。</returns>
            public bool MoveNext()
            {
                int next = _index + 1;
                if (next >= _count)
                {
                    return false;
                }

                _index = next;
                return true;
            }
        }
    }
}
