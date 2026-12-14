namespace GameFramework.Pool
{
    /// <summary>
    /// 对象池的非泛型管理视图，位于 Core。由 <see cref="ObjectPool{T}"/> 实现，只给 <see cref="PoolManager"/>
    /// 做注册、Tick、空闲清空、预热和诊断遍历用；业务代码直接使用强类型的 <see cref="ObjectPool{T}"/> 或
    /// <see cref="PoolManager"/> 的泛型方法，不需要接触本接口。
    /// <para>
    /// 所有权：实例由创建它的 <see cref="PoolManager"/> 持有，接口调用方不释放。标记销毁后缓存立即清空，
    /// 后续 <c>Rent</c> 抛异常，<c>Return</c> 直接销毁归还对象。
    /// </para>
    /// <para>线程：只允许主拍调用，没有锁。</para>
    /// </summary>
    public interface IPool
    {
        /// <summary>池标识，构造后不变。</summary>
        PoolKey Key { get; }

        /// <summary>缓存对象上限；-1 表示无限大。运行期可以调整，调低会立即销毁多出的缓存对象。</summary>
        int MaxSize { get; set; }

        /// <summary>当前缓存对象数。</summary>
        int CachedCount { get; }

        /// <summary>当前借出未归还的对象数，也就是引用计数。</summary>
        int RentedCount { get; }

        /// <summary>缓存与借出的对象总数。</summary>
        int TotalCount { get; }

        /// <summary>分帧预热还差多少个对象。</summary>
        int PendingPrewarm { get; }

        /// <summary>池是否已经被标记销毁。</summary>
        bool IsDestroyed { get; }

        /// <summary>引用计数已经从大于 0 减到 0，并且正在等待空闲自动清空。</summary>
        bool IsIdle { get; }

        /// <summary>生成当前信息快照。主拍调用，不分配。</summary>
        /// <returns>池的只读快照。</returns>
        PoolInfo GetInfo();

        /// <summary>
        /// 清空缓存并销毁缓存里的对象，不改变借出计数，也不移除池。同时取消尚未完成的分帧预热。
        /// </summary>
        /// <returns>实际销毁的缓存对象数量。</returns>
        int ClearCached();

        /// <summary>
        /// 直接预热到目标缓存数量，在调用线程同步完成。属于冷路径，可能一次创建大量对象。
        /// </summary>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限时按上限截断。</param>
        /// <returns>本次实际创建的对象数量。</returns>
        int Prewarm(int targetCount);

        /// <summary>
        /// 设置分帧预热的目标缓存数量，由管理器每拍推进。目标只增不减，已经达到时是空操作。
        /// </summary>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限时按上限截断。</param>
        void SchedulePrewarm(int targetCount);

        /// <summary>
        /// 分帧预热一步，最多创建给定数量，由管理器按预算调用。
        /// </summary>
        /// <param name="maxCount">本次最多创建多少个，小于等于 0 时直接返回 0。</param>
        /// <returns>本次实际创建的对象数量；工厂失败时停止并返回已经创建的数量。</returns>
        int PrewarmStep(int maxCount);

        /// <summary>
        /// 推进池自己的时钟并检查空闲自动清空。由管理器每拍调用，业务不调用。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量秒数；负数、NaN 和无穷大按 0 处理。</param>
        void Tick(double deltaSeconds);

        /// <summary>
        /// 标记销毁并清空缓存。只由管理器在确认没有借出对象后调用；重复调用是空操作。
        /// </summary>
        void MarkDestroyed();
    }
}
