namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 一次性能采样的只读快照，位于 Core.Diagnostics。由 <see cref="PerformanceMonitor"/> 生成，
    /// 保存在监控器的环形缓冲里。值类型，不引用采样器或引擎对象。
    /// <para>
    /// <see cref="HasCpu"/>、<see cref="HasGpu"/>、<see cref="HasMemory"/> 区分「没有数据」和「占用为 0」；
    /// 对应的压力是 <see cref="PerformancePressure.Unknown"/> 时，占用字段不可信。
    /// </para>
    /// </summary>
    public readonly struct PerformanceSample
    {
        /// <summary>创建一份采样快照。只由监控器调用，调用方不再持有任何外部资源。</summary>
        /// <param name="timestampSeconds">距监控器创建的秒数。</param>
        /// <param name="frameMilliseconds">本采样窗口内的平均帧耗时，毫秒。</param>
        /// <param name="frameCount">本采样窗口包含的帧数。</param>
        /// <param name="cpuUsage">CPU 相对占用率，见 <see cref="CpuSample.Usage"/>。</param>
        /// <param name="cpuFrameMilliseconds">主线程 CPU 帧耗时，毫秒；未知填 0。</param>
        /// <param name="hasCpu">本次是否取到 CPU 数据。</param>
        /// <param name="gpuUsage">GPU 帧耗时 ÷ 帧预算。</param>
        /// <param name="gpuFrameMilliseconds">GPU 帧耗时，毫秒；未知填 0。</param>
        /// <param name="hasGpu">本次是否取到 GPU 数据。</param>
        /// <param name="memory">内存采样，值拷贝。</param>
        /// <param name="hasMemory">本次是否有内存采样器数据；false 表示退回只看托管堆。</param>
        /// <param name="cpuPressure">CPU 压力等级。</param>
        /// <param name="gpuPressure">GPU 压力等级。</param>
        /// <param name="memoryPressure">内存压力等级。</param>
        /// <param name="overallPressure">三项压力取最大值，忽略 Unknown。</param>
        internal PerformanceSample(
            double timestampSeconds,
            float frameMilliseconds,
            int frameCount,
            float cpuUsage,
            float cpuFrameMilliseconds,
            bool hasCpu,
            float gpuUsage,
            float gpuFrameMilliseconds,
            bool hasGpu,
            in MemorySample memory,
            bool hasMemory,
            PerformancePressure cpuPressure,
            PerformancePressure gpuPressure,
            PerformancePressure memoryPressure,
            PerformancePressure overallPressure)
        {
            TimestampSeconds = timestampSeconds;
            FrameMilliseconds = frameMilliseconds;
            FrameCount = frameCount;
            CpuUsage = cpuUsage;
            CpuFrameMilliseconds = cpuFrameMilliseconds;
            HasCpu = hasCpu;
            GpuUsage = gpuUsage;
            GpuFrameMilliseconds = gpuFrameMilliseconds;
            HasGpu = hasGpu;
            Memory = memory;
            HasMemory = hasMemory;
            CpuPressure = cpuPressure;
            GpuPressure = gpuPressure;
            MemoryPressure = memoryPressure;
            OverallPressure = overallPressure;
        }

        /// <summary>距监控器创建时的秒数。由监控器维护，只在主拍单调增加。</summary>
        public double TimestampSeconds { get; }

        /// <summary>本采样窗口内的平均帧耗时，毫秒。窗口帧数为 0 时为 0。</summary>
        public float FrameMilliseconds { get; }

        /// <summary>本采样窗口包含的帧数。用于判断帧耗时平均值的可信度。</summary>
        public int FrameCount { get; }

        /// <summary>CPU 相对占用率。<see cref="HasCpu"/> 为 false 时无意义。</summary>
        public float CpuUsage { get; }

        /// <summary>主线程 CPU 帧耗时，毫秒。宿主拿不到时为 0。</summary>
        public float CpuFrameMilliseconds { get; }

        /// <summary>本次是否取到 CPU 数据。<see cref="PerformancePressure.Unknown"/> 表示没取到。</summary>
        public bool HasCpu { get; }

        /// <summary>GPU 帧耗时 ÷ 帧预算。<see cref="HasGpu"/> 为 false 时无意义。</summary>
        public float GpuUsage { get; }

        /// <summary>GPU 帧耗时，毫秒。未知时为 0。</summary>
        public float GpuFrameMilliseconds { get; }

        /// <summary>本次是否取到 GPU 数据。无 GPU 的宿主始终为 false。</summary>
        public bool HasGpu { get; }

        /// <summary>本次内存采样。监控器用 <c>GC.GetTotalMemory(false)</c> 兜底时，只有托管堆字段有值。</summary>
        public MemorySample Memory { get; }

        /// <summary>本次是否使用了宿主的 <see cref="IMemorySampler"/>；false 表示托管堆兜底。</summary>
        public bool HasMemory { get; }

        /// <summary>CPU 压力等级。没有 CPU 数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure CpuPressure { get; }

        /// <summary>GPU 压力等级。没有 GPU 数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure GpuPressure { get; }

        /// <summary>内存压力等级。内存预算为 0 或没有数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure MemoryPressure { get; }

        /// <summary>三项压力取最大值，忽略 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure OverallPressure { get; }

        /// <summary>
        /// 平均 FPS，等于 <c>1000 / FrameMilliseconds</c>；帧耗时小于等于 0 时返回 0。
        /// 纯计算，不分配。
        /// </summary>
        public float AverageFps
        {
            get { return FrameMilliseconds > 0f ? 1000f / FrameMilliseconds : 0f; }
        }
    }
}
