using System;

namespace GameFramework.Pool
{
    /// <summary>
    /// 对象池管理器的配置，位于 Core。由调用方在创建 <see cref="PoolManager"/> 时传入一次，管理器保存只读副本，
    /// 之后不再读取外部对象。自动创建的池使用这里的默认值；显式注册的池可以用自己的 <see cref="PoolOptions"/>。
    /// <para>
    /// 分配：本身是一个引用对象，只在启动期或冷路径创建一次；管理器用其中的容量预分配字典、队列和快照缓冲。
    /// </para>
    /// <para>线程：构造完成后只读；只在主拍使用。</para>
    /// </summary>
    public sealed class PoolManagerOptions
    {
        /// <summary>
        /// 创建管理器配置。所有参数在构造期校验，非法值直接抛异常。
        /// </summary>
        /// <param name="initialPoolCapacity">池字典、池列表和销毁缓冲的初始容量，必须大于等于 0。默认 64。</param>
        /// <param name="maxPoolCount">同时存在的池数量上限；-1 表示无限大，默认 -1。</param>
        /// <param name="defaultMaxSize">自动创建的池的缓存上限；-1 表示无限大，默认 -1。</param>
        /// <param name="defaultIdleClearSeconds">自动创建的池的空闲清空秒数；-1 表示关闭，默认 30。</param>
        /// <param name="defaultInitialCapacity">自动创建的池的缓存数组初始槽位，默认 0。</param>
        /// <param name="defaultCollectionCapacity">内置集合池（List、Dictionary 等）创建空集合时的容量，必须大于 0。默认 16。</param>
        /// <param name="prewarmItemsPerTick">分帧预热在无压力时每拍最多创建多少个对象，必须大于 0。默认 16。</param>
        /// <param name="prewarmMillisecondsPerTick">
        /// 分帧预热每拍最多占用多少毫秒，必须大于等于 0；0 表示不按时间截断，只受数量预算限制。默认 1 毫秒。
        /// </param>
        /// <param name="prewarmQueueCapacity">等待分帧预热的池队列容量，必须大于 0。默认 256。</param>
        /// <param name="autoCreatePools">
        /// 取对象或归还对象时找不到池是否自动创建。默认 true；关闭后必须先显式注册，否则取对象抛异常、归还只写警告。
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">任一容量、上限或秒数不在允许范围内。</exception>
        public PoolManagerOptions(
            int initialPoolCapacity = 64,
            int maxPoolCount = -1,
            int defaultMaxSize = -1,
            double defaultIdleClearSeconds = 30d,
            int defaultInitialCapacity = 0,
            int defaultCollectionCapacity = 16,
            int prewarmItemsPerTick = 16,
            double prewarmMillisecondsPerTick = 1d,
            int prewarmQueueCapacity = 256,
            bool autoCreatePools = true)
        {
            if (initialPoolCapacity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(initialPoolCapacity), "初始池容量必须大于等于 0。");
            }

            if (maxPoolCount < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPoolCount), "池数量上限必须是 -1 或大于等于 0。");
            }

            if (defaultMaxSize < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(defaultMaxSize), "默认缓存上限必须是 -1 或大于等于 0。");
            }

            if (double.IsNaN(defaultIdleClearSeconds) ||
                double.IsInfinity(defaultIdleClearSeconds) ||
                defaultIdleClearSeconds < -1d)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(defaultIdleClearSeconds),
                    "默认空闲清空秒数必须是 -1 或大于等于 0。");
            }

            if (defaultInitialCapacity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(defaultInitialCapacity), "默认初始容量必须大于等于 0。");
            }

            if (defaultCollectionCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(defaultCollectionCapacity), "集合默认容量必须大于 0。");
            }

            if (prewarmItemsPerTick <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(prewarmItemsPerTick), "每拍预热数量必须大于 0。");
            }

            if (double.IsNaN(prewarmMillisecondsPerTick) ||
                double.IsInfinity(prewarmMillisecondsPerTick) ||
                prewarmMillisecondsPerTick < 0d)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(prewarmMillisecondsPerTick),
                    "每拍预热毫秒预算必须大于等于 0。");
            }

            if (prewarmQueueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(prewarmQueueCapacity), "预热队列容量必须大于 0。");
            }

            InitialPoolCapacity = initialPoolCapacity;
            MaxPoolCount = maxPoolCount;
            DefaultMaxSize = defaultMaxSize;
            DefaultIdleClearSeconds = defaultIdleClearSeconds;
            DefaultInitialCapacity = defaultInitialCapacity;
            DefaultCollectionCapacity = defaultCollectionCapacity;
            PrewarmItemsPerTick = prewarmItemsPerTick;
            PrewarmMillisecondsPerTick = prewarmMillisecondsPerTick;
            PrewarmQueueCapacity = prewarmQueueCapacity;
            AutoCreatePools = autoCreatePools;
        }

        /// <summary>池字典、池列表和销毁缓冲的初始容量。</summary>
        public int InitialPoolCapacity { get; }

        /// <summary>同时存在的池数量上限；-1 表示无限大。</summary>
        public int MaxPoolCount { get; }

        /// <summary>自动创建的池的缓存上限；-1 表示无限大。</summary>
        public int DefaultMaxSize { get; }

        /// <summary>自动创建的池的空闲清空秒数；-1 表示关闭。</summary>
        public double DefaultIdleClearSeconds { get; }

        /// <summary>自动创建的池的缓存数组初始槽位。</summary>
        public int DefaultInitialCapacity { get; }

        /// <summary>内置集合池创建空集合时的容量。</summary>
        public int DefaultCollectionCapacity { get; }

        /// <summary>分帧预热在无压力时每拍最多创建的对象数量。</summary>
        public int PrewarmItemsPerTick { get; }

        /// <summary>分帧预热每拍最多占用的毫秒数；0 表示不按时间截断。</summary>
        public double PrewarmMillisecondsPerTick { get; }

        /// <summary>等待分帧预热的池队列容量。</summary>
        public int PrewarmQueueCapacity { get; }

        /// <summary>找不到池时是否自动创建。</summary>
        public bool AutoCreatePools { get; }
    }
}
