namespace GameFramework.Pool
{
    /// <summary>
    /// 一个对象池在某一时刻的只读快照，位于 Core。由 <see cref="ObjectPool{T}.GetInfo"/> 或
    /// <see cref="PoolManager"/> 生成，用于诊断、UI 展示和销毁判断。结构体按值复制，复制不分配；
    /// 其中的字符串引用来自池配置，不归调用方释放。
    /// <para>
    /// 计数含义：<see cref="CachedCount"/> 是缓存在池里的对象数，<see cref="RentedCount"/> 是借出未归还的对象数，
    /// <see cref="TotalCount"/> 是两者之和；<see cref="TotalCreated"/> 等累计计数从池创建开始只增不减。
    /// </para>
    /// <para>线程：只在主拍生成和读取，没有锁。</para>
    /// </summary>
    public readonly struct PoolInfo
    {
        /// <summary>
        /// 创建信息快照。只由对象池和管理器在生成快照时调用；调用方通过 <see cref="PoolManager"/> 获取快照。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <param name="name">诊断名称，可为 null。</param>
        /// <param name="state">池状态。</param>
        /// <param name="cachedCount">缓存对象数。</param>
        /// <param name="rentedCount">借出未归还对象数，也是引用计数。</param>
        /// <param name="maxSize">缓存上限；-1 表示无限大。</param>
        /// <param name="pendingPrewarm">分帧预热还差多少个对象。</param>
        /// <param name="peakCached">历史最高的缓存对象数。</param>
        /// <param name="totalCreated">累计创建对象数，包含预热和回收后重新创建。</param>
        /// <param name="totalRented">累计借出次数。</param>
        /// <param name="totalReturned">累计归还次数，包含没有借出记录的直接归还。</param>
        /// <param name="totalDestroyed">累计销毁对象数，包含超上限、空闲清空和销毁池。</param>
        /// <param name="idleClearCount">因为空闲而自动清空的次数。</param>
        /// <param name="growthCount">缓存数组扩容次数。</param>
        /// <param name="idleSeconds">引用计数减到 0 后经过的秒数；没有在等待空闲清空时为 0。</param>
        /// <param name="ageSeconds">池从创建到现在经过的秒数。</param>
        /// <param name="lastRentSecondsAgo">距离最近一次借出的秒数；从未借出时为 -1。</param>
        /// <param name="idleClearSeconds">池配置的空闲清空秒数；-1 表示关闭。</param>
        internal PoolInfo(
            PoolKey key,
            string? name,
            PoolState state,
            int cachedCount,
            int rentedCount,
            int maxSize,
            int pendingPrewarm,
            int peakCached,
            long totalCreated,
            long totalRented,
            long totalReturned,
            long totalDestroyed,
            int idleClearCount,
            int growthCount,
            double idleSeconds,
            double ageSeconds,
            double lastRentSecondsAgo,
            double idleClearSeconds)
        {
            Key = key;
            Name = name;
            State = state;
            CachedCount = cachedCount;
            RentedCount = rentedCount;
            MaxSize = maxSize;
            PendingPrewarm = pendingPrewarm;
            PeakCached = peakCached;
            TotalCreated = totalCreated;
            TotalRented = totalRented;
            TotalReturned = totalReturned;
            TotalDestroyed = totalDestroyed;
            IdleClearCount = idleClearCount;
            GrowthCount = growthCount;
            IdleSeconds = idleSeconds;
            AgeSeconds = ageSeconds;
            LastRentSecondsAgo = lastRentSecondsAgo;
            IdleClearSeconds = idleClearSeconds;
        }

        /// <summary>池标识。没有找到池时是调用方传入的键，可能是未初始化的默认键。</summary>
        public PoolKey Key { get; }

        /// <summary>诊断名称，来自 <see cref="PoolOptions.Name"/>，可为 null。</summary>
        public string? Name { get; }

        /// <summary>池状态。不存在时是 <see cref="PoolState.None"/>。</summary>
        public PoolState State { get; }

        /// <summary>当前缓存对象数。</summary>
        public int CachedCount { get; }

        /// <summary>当前借出未归还的对象数，也就是引用计数。</summary>
        public int RentedCount { get; }

        /// <summary>引用计数的别名，等于 <see cref="RentedCount"/>。</summary>
        public int ReferenceCount
        {
            get { return RentedCount; }
        }

        /// <summary>当前缓存与借出的对象总数。</summary>
        public int TotalCount
        {
            get { return CachedCount + RentedCount; }
        }

        /// <summary>缓存上限；-1 表示无限大。借出的对象不计入这个上限。</summary>
        public int MaxSize { get; }

        /// <summary>分帧预热还差多少个对象；没有等待中的预热时为 0。</summary>
        public int PendingPrewarm { get; }

        /// <summary>历史最高的缓存对象数。</summary>
        public int PeakCached { get; }

        /// <summary>累计创建对象数。</summary>
        public long TotalCreated { get; }

        /// <summary>累计借出次数。</summary>
        public long TotalRented { get; }

        /// <summary>累计归还次数，包含没有借出记录的直接归还。</summary>
        public long TotalReturned { get; }

        /// <summary>累计销毁对象数。</summary>
        public long TotalDestroyed { get; }

        /// <summary>因为空闲而自动清空的次数。</summary>
        public int IdleClearCount { get; }

        /// <summary>缓存数组扩容次数。预热充分时应该接近 0。</summary>
        public int GrowthCount { get; }

        /// <summary>引用计数减到 0 后经过的秒数；没有在等待空闲清空时为 0。</summary>
        public double IdleSeconds { get; }

        /// <summary>池从创建到现在经过的秒数。</summary>
        public double AgeSeconds { get; }

        /// <summary>距离最近一次借出的秒数；从未借出时为 -1。</summary>
        public double LastRentSecondsAgo { get; }

        /// <summary>池配置的空闲清空秒数；-1 表示关闭。</summary>
        public double IdleClearSeconds { get; }

        /// <summary>池是否存在（包括已经销毁但还拿着最后一次快照的池）。</summary>
        public bool Exists
        {
            get { return State != PoolState.None; }
        }

        /// <summary>池是否已经被销毁。</summary>
        public bool IsDestroyed
        {
            get { return State == PoolState.Destroyed; }
        }

        /// <summary>
        /// 现在能否销毁这个池：池存在、未销毁且没有借出的对象。缓存里的对象会在销毁时一并清掉。
        /// 只读判断，不改变池状态。
        /// </summary>
        public bool CanDestroy
        {
            get { return Exists && !IsDestroyed && RentedCount == 0; }
        }
    }
}
