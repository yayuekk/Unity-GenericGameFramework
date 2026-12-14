using System;

namespace GameFramework.Diagnostics
{
    /// <summary>
    /// <see cref="PerformanceMonitor"/> 的构造选项，位于 Core.Diagnostics。由 Runtime 组合根在启动时
    /// 填写一次，监控器构造后只读。值类型，不持有资源。
    /// <para>
    /// 默认实例（全 0）不合法，监控器构造时会校验并抛异常；请使用 <see cref="Default"/>
    /// 或显式传参。所有字段校验在构造期完成，运行期不再判断。
    /// </para>
    /// </summary>
    public readonly struct PerformanceMonitorOptions
    {
        /// <summary>创建一组监控选项。构造期分配零字节。</summary>
        /// <param name="sampleIntervalSeconds">采样间隔秒数，必须是大于 0 的有限值。</param>
        /// <param name="historyCapacity">历史样本环形缓冲容量，必须大于等于 2。</param>
        /// <param name="thresholds">CPU、GPU、内存三组压力阈值。</param>
        /// <param name="memoryBudgetBytes">内存预算字节数，必须大于等于 0；0 表示不评内存压力。</param>
        /// <param name="pressureHysteresis">降级回差，必须是大于等于 0 的有限值；默认 0.05。</param>
        /// <param name="observerCapacity">观察者数组容量，必须大于等于 1；默认 8。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// 采样间隔不是正的有限数、历史容量小于 2、内存预算为负、回差不是非负有限值或观察者容量小于 1。
        /// </exception>
        public PerformanceMonitorOptions(
            float sampleIntervalSeconds,
            int historyCapacity,
            PerformanceThresholds thresholds,
            long memoryBudgetBytes,
            float pressureHysteresis = 0.05f,
            int observerCapacity = 8)
        {
            if (float.IsNaN(sampleIntervalSeconds)
                || float.IsInfinity(sampleIntervalSeconds)
                || sampleIntervalSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sampleIntervalSeconds),
                    "采样间隔必须是大于 0 的有限秒数。");
            }

            if (historyCapacity < 2)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(historyCapacity),
                    "历史容量必须大于等于 2。");
            }

            if (memoryBudgetBytes < 0L)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(memoryBudgetBytes),
                    "内存预算不能为负数。");
            }

            if (float.IsNaN(pressureHysteresis)
                || float.IsInfinity(pressureHysteresis)
                || pressureHysteresis < 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pressureHysteresis),
                    "回差必须是大于等于 0 的有限值。");
            }

            if (observerCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(observerCapacity),
                    "观察者容量必须大于等于 1。");
            }

            SampleIntervalSeconds = sampleIntervalSeconds;
            HistoryCapacity = historyCapacity;
            Thresholds = thresholds;
            MemoryBudgetBytes = memoryBudgetBytes;
            PressureHysteresis = pressureHysteresis;
            ObserverCapacity = observerCapacity;
        }

        /// <summary>
        /// 默认选项：1 秒采样、120 个历史样本、<see cref="PerformanceThresholds.Default"/>、
        /// 512 MB 内存预算、0.05 回差、8 个观察者。每次读取返回一份新结构体，不分配。
        /// </summary>
        public static PerformanceMonitorOptions Default
        {
            get
            {
                return new PerformanceMonitorOptions(
                    1f,
                    120,
                    PerformanceThresholds.Default,
                    512L * 1024L * 1024L,
                    0.05f,
                    8);
            }
        }

        /// <summary>采样间隔秒数。达到这个间隔才读采样器并生成新样本。</summary>
        public float SampleIntervalSeconds { get; }

        /// <summary>历史样本环形缓冲容量。决定趋势窗口最长能回看多少秒。</summary>
        public int HistoryCapacity { get; }

        /// <summary>CPU、GPU、内存三组压力阈值。</summary>
        public PerformanceThresholds Thresholds { get; }

        /// <summary>内存预算字节数。0 表示不评内存压力。</summary>
        public long MemoryBudgetBytes { get; }

        /// <summary>降级回差。升级立即生效，降级要低于上一级阈值减这个值。</summary>
        public float PressureHysteresis { get; }

        /// <summary>观察者数组容量。满了以后 <see cref="PerformanceMonitor.Subscribe"/> 返回 false。</summary>
        public int ObserverCapacity { get; }
    }
}
