namespace GameFramework.Cache
{
    /// <summary>
    /// 缓存条目移除通知，位于 Core。由宿主或 Runtime 缓存模块在创建
    /// <see cref="LruCache{TKey, TValue}"/> 时注入，用来归还池化值、释放缓冲区或写诊断。
    /// <para>
    /// 线程：回调在主拍同步调用，和缓存操作同一个线程，不另起线程、不排队。
    /// </para>
    /// <para>
    /// 重入：调用时条目已经脱离缓存，可以读其它键，也可以写其它键；但不要对刚移除的键
    /// 或整个缓存做写操作，避免回调里再次触发淘汰导致语义混乱。需要链式处理时投递到下一拍。
    /// </para>
    /// </summary>
    /// <typeparam name="TKey">缓存键类型，与创建缓存时一致。</typeparam>
    /// <typeparam name="TValue">缓存值类型，与创建缓存时一致。</typeparam>
    public interface ICacheEntryListener<in TKey, in TValue>
    {
        /// <summary>
        /// 条目已经脱离缓存后调用一次，<paramref name="value"/> 是移除前的值。
        /// 回调抛异常会原样传给触发移除的缓存调用方，缓存状态保持已移除。
        /// </summary>
        /// <param name="key">被移除的键。引用由调用方之后不再传入。</param>
        /// <param name="value">被移除的值。调用后由回调负责处置，缓存不再持有。</param>
        /// <param name="reason">移除原因。</param>
        void OnEntryRemoved(TKey key, TValue value, CacheEvictionReason reason);
    }
}
