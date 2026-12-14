namespace GameFramework.Pool
{
    /// <summary>
    /// 销毁对象池的结果，位于 Core。由 <see cref="PoolManager.DestroyPool"/> 返回，同时带出销毁前后的信息快照。
    /// <para>线程：只在主拍使用，没有锁。</para>
    /// </summary>
    public enum PoolDestroyResult
    {
        /// <summary>没有找到这个池，没有发生任何改变。</summary>
        NotFound = 0,

        /// <summary>池里仍有借出的对象，拒绝销毁；先用 <see cref="PoolInfo.RentedCount"/> 判断。</summary>
        InUse = 1,

        /// <summary>池已清空缓存并从管理器移除，后续归还的对象不再进入这个池。</summary>
        Destroyed = 2,
    }
}
