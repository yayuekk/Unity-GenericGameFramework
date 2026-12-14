namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 时间窗口内的性能统计，位于 Core.Diagnostics。由
    /// <see cref="PerformanceMonitor.TryGetStats"/> 在预分配的 scratch 数组里计算，属于冷路径结果。
    /// 值类型，不持有任何集合。
    /// </summary>
    public readonly struct PerformanceStats
    {
        /// <summary>创建一份统计结果。只由监控器调用。</summary>
        /// <param name="sampleCount">参与统计的采样数量，至少为 1。</param>
        /// <param name="averageFrameMilliseconds">平均帧耗时，毫秒。</param>
        /// <param name="minFrameMilliseconds">最小帧耗时，毫秒。</param>
        /// <param name="maxFrameMilliseconds">最大帧耗时，毫秒。</param>
        /// <param name="p50FrameMilliseconds">帧耗时第 50 百分位，毫秒。</param>
        /// <param name="p95FrameMilliseconds">帧耗时第 95 百分位，毫秒。</param>
        /// <param name="p99FrameMilliseconds">帧耗时第 99 百分位，毫秒。</param>
        /// <param name="averageCpuUsage">CPU 占用平均值，只统计有 CPU 数据的采样。</param>
        /// <param name="maxCpuUsage">CPU 占用最大值。</param>
        /// <param name="averageGpuUsage">GPU 占用平均值，只统计有 GPU 数据的采样。</param>
        /// <param name="maxGpuUsage">GPU 占用最大值。</param>
        /// <param name="averageManagedHeapBytes">托管堆平均值，字节。</param>
        /// <param name="maxManagedHeapBytes">托管堆峰值，字节。</param>
        /// <param name="averageWorkingSetBytes">工作集平均值，字节；没有数据的采样不参与。</param>
        /// <param name="maxWorkingSetBytes">工作集峰值，字节。</param>
        internal PerformanceStats(
            int sampleCount,
            float averageFrameMilliseconds,
            float minFrameMilliseconds,
            float maxFrameMilliseconds,
            float p50FrameMilliseconds,
            float p95FrameMilliseconds,
            float p99FrameMilliseconds,
            float averageCpuUsage,
            float maxCpuUsage,
            float averageGpuUsage,
            float maxGpuUsage,
            long averageManagedHeapBytes,
            long maxManagedHeapBytes,
            long averageWorkingSetBytes,
            long maxWorkingSetBytes)
        {
            SampleCount = sampleCount;
            AverageFrameMilliseconds = averageFrameMilliseconds;
            MinFrameMilliseconds = minFrameMilliseconds;
            MaxFrameMilliseconds = maxFrameMilliseconds;
            P50FrameMilliseconds = p50FrameMilliseconds;
            P95FrameMilliseconds = p95FrameMilliseconds;
            P99FrameMilliseconds = p99FrameMilliseconds;
            AverageCpuUsage = averageCpuUsage;
            MaxCpuUsage = maxCpuUsage;
            AverageGpuUsage = averageGpuUsage;
            MaxGpuUsage = maxGpuUsage;
            AverageManagedHeapBytes = averageManagedHeapBytes;
            MaxManagedHeapBytes = maxManagedHeapBytes;
            AverageWorkingSetBytes = averageWorkingSetBytes;
            MaxWorkingSetBytes = maxWorkingSetBytes;
        }

        /// <summary>参与统计的采样数量。为 0 表示窗口内没有样本。</summary>
        public int SampleCount { get; }

        /// <summary>平均帧耗时，毫秒。</summary>
        public float AverageFrameMilliseconds { get; }

        /// <summary>最小帧耗时，毫秒。越小说明越快，不是压力峰值。</summary>
        public float MinFrameMilliseconds { get; }

        /// <summary>最大帧耗时，毫秒。用于找卡顿。</summary>
        public float MaxFrameMilliseconds { get; }

        /// <summary>帧耗时第 50 百分位，毫秒。</summary>
        public float P50FrameMilliseconds { get; }

        /// <summary>帧耗时第 95 百分位，毫秒。比平均值更能反映卡顿。</summary>
        public float P95FrameMilliseconds { get; }

        /// <summary>帧耗时第 99 百分位，毫秒。</summary>
        public float P99FrameMilliseconds { get; }

        /// <summary>平均 FPS，等于 <c>1000 / AverageFrameMilliseconds</c>；平均帧耗时小于等于 0 时为 0。</summary>
        public float AverageFps
        {
            get { return AverageFrameMilliseconds > 0f ? 1000f / AverageFrameMilliseconds : 0f; }
        }

        /// <summary>有 CPU 数据的采样里，CPU 占用的平均值。</summary>
        public float AverageCpuUsage { get; }

        /// <summary>有 CPU 数据的采样里，CPU 占用的最大值。</summary>
        public float MaxCpuUsage { get; }

        /// <summary>有 GPU 数据的采样里，GPU 占用的平均值。</summary>
        public float AverageGpuUsage { get; }

        /// <summary>有 GPU 数据的采样里，GPU 占用的最大值。</summary>
        public float MaxGpuUsage { get; }

        /// <summary>托管堆平均值，字节。</summary>
        public long AverageManagedHeapBytes { get; }

        /// <summary>托管堆峰值，字节。</summary>
        public long MaxManagedHeapBytes { get; }

        /// <summary>工作集平均值，字节；没有工作集数据的采样不参与，全部没有时为 0。</summary>
        public long AverageWorkingSetBytes { get; }

        /// <summary>工作集峰值，字节；没有工作集数据时为 0。</summary>
        public long MaxWorkingSetBytes { get; }
    }
}
