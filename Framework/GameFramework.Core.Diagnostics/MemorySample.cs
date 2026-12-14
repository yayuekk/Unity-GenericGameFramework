namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 一次内存采样结果，位于 Core.Diagnostics。由宿主实现的 <see cref="IMemorySampler"/> 填写，
    /// 值类型，所有字段单位都是字节。未知字段填 0，不填负数。
    /// </summary>
    public readonly struct MemorySample
    {
        /// <summary>创建一次内存采样。构造期分配零字节。</summary>
        /// <param name="managedHeapBytes">GC 托管堆已用字节数，未知填 0。</param>
        /// <param name="totalAllocatedBytes">引擎或进程统计的总分配字节数，未知填 0。</param>
        /// <param name="totalReservedBytes">已向系统预留的字节数，未知填 0。</param>
        /// <param name="workingSetBytes">进程工作集字节数，未知填 0。</param>
        /// <param name="systemMemoryBytes">设备物理内存字节数，未知填 0。</param>
        public MemorySample(
            long managedHeapBytes,
            long totalAllocatedBytes,
            long totalReservedBytes,
            long workingSetBytes,
            long systemMemoryBytes)
        {
            ManagedHeapBytes = managedHeapBytes;
            TotalAllocatedBytes = totalAllocatedBytes;
            TotalReservedBytes = totalReservedBytes;
            WorkingSetBytes = workingSetBytes;
            SystemMemoryBytes = systemMemoryBytes;
        }

        /// <summary>GC 托管堆已用字节数。由采样器写入，随每次采样刷新。</summary>
        public long ManagedHeapBytes { get; }

        /// <summary>引擎或进程统计的总分配字节数。未知时为 0。</summary>
        public long TotalAllocatedBytes { get; }

        /// <summary>已向系统预留的字节数。未知时为 0。</summary>
        public long TotalReservedBytes { get; }

        /// <summary>进程工作集字节数。Unity 拿不到时为 0。</summary>
        public long WorkingSetBytes { get; }

        /// <summary>设备物理内存字节数。用于判断预算是否合理，不参与压力分级。</summary>
        public long SystemMemoryBytes { get; }

        /// <summary>
        /// 压力分级实际使用的字节数。按「工作集 → 总分配 → 托管堆」的顺序取第一个大于 0 的值，
        /// 三个都为 0 时返回 0。纯读取，不分配。
        /// </summary>
        public long UsageBytes
        {
            get
            {
                if (WorkingSetBytes > 0L)
                {
                    return WorkingSetBytes;
                }

                if (TotalAllocatedBytes > 0L)
                {
                    return TotalAllocatedBytes;
                }

                return ManagedHeapBytes > 0L ? ManagedHeapBytes : 0L;
            }
        }
    }
}
