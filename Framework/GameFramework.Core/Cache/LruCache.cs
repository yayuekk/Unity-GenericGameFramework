using System;
using System.Collections.Generic;

namespace GameFramework.Cache
{
    /// <summary>
    /// 固定容量的 LRU 内存缓存，位于 Core。用哈希表做 O(1) 查找，用侵入式双向链表维护最近使用顺序，
    /// 容量满时淘汰链表尾部；每条目可带绝对过期和滑动过期，过期由命中时惰性判断加每拍限量扫描处理。
    /// <para>
    /// 层：Core 原语。不知道 Runtime、Unity、XLua 或服务器，不建线程、不排队、不写日志。
    /// 时间由宿主每拍调用 <see cref="Tick"/> 推进，未调用 Tick 时只有不设过期的条目能正常工作。
    /// </para>
    /// <para>
    /// 分配：字典、槽位数组、空闲栈和全部槽位对象在构造时一次分配，属于启动期长生命；
    /// 槽位在移除后回收，<see cref="Set(TKey, TValue)"/> 新键不会分配。命中、覆盖、移除、
    /// <see cref="Tick"/> 正常路径零分配；只有宿主创建键或值对象时才会分配。
    /// </para>
    /// <para>
    /// 线程：只允许主拍或服务器的逻辑 tick 线程创建和访问，没有锁。需要跨线程读写时由宿主
    /// 把操作投递回主拍，本类型不提供线程安全保证。
    /// </para>
    /// </summary>
    /// <typeparam name="TKey">键类型，不能为 null；比较器在构造时确定。</typeparam>
    /// <typeparam name="TValue">值类型或引用类型均可，缓存不复制值，只保存引用或内联值。</typeparam>
    public sealed class LruCache<TKey, TValue>
        where TKey : notnull
    {
        /// <summary>每次 <see cref="Tick"/> 默认检查的槽位数，容量更小时按容量检查。</summary>
        public const int DefaultSweepBudget = 32;

        /// <summary>
        /// 一个缓存槽位。槽位对象在构造时按容量一次创建，之后只在缓存内部复用；
        /// 移除时清空键、值和链表指针，避免让被移除的对象保持可达。
        /// </summary>
        private sealed class Entry
        {
            /// <summary>槽位在数组里的下标，移除时用它归还空闲栈，创建后不变。</summary>
            public readonly int Slot;

            /// <summary>键。槽位空闲时为 default，缓存持有到条目移除为止。</summary>
            public TKey Key = default!;

            /// <summary>值。槽位空闲时为 default，缓存只保存引用或内联值，不复制对象。</summary>
            public TValue Value = default!;

            /// <summary>更近使用的前一个条目；链表头为 null。</summary>
            public Entry? Previous;

            /// <summary>更久使用的后一个条目；链表尾为 null。</summary>
            public Entry? Next;

            /// <summary>绝对过期时刻，单位秒；0 表示不按绝对时长过期。写入时算一次，命中不延长。</summary>
            public double AbsoluteExpiresAt;

            /// <summary>滑动过期时刻，单位秒；0 表示不按滑动时长过期。每次命中重算。</summary>
            public double SlidingExpiresAt;

            /// <summary>滑动窗口秒数；0 表示该条目没有滑动过期。命中时用它重算到期时刻。</summary>
            public double SlidingSeconds;

            /// <summary>槽位是否被占用。空闲槽位不参与扫描，链表指针和值都已被清空。</summary>
            public bool InUse;

            /// <summary>创建一个空闲槽位。只在缓存构造时调用，之后由缓存复用。</summary>
            /// <param name="slot">槽位在数组里的下标，创建后不变。</param>
            public Entry(int slot)
            {
                Slot = slot;
            }
        }

        /// <summary>键到槽位的查找表。构造时按容量建立，条目移除时同步删除，不扩容。</summary>
        private readonly Dictionary<TKey, Entry> _entries;

        /// <summary>槽位数组，下标对应 <see cref="Entry.Slot"/>；构造时一次分配，扫描按它轮转。</summary>
        private readonly Entry[] _slots;

        /// <summary>空闲槽位下标栈，构造时一次分配；归还的槽位在下一次插入时复用。</summary>
        private readonly int[] _freeSlots;

        /// <summary>每次 <see cref="Tick"/> 最多检查的槽位数，至少为 1。</summary>
        private readonly int _sweepBudget;

        /// <summary>条目移除通知，可为 null。由创建者持有，缓存不释放它。</summary>
        private readonly ICacheEntryListener<TKey, TValue>? _listener;

        /// <summary>空闲槽位数量。插入前从栈顶取一个，移除时归还。</summary>
        private int _freeCount;

        /// <summary>最近使用的条目，链表的头；空缓存为 null。</summary>
        private Entry? _head;

        /// <summary>最久未使用的条目，链表的尾；容量满时淘汰它，空缓存为 null。</summary>
        private Entry? _tail;

        /// <summary>当前占用槽位数。不包含已被移除的槽位。</summary>
        private int _count;

        /// <summary>过期扫描的起始槽位下标，每次 <see cref="Tick"/> 从上一拍停下的位置继续。</summary>
        private int _sweepCursor;

        /// <summary>缓存内部的单调时钟，单位秒，只由 <see cref="Tick"/> 推进；构造时为 0。</summary>
        private double _nowSeconds;

        /// <summary>累计命中次数，只在 <see cref="TryGet"/> 命中时增加。</summary>
        private long _hits;

        /// <summary>累计未命中次数，包含命中时发现已过期的情况。</summary>
        private long _misses;

        /// <summary>累计因容量淘汰次数。</summary>
        private long _evictions;

        /// <summary>累计因过期移除次数，包含惰性判断和每拍扫描。</summary>
        private long _expirations;

        /// <summary>累计显式移除次数。</summary>
        private long _removals;

        /// <summary>累计同键覆盖次数。</summary>
        private long _replacements;

        /// <summary>
        /// 创建固定容量的 LRU 缓存。构造属于启动期分配：字典、槽位数组、空闲栈和全部槽位对象
        /// 在这里一次分配，之后插入新键不再分配。
        /// </summary>
        /// <param name="capacity">最多同时保存的条目数，必须大于 0，创建后不扩容。</param>
        /// <param name="sweepBudget">每次 <see cref="Tick"/> 最多检查的槽位数，必须大于 0；容量更小时按容量检查。</param>
        /// <param name="comparer">键比较器，null 时用 <see cref="EqualityComparer{T}.Default"/>。</param>
        /// <param name="listener">条目移除通知，可为 null；由创建者持有和释放，缓存不释放它。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 或 <paramref name="sweepBudget"/> 小于等于 0。</exception>
        public LruCache(
            int capacity,
            int sweepBudget = DefaultSweepBudget,
            IEqualityComparer<TKey>? comparer = null,
            ICacheEntryListener<TKey, TValue>? listener = null)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "缓存容量必须大于 0。");
            }

            if (sweepBudget <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sweepBudget), "过期扫描预算必须大于 0。");
            }

            _entries = new Dictionary<TKey, Entry>(capacity, comparer);
            _slots = new Entry[capacity];
            _freeSlots = new int[capacity];
            _sweepBudget = sweepBudget;

            for (int i = 0; i < capacity; i++)
            {
                _slots[i] = new Entry(i);
                _freeSlots[i] = i;
            }

            _freeCount = capacity;
            _listener = listener;
        }

        /// <summary>容量上限，创建时确定，不扩容。</summary>
        public int Capacity
        {
            get { return _slots.Length; }
        }

        /// <summary>当前条目数，包含尚未被扫描到的过期条目；移除后立即减少。</summary>
        public int Count
        {
            get { return _count; }
        }

        /// <summary>每次 <see cref="Tick"/> 最多检查的槽位数。</summary>
        public int SweepBudget
        {
            get { return _sweepBudget; }
        }

        /// <summary>
        /// 查找并提升为最近使用。命中时刷新滑动过期时刻并计入命中；键不存在或已过期返回 false，
        /// 已过期条目会被移除并计入过期次数。热路径，零分配。
        /// </summary>
        /// <param name="key">缓存键，不能为 null，否则由底层字典抛 <see cref="ArgumentNullException"/>。</param>
        /// <param name="value">命中时写入缓存值，未命中时写入 <c>default</c>。</param>
        /// <returns>键存在且未过期时返回 true。</returns>
        public bool TryGet(TKey key, out TValue value)
        {
            Entry entry;
            if (!_entries.TryGetValue(key, out entry!))
            {
                _misses++;
                value = default!;
                return false;
            }

            if (IsExpired(entry))
            {
                RemoveEntry(entry, CacheEvictionReason.Expired);
                _expirations++;
                _misses++;
                value = default!;
                return false;
            }

            if (entry.SlidingSeconds > 0)
            {
                entry.SlidingExpiresAt = _nowSeconds + entry.SlidingSeconds;
            }

            MoveToHead(entry);
            _hits++;
            value = entry.Value;
            return true;
        }

        /// <summary>
        /// 只读查看，不提升为最近使用、不刷新滑动过期、不计入命中率。已过期条目仍会被移除并计入过期次数。
        /// 适合诊断或「先看再决定」的场景；正常读取用 <see cref="TryGet"/>。热路径，零分配。
        /// </summary>
        /// <param name="key">缓存键，不能为 null，否则由底层字典抛 <see cref="ArgumentNullException"/>。</param>
        /// <param name="value">命中时写入缓存值，未命中时写入 <c>default</c>。</param>
        /// <returns>键存在且未过期时返回 true。</returns>
        public bool TryPeek(TKey key, out TValue value)
        {
            Entry entry;
            if (!_entries.TryGetValue(key, out entry!))
            {
                value = default!;
                return false;
            }

            if (IsExpired(entry))
            {
                RemoveEntry(entry, CacheEvictionReason.Expired);
                _expirations++;
                value = default!;
                return false;
            }

            value = entry.Value;
            return true;
        }

        /// <summary>
        /// 写入不过期的条目。等价于 <see cref="Set(TKey, TValue, in CacheEntryOptions)"/> 传入
        /// <see cref="CacheEntryOptions.None"/>；已有键会被覆盖并计入替换次数。
        /// </summary>
        /// <param name="key">缓存键，不能为 null，否则抛 <see cref="ArgumentNullException"/>。</param>
        /// <param name="value">缓存值，缓存不复制对象。</param>
        /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 null。</exception>
        public void Set(TKey key, TValue value)
        {
            Set(key, value, default);
        }

        /// <summary>
        /// 写入带过期设置的条目。已有键覆盖值和过期时间并提升为最近使用；新键在容量满时
        /// 先淘汰最久未使用的条目。写入新键不分配，条目移除通知在同一线程同步调用。
        /// </summary>
        /// <param name="key">缓存键，不能为 null，否则抛 <see cref="ArgumentNullException"/>。</param>
        /// <param name="value">缓存值，缓存不复制对象。</param>
        /// <param name="options">过期设置，按值读取；0 表示对应维度不过期。</param>
        /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 null。</exception>
        public void Set(TKey key, TValue value, in CacheEntryOptions options)
        {
            double absoluteExpiresAt = options.TimeToLiveSeconds > 0
                ? _nowSeconds + options.TimeToLiveSeconds
                : 0;
            double slidingSeconds = options.SlidingSeconds;
            double slidingExpiresAt = slidingSeconds > 0 ? _nowSeconds + slidingSeconds : 0;

            Entry? existing;
            if (_entries.TryGetValue(key, out existing))
            {
                TValue previous = existing.Value;
                existing.Value = value;
                existing.AbsoluteExpiresAt = absoluteExpiresAt;
                existing.SlidingSeconds = slidingSeconds;
                existing.SlidingExpiresAt = slidingExpiresAt;
                MoveToHead(existing);
                _replacements++;

                // 状态先更新完再通知，回调里对同一个键写操作不会破坏槽位状态。
                _listener?.OnEntryRemoved(key, previous, CacheEvictionReason.Replaced);
                return;
            }

            if (_count == Capacity)
            {
                Entry? victim = _tail;
                if (victim != null)
                {
                    RemoveEntry(victim, CacheEvictionReason.Capacity);
                    _evictions++;
                }
            }

            Entry entry = TakeSlot();
            try
            {
                _entries.Add(key, entry);
            }
            catch
            {
                // 键为 null 时字典会抛异常，插入前已经占用的槽位必须归还，否则容量永久少一格。
                ReturnSlot(entry);
                throw;
            }

            entry.Key = key;
            entry.Value = value;
            entry.AbsoluteExpiresAt = absoluteExpiresAt;
            entry.SlidingSeconds = slidingSeconds;
            entry.SlidingExpiresAt = slidingExpiresAt;
            _count++;
            AddToHead(entry);
        }

        /// <summary>
        /// 显式移除一个键并通知监听器。已过期的条目也按移除处理，返回 true 并计入移除次数。
        /// 热路径，零分配。
        /// </summary>
        /// <param name="key">缓存键，不能为 null，否则由底层字典抛 <see cref="ArgumentNullException"/>。</param>
        /// <returns>键存在并被移除时返回 true。</returns>
        public bool Remove(TKey key)
        {
            Entry entry;
            if (!_entries.TryGetValue(key, out entry!))
            {
                return false;
            }

            RemoveEntry(entry, CacheEvictionReason.Removed);
            _removals++;
            return true;
        }

        /// <summary>
        /// 清空全部条目，每个条目按链表从最久到最近依次触发移除通知。
        /// 回调里新增的条目也会被本次清空移除。热路径，零分配。
        /// </summary>
        public void Clear()
        {
            while (_tail != null)
            {
                RemoveEntry(_tail, CacheEvictionReason.Cleared);
            }
        }

        /// <summary>
        /// 推进内部时钟并扫描一批槽位，移除已经过期的条目。宿主每拍调用一次；扫描数量受
        /// <see cref="SweepBudget"/> 限制，代价与容量无关地封顶。
        /// </summary>
        /// <param name="deltaSeconds">距上一拍的秒数，必须为有限非负数；负数、NaN 和无穷大视为调用方写错。</param>
        /// <returns>本拍移除的过期条目数量。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="deltaSeconds"/> 为负数、NaN 或无穷大。</exception>
        public int Tick(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "缓存时钟增量必须是有限的非负数。");
            }

            _nowSeconds += deltaSeconds;
            return SweepExpired();
        }

        /// <summary>
        /// 取当前统计快照。计数从创建或上一次 <see cref="ResetStats"/> 开始累计，
        /// <see cref="CacheStats.Count"/> 永远是当前条目数。热路径，零分配。
        /// </summary>
        /// <returns>按值复制的统计快照。</returns>
        public CacheStats GetStats()
        {
            return new CacheStats(
                Capacity,
                _count,
                _hits,
                _misses,
                _evictions,
                _expirations,
                _removals,
                _replacements);
        }

        /// <summary>把命中、未命中、淘汰、过期、移除和替换计数清零，不影响当前条目和内部时钟。</summary>
        public void ResetStats()
        {
            _hits = 0;
            _misses = 0;
            _evictions = 0;
            _expirations = 0;
            _removals = 0;
            _replacements = 0;
        }

        /// <summary>判断条目是否已到绝对或滑动过期时刻。两个维度任意一个到期即视为过期。</summary>
        /// <param name="entry">要检查的槽位，调用方保证它处于占用状态。</param>
        /// <returns>已过期返回 true。</returns>
        private bool IsExpired(Entry entry)
        {
            if (entry.AbsoluteExpiresAt > 0 && _nowSeconds >= entry.AbsoluteExpiresAt)
            {
                return true;
            }

            return entry.SlidingExpiresAt > 0 && _nowSeconds >= entry.SlidingExpiresAt;
        }

        /// <summary>
        /// 从上一拍停下的槽位开始检查最多 <see cref="SweepBudget"/> 个槽位，移除过期的条目。
        /// 空闲槽位直接跳过，因此容量远大于条目数时最坏要轮转满一圈才会扫到全部条目。
        /// </summary>
        /// <returns>本拍移除的过期条目数量。</returns>
        private int SweepExpired()
        {
            if (_count == 0)
            {
                return 0;
            }

            int budget = _sweepBudget < _slots.Length ? _sweepBudget : _slots.Length;
            int removed = 0;

            for (int i = 0; i < budget; i++)
            {
                if (_sweepCursor >= _slots.Length)
                {
                    _sweepCursor = 0;
                }

                Entry entry = _slots[_sweepCursor];
                _sweepCursor++;

                if (!entry.InUse || !IsExpired(entry))
                {
                    continue;
                }

                RemoveEntry(entry, CacheEvictionReason.Expired);
                _expirations++;
                removed++;
            }

            return removed;
        }

        /// <summary>从空闲栈取一个槽位并标记为占用。调用方保证栈非空。</summary>
        /// <returns>已标记为占用的槽位，键和值仍是 default，由调用方写入。</returns>
        private Entry TakeSlot()
        {
            _freeCount--;
            Entry entry = _slots[_freeSlots[_freeCount]];
            entry.InUse = true;
            return entry;
        }

        /// <summary>归还槽位：清空键、值和链表指针，把下标压回空闲栈。不修改条目计数。</summary>
        /// <param name="entry">要归还的槽位，调用方保证它当前处于占用状态。</param>
        private void ReturnSlot(Entry entry)
        {
            entry.Key = default!;
            entry.Value = default!;
            entry.Previous = null;
            entry.Next = null;
            entry.AbsoluteExpiresAt = 0;
            entry.SlidingExpiresAt = 0;
            entry.SlidingSeconds = 0;
            entry.InUse = false;
            _freeSlots[_freeCount] = entry.Slot;
            _freeCount++;
        }

        /// <summary>
        /// 把条目从字典和链表摘除、归还槽位、减少计数，最后同步通知监听器。
        /// 监听器抛异常时缓存已经处于移除完成状态，不会留下半摘除的条目。
        /// </summary>
        /// <param name="entry">要移除的槽位，调用方保证它当前处于占用状态。</param>
        /// <param name="reason">传给监听器的移除原因。</param>
        private void RemoveEntry(Entry entry, CacheEvictionReason reason)
        {
            Unlink(entry);
            _entries.Remove(entry.Key);

            TKey key = entry.Key;
            TValue value = entry.Value;
            _count--;
            ReturnSlot(entry);
            _listener?.OnEntryRemoved(key, value, reason);
        }

        /// <summary>把条目挂到链表头，表示刚刚使用过。</summary>
        /// <param name="entry">要挂入的槽位，调用方保证它当前不在链表里。</param>
        private void AddToHead(Entry entry)
        {
            entry.Previous = null;
            entry.Next = _head;

            if (_head != null)
            {
                _head.Previous = entry;
            }
            else
            {
                _tail = entry;
            }

            _head = entry;
        }

        /// <summary>把条目从链表摘除，头和尾指针同步更新。</summary>
        /// <param name="entry">要摘除的槽位，调用方保证它当前在链表里。</param>
        private void Unlink(Entry entry)
        {
            if (entry.Previous != null)
            {
                entry.Previous.Next = entry.Next;
            }
            else
            {
                _head = entry.Next;
            }

            if (entry.Next != null)
            {
                entry.Next.Previous = entry.Previous;
            }
            else
            {
                _tail = entry.Previous;
            }

            entry.Previous = null;
            entry.Next = null;
        }

        /// <summary>把已在链表里的条目移到头部；已经在头部时不动。</summary>
        /// <param name="entry">要提升的槽位，调用方保证它当前处于占用状态。</param>
        private void MoveToHead(Entry entry)
        {
            if (ReferenceEquals(_head, entry))
            {
                return;
            }

            Unlink(entry);
            AddToHead(entry);
        }
    }
}
