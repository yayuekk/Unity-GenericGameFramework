namespace GameFramework.Cache
{
    /// <summary>
    /// 一个 <see cref="LruCache{TKey, TValue}"/> 的瞬时统计，位于 Core。由
    /// <see cref="LruCache{TKey, TValue}.GetStats"/> 按值返回，宿主持有后可直接交给诊断面板。
    /// 值类型，不分配。
    /// <para>
    /// 计数从缓存创建或上一次 <see cref="LruCache{TKey, TValue}.ResetStats"/> 开始累计，
    /// <see cref="Count"/> 是当前条目数，不随统计清零。命中率用 <see cref="HitRate"/>。
    /// </para>
    /// </summary>
    public readonly struct CacheStats
    {
        /// <summary>创建一份统计快照。缓存自身调用，宿主一般不直接构造。</summary>
        /// <param name="capacity">缓存容量上限。</param>
        /// <param name="count">当前条目数。</param>
        /// <param name="hits">命中次数。</param>
        /// <param name="misses">未命中次数，包含已过期。</param>
        /// <param name="evictions">因容量淘汰的次数。</param>
        /// <param name="expirations">因过期移除的次数。</param>
        /// <param name="removals">显式移除的次数。</param>
        /// <param name="replacements">同键覆盖的次数。</param>
        public CacheStats(
            int capacity,
            int count,
            long hits,
            long misses,
            long evictions,
            long expirations,
            long removals,
            long replacements)
        {
            Capacity = capacity;
            Count = count;
            Hits = hits;
            Misses = misses;
            Evictions = evictions;
            Expirations = expirations;
            Removals = removals;
            Replacements = replacements;
        }

        /// <summary>容量上限，创建缓存时确定。</summary>
        public int Capacity { get; }

        /// <summary>当前条目数，包含尚未被扫描到的过期条目。</summary>
        public int Count { get; }

        /// <summary>命中次数，只在 <see cref="LruCache{TKey, TValue}.TryGet"/> 命中时增加。</summary>
        public long Hits { get; }

        /// <summary>未命中次数，包裹已过期后按未命中处理的情况。</summary>
        public long Misses { get; }

        /// <summary>因容量已满淘汰最久未使用条目的次数。</summary>
        public long Evictions { get; }

        /// <summary>因过期被移除的次数，包含命中时发现过期和每拍扫描移除。</summary>
        public long Expirations { get; }

        /// <summary>调用方显式移除的次数，不包含清空整个缓存。</summary>
        public long Removals { get; }

        /// <summary>同一个键被覆盖的次数。</summary>
        public long Replacements { get; }

        /// <summary>命中加未命中的总查询次数。</summary>
        public long Lookups
        {
            get { return Hits + Misses; }
        }

        /// <summary>命中率，取值 0 到 1；没有查询时返回 0，不产生 NaN。</summary>
        public double HitRate
        {
            get
            {
                long lookups = Lookups;
                return lookups == 0 ? 0 : (double)Hits / lookups;
            }
        }
    }
}
