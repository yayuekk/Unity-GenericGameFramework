using System;

namespace GameFramework.Tag
{
    /// <summary>
    /// 定容标签位图，位于 Core。把标签句柄映射成位，全部包含和任意包含只需对 <c>ulong</c> 数组做几次
    /// 按位与，适合每帧对同一组标签反复判断的场合（例如状态、免疫、互斥表）。
    /// <para>
    /// 层：Core 原语，由宿主、Runtime 模块或业务在启动期或冷路径创建并持有。容量由构造时的标签上限
    /// 决定，不扩容；位图数组在构造时一次分配。
    /// </para>
    /// <para>
    /// 分配：<see cref="Add(TagId)"/>、<see cref="Remove(TagId)"/>、<see cref="Contains(TagId)"/>、
    /// <see cref="ContainsAll"/>、<see cref="ContainsAny"/>、<see cref="IsEmpty"/> 和 <see cref="Clear"/>
    /// 都只做位运算，零分配。
    /// </para>
    /// <para>
    /// 线程：只在主线程使用，没有锁。两个掩码做集合运算时容量必须相同，容量不同属于装配错误，直接抛异常。
    /// </para>
    /// </summary>
    public sealed class TagMask
    {
        /// <summary>位图本体。构造时按标签上限一次分配，之后不扩容。</summary>
        private readonly ulong[] _words;

        /// <summary>可容纳的标签数量上限，构造时确定；标签槽位号 1..上限 映射到位 0..上限-1。</summary>
        private readonly int _tagCapacity;

        /// <summary>
        /// 按标签数量上限创建位图。构造属于启动期或冷路径分配，之后操作不再分配。
        /// </summary>
        /// <param name="tagCapacity">可容纳的标签数量上限，必须大于 0。通常传注册表的 <see cref="TagRegistry.Capacity"/>。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="tagCapacity"/> 小于等于 0。</exception>
        public TagMask(int tagCapacity)
        {
            if (tagCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tagCapacity), "标签掩码容量必须大于 0。");
            }

            _tagCapacity = tagCapacity;
            _words = new ulong[(tagCapacity + 63) >> 6];
        }

        /// <summary>
        /// 按注册表容量创建位图，方便与同一份注册表分配的句柄直接配合。构造属于启动期或冷路径分配。
        /// </summary>
        /// <param name="registry">标签注册表，不得为 null。本掩码不持有它，只读取容量。</param>
        /// <exception cref="ArgumentNullException"><paramref name="registry"/> 为 null。</exception>
        public TagMask(TagRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            _tagCapacity = registry.Capacity;
            _words = new ulong[(_tagCapacity + 63) >> 6];
        }

        /// <summary>可容纳的标签数量上限，构造时确定，不扩容。</summary>
        public int TagCapacity
        {
            get { return _tagCapacity; }
        }

        /// <summary>位图使用的 <c>ulong</c> 数量；两个掩码做集合运算时必须相同。</summary>
        public int WordCount
        {
            get { return _words.Length; }
        }

        /// <summary>
        /// 置位一个标签。热路径，只做一次下标检查加一次按位或，零分配。
        /// 已经置位时仍然返回 true。
        /// </summary>
        /// <param name="tag">标签句柄。无效时返回 false，不写日志。</param>
        /// <returns>句柄有效并落在容量内时返回 true。</returns>
        /// <exception cref="ArgumentOutOfRangeException">句柄槽位号超出本掩码容量，属于掩码和注册表容量不一致。</exception>
        public bool Add(TagId tag)
        {
            int bit = GetBitIndex(tag);
            if (bit < 0)
            {
                return false;
            }

            _words[bit >> 6] |= 1UL << (bit & 63);
            return true;
        }

        /// <summary>
        /// 清除一个标签的位。热路径，只做一次下标检查加一次按位与，零分配。
        /// 该位本来就是 0 时仍然返回 true。
        /// </summary>
        /// <param name="tag">标签句柄。无效时返回 false，不写日志。</param>
        /// <returns>句柄有效并落在容量内时返回 true。</returns>
        /// <exception cref="ArgumentOutOfRangeException">句柄槽位号超出本掩码容量。</exception>
        public bool Remove(TagId tag)
        {
            int bit = GetBitIndex(tag);
            if (bit < 0)
            {
                return false;
            }

            _words[bit >> 6] &= ~(1UL << (bit & 63));
            return true;
        }

        /// <summary>查询一个标签的位是否置位。热路径，零分配。</summary>
        /// <param name="tag">标签句柄。无效时返回 false。</param>
        /// <returns>位已置位时返回 true。</returns>
        /// <exception cref="ArgumentOutOfRangeException">句柄槽位号超出本掩码容量。</exception>
        public bool Contains(TagId tag)
        {
            int bit = GetBitIndex(tag);
            if (bit < 0)
            {
                return false;
            }

            return (_words[bit >> 6] & (1UL << (bit & 63))) != 0UL;
        }

        /// <summary>
        /// 判断本掩码是否包含 <paramref name="other"/> 的全部置位。热路径，
        /// 对每个字做一次与比较，零分配。空掩码被视为任何掩码的子集。
        /// </summary>
        /// <param name="other">要求的标签集合，不得为 null。本掩码不持有它。</param>
        /// <returns><paramref name="other"/> 的每个位在本掩码里都置位时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="other"/> 为 null。</exception>
        /// <exception cref="ArgumentException">两个掩码的容量不同。</exception>
        public bool ContainsAll(TagMask other)
        {
            if (other == null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            if (other._words.Length != _words.Length)
            {
                throw new ArgumentException("两个标签掩码的容量不同，不能做集合运算。", nameof(other));
            }

            for (int i = 0; i < _words.Length; i++)
            {
                if ((_words[i] & other._words[i]) != other._words[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 判断本掩码与 <paramref name="other"/> 是否有交集。热路径，
        /// 对每个字做一次与比较，零分配。
        /// </summary>
        /// <param name="other">候选标签集合，不得为 null。本掩码不持有它。</param>
        /// <returns>至少有一个共同置位时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="other"/> 为 null。</exception>
        /// <exception cref="ArgumentException">两个掩码的容量不同。</exception>
        public bool ContainsAny(TagMask other)
        {
            if (other == null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            if (other._words.Length != _words.Length)
            {
                throw new ArgumentException("两个标签掩码的容量不同，不能做集合运算。", nameof(other));
            }

            for (int i = 0; i < _words.Length; i++)
            {
                if ((_words[i] & other._words[i]) != 0UL)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>查询是否没有任何置位。热路径，逐个字比较，零分配。</summary>
        /// <returns>所有位都是 0 时返回 true。</returns>
        public bool IsEmpty()
        {
            for (int i = 0; i < _words.Length; i++)
            {
                if (_words[i] != 0UL)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>清除全部位，保留数组和容量。热路径，不分配。</summary>
        public void Clear()
        {
            Array.Clear(_words, 0, _words.Length);
        }

        /// <summary>
        /// 把标签句柄换算成位下标。无效句柄返回 -1；槽位号超出掩码容量属于装配错误，直接抛出。
        /// </summary>
        /// <param name="tag">标签句柄。</param>
        /// <returns>从 0 开始的位下标；无效句柄返回 -1。</returns>
        /// <exception cref="ArgumentOutOfRangeException">句柄槽位号大于 <see cref="TagCapacity"/>。</exception>
        private int GetBitIndex(TagId tag)
        {
            if (!tag.IsValid)
            {
                return -1;
            }

            if (tag.Index > _tagCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tag), "标签句柄超出掩码容量，掩码必须与注册表使用同一容量。");
            }

            return tag.Index - 1;
        }
    }
}
