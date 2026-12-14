namespace GameFramework.Pool
{
    /// <summary>
    /// 对象池在信息快照里的状态，位于 Core。由 <see cref="PoolInfo"/> 携带，用于诊断和决定是否销毁。
    /// <para>线程：只在主拍写入和读取，没有锁。</para>
    /// </summary>
    public enum PoolState
    {
        /// <summary>没有找到这个池，或键没有被初始化。默认值。</summary>
        None = 0,

        /// <summary>池仍注册在管理器里，但既没有缓存对象也没有借出对象。</summary>
        Empty = 1,

        /// <summary>池里有对象被借出，引用计数大于 0。</summary>
        Active = 2,

        /// <summary>没有借出对象，缓存里有对象；可能正在等待空闲自动清空，也可能从未被使用过。</summary>
        Idle = 3,

        /// <summary>没有借出对象，正在等待分帧预热把缓存补到目标数量。</summary>
        WarmingUp = 4,

        /// <summary>池已经被销毁，缓存已清空，后续不会再接受归还。管理器不再返回这个状态之外的信息。</summary>
        Destroyed = 5,
    }
}
