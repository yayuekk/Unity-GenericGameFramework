using System;
using GameFramework.Diagnostics;
using GameFramework.Logging;
using GameFramework.Runtime.Diagnostics;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的性能诊断入口，位于 XLua 层。把 <see cref="DiagnosticsService"/> 的压力、预算系数、
    /// 最近样本和统计收成 Lua 可用的形状，统计结果用 <see cref="LuaPerformanceStats"/> 明文返回。
    /// <para>
    /// 职责：读快照和复制统计值。不创建采样器，也不驱动采样；所有数据由组合根每拍推进。
    /// </para>
    /// <para>
    /// 寿命与分配：标量读取零分配；<see cref="GetStats"/> 新建一个统计对象，属于冷路径，
    /// 业务不要每拍调用。线程：只允许 Unity 主线程调用，没有锁。
    /// </para>
    /// </summary>
    public static class LuaDiagnostics
    {
        /// <summary>
        /// 最近一次采样的总体压力，返回枚举的整数值；Lua 侧与 <c>GF.Diagnostics.Pressure</c> 的整数比较。
        /// xLua 会把枚举推成 userdata，直接给 Lua 会造成 <c>%d</c> 格式化和数值比较失败，所以在这里转成整数。
        /// </summary>
        public static int OverallPressure
        {
            get { return (int)DiagnosticsService.OverallPressure; }
        }

        /// <summary>最近一次采样的 CPU 压力，返回枚举的整数值。</summary>
        public static int CpuPressure
        {
            get { return (int)DiagnosticsService.CpuPressure; }
        }

        /// <summary>
        /// 最近一次采样的 GPU 压力，返回枚举的整数值；平台不支持时为 <see cref="PerformancePressure.Unknown"/>
        /// 对应的整数。
        /// </summary>
        public static int GpuPressure
        {
            get { return (int)DiagnosticsService.GpuPressure; }
        }

        /// <summary>最近一次采样的内存压力，返回枚举的整数值。</summary>
        public static int MemoryPressure
        {
            get { return (int)DiagnosticsService.MemoryPressure; }
        }

        /// <summary>本拍允许的工作预算系数，0 到 1；没有数据时通常是 1。</summary>
        public static float BudgetFactor
        {
            get { return DiagnosticsService.GetBudgetFactor(); }
        }

        /// <summary>最近一次采样的帧耗时毫秒数。</summary>
        public static float FrameMilliseconds
        {
            get { return DiagnosticsService.Current.FrameMilliseconds; }
        }

        /// <summary>最近一次采样的平均帧率。</summary>
        public static float AverageFps
        {
            get { return DiagnosticsService.Current.AverageFps; }
        }

        /// <summary>已经采集到的样本数量。</summary>
        public static int SampleCount
        {
            get { return DiagnosticsService.SampleCount; }
        }

        /// <summary>采样器失败次数；持续增长说明宿主采样不可用。</summary>
        public static int SamplerFailureCount
        {
            get { return DiagnosticsService.SamplerFailureCount; }
        }

        /// <summary>CPU 采样是否可用。</summary>
        public static bool IsCpuSupported
        {
            get { return DiagnosticsService.IsCpuSupported; }
        }

        /// <summary>GPU 采样是否可用。</summary>
        public static bool IsGpuSupported
        {
            get { return DiagnosticsService.IsGpuSupported; }
        }

        /// <summary>内存采样是否可用。</summary>
        public static bool IsMemorySupported
        {
            get { return DiagnosticsService.IsMemorySupported; }
        }

        /// <summary>判断总体压力是否不高于给定等级，供业务决定这一拍做多少事。</summary>
        /// <param name="limit">允许的最高压力等级。</param>
        /// <returns>不高于该等级返回 true。</returns>
        public static bool IsPressureAtMost(PerformancePressure limit)
        {
            return DiagnosticsService.IsPressureAtMost(limit);
        }

        /// <summary>按时间窗口复制一份统计快照，包含平均、峰值和 P50/P95/P99。</summary>
        /// <param name="windowSeconds">统计窗口秒数，必须大于 0。</param>
        /// <returns>有样本时返回新建的统计对象；窗口内没有样本或服务未安装时返回 null。</returns>
        public static LuaPerformanceStats GetStats(float windowSeconds)
        {
            try
            {
                if (!DiagnosticsService.TryGetStats(windowSeconds, out PerformanceStats stats))
                {
                    return null;
                }

                return new LuaPerformanceStats(stats);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }
    }

    /// <summary>
    /// Lua 可读的性能统计快照，位于 XLua 层。构造时从 Core 的 <c>PerformanceStats</c> 拷贝一份，
    /// 之后不引用监控器内部缓冲。
    /// <para>
    /// 寿命：由 <see cref="LuaDiagnostics.GetStats"/> 新建并交给 Lua，随 Lua 垃圾回收释放。
    /// 线程：只读，可跨线程读取。
    /// </para>
    /// </summary>
    public sealed class LuaPerformanceStats
    {
        /// <summary>创建快照并复制全部统计字段。</summary>
        /// <param name="stats">Core 的统计值，本类型逐字段复制，不持有它。</param>
        internal LuaPerformanceStats(PerformanceStats stats)
        {
            SampleCount = stats.SampleCount;
            AverageFrameMilliseconds = stats.AverageFrameMilliseconds;
            MinFrameMilliseconds = stats.MinFrameMilliseconds;
            MaxFrameMilliseconds = stats.MaxFrameMilliseconds;
            P50FrameMilliseconds = stats.P50FrameMilliseconds;
            P95FrameMilliseconds = stats.P95FrameMilliseconds;
            P99FrameMilliseconds = stats.P99FrameMilliseconds;
            AverageFps = stats.AverageFps;
            AverageCpuUsage = stats.AverageCpuUsage;
            MaxCpuUsage = stats.MaxCpuUsage;
            AverageGpuUsage = stats.AverageGpuUsage;
            MaxGpuUsage = stats.MaxGpuUsage;
            AverageManagedHeapBytes = stats.AverageManagedHeapBytes;
            MaxManagedHeapBytes = stats.MaxManagedHeapBytes;
            AverageWorkingSetBytes = stats.AverageWorkingSetBytes;
            MaxWorkingSetBytes = stats.MaxWorkingSetBytes;
        }

        /// <summary>窗口内的样本数量。</summary>
        public int SampleCount { get; }

        /// <summary>平均帧耗时毫秒数。</summary>
        public float AverageFrameMilliseconds { get; }

        /// <summary>最小帧耗时毫秒数。</summary>
        public float MinFrameMilliseconds { get; }

        /// <summary>最大帧耗时毫秒数。</summary>
        public float MaxFrameMilliseconds { get; }

        /// <summary>P50 帧耗时毫秒数。</summary>
        public float P50FrameMilliseconds { get; }

        /// <summary>P95 帧耗时毫秒数。</summary>
        public float P95FrameMilliseconds { get; }

        /// <summary>P99 帧耗时毫秒数。</summary>
        public float P99FrameMilliseconds { get; }

        /// <summary>平均帧率。</summary>
        public float AverageFps { get; }

        /// <summary>平均 CPU 占用率。</summary>
        public float AverageCpuUsage { get; }

        /// <summary>峰值 CPU 占用率。</summary>
        public float MaxCpuUsage { get; }

        /// <summary>平均 GPU 占用率。</summary>
        public float AverageGpuUsage { get; }

        /// <summary>峰值 GPU 占用率。</summary>
        public float MaxGpuUsage { get; }

        /// <summary>平均托管堆字节数。</summary>
        public long AverageManagedHeapBytes { get; }

        /// <summary>峰值托管堆字节数。</summary>
        public long MaxManagedHeapBytes { get; }

        /// <summary>平均工作集字节数。</summary>
        public long AverageWorkingSetBytes { get; }

        /// <summary>峰值工作集字节数。</summary>
        public long MaxWorkingSetBytes { get; }
    }
}
