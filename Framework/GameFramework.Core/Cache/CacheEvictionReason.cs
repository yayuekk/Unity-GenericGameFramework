namespace GameFramework.Cache
{
    /// <summary>
    /// 缓存条目离开缓存的原因，位于 Core。由 <see cref="LruCache{TKey, TValue}"/> 在条目被移除时
    /// 传给 <see cref="ICacheEntryListener{TKey, TValue}"/>，业务按原因决定是否归还池化值、
    /// 释放数组或写诊断。值类型，不分配。
    /// </summary>
    public enum CacheEvictionReason
    {
        /// <summary>容量已满，最久未使用的条目被淘汰。</summary>
        Capacity = 0,

        /// <summary>绝对过期时间或滑动过期时间已到，条目被移除。</summary>
        Expired = 1,

        /// <summary>调用方显式调用 <see cref="LruCache{TKey, TValue}.Remove"/> 移除。</summary>
        Removed = 2,

        /// <summary>同一个键被 <see cref="LruCache{TKey, TValue}.Set(TKey, TValue)"/> 覆盖，旧值被替换。</summary>
        Replaced = 3,

        /// <summary>调用方清空整个缓存，条目被批量移除。</summary>
        Cleared = 4,
    }
}
