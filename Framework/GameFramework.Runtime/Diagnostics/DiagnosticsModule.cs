using System;
using GameFramework.Diagnostics;
using GameFramework.Runtime.Tick;

namespace GameFramework.Runtime.Diagnostics
{
    /// <summary>
    /// 性能模块门面实现，位于 Runtime。持有一个 Core.Diagnostics 的 <see cref="PerformanceMonitor"/>，
    /// 把采样推进接到统一 tick 上，对上层只暴露 <see cref="IDiagnosticsService"/>；
    /// 采样器由宿主注入，模块自己不认识引擎。
    /// <para>
    /// 层：Runtime 只做组装和转发，不复制压力分级、回差和分位统计。
    /// </para>
    /// <para>
    /// 寿命：由 Runtime 组合根 <see cref="GameRuntime"/> 在启动期创建并持有。监控器的历史缓冲、
    /// 分位 scratch 和观察者数组都在构造时一次分配，属于启动期长生命；之后 <see cref="OnTick"/>
    /// 只在到达采样间隔时读采样器，正常路径零分配。模块不释放采样器；采样器由注入方持有。
    /// </para>
    /// <para>
    /// 线程：只允许主拍调用，没有锁。实现 <see cref="ITickable"/>，由组合根注册到
    /// <see cref="TickDriver"/>，因此不需要宿主单独驱动采样。
    /// </para>
    /// </summary>
    public sealed class DiagnosticsModule : IDiagnosticsService, ITickable
    {
        /// <summary>被包装的性能监控器。由本模块创建并持有，不通过门面暴露。</summary>
        private readonly PerformanceMonitor _monitor;

        /// <summary>
        /// 创建性能模块门面。构造属于启动期分配；采样器缺省时监控器用托管堆兜底内存数据，
        /// CPU 和 GPU 视为不支持，不会误报压力。
        /// </summary>
        /// <param name="cpu">CPU 采样器，可为 null。由宿主创建并持有，本模块不释放。</param>
        /// <param name="gpu">GPU 采样器，可为 null。由宿主创建并持有，本模块不释放。</param>
        /// <param name="memory">内存采样器，可为 null，null 时只看托管堆。</param>
        /// <param name="options">采样间隔、历史容量、阈值和内存预算，构造期校验一次。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> 不合法。</exception>
        public DiagnosticsModule(
            ICpuSampler? cpu,
            IGpuSampler? gpu,
            IMemorySampler? memory,
            in PerformanceMonitorOptions options)
        {
            _monitor = new PerformanceMonitor(cpu, gpu, memory, options);
        }

        /// <summary>用默认选项创建，不注入采样器：只有托管堆内存数据，CPU 和 GPU 为 Unknown。</summary>
        public DiagnosticsModule()
            : this(null, null, null, PerformanceMonitorOptions.Default)
        {
        }

        /// <summary>
        /// 被包装的监控器。给 Unity 层的性能面板这类需要完整快照的宿主代码使用，
        /// 业务代码通过 <see cref="IDiagnosticsService"/> 取数据。
        /// </summary>
        public PerformanceMonitor Monitor
        {
            get { return _monitor; }
        }

        /// <summary>最近一次采样快照，纯字段读取。</summary>
        public PerformanceSample Current
        {
            get { return _monitor.Current; }
        }

        /// <summary>最近一次 CPU 压力。</summary>
        public PerformancePressure CpuPressure
        {
            get { return _monitor.CpuPressure; }
        }

        /// <summary>最近一次 GPU 压力。</summary>
        public PerformancePressure GpuPressure
        {
            get { return _monitor.GpuPressure; }
        }

        /// <summary>最近一次内存压力。</summary>
        public PerformancePressure MemoryPressure
        {
            get { return _monitor.MemoryPressure; }
        }

        /// <summary>当前总体压力。</summary>
        public PerformancePressure OverallPressure
        {
            get { return _monitor.OverallPressure; }
        }

        /// <summary>宿主是否声明了可用的 CPU 采样器。</summary>
        public bool IsCpuSupported
        {
            get { return _monitor.IsCpuSupported; }
        }

        /// <summary>宿主是否声明了可用的 GPU 采样器。</summary>
        public bool IsGpuSupported
        {
            get { return _monitor.IsGpuSupported; }
        }

        /// <summary>宿主是否声明了可用的内存采样器。</summary>
        public bool IsMemorySupported
        {
            get { return _monitor.IsMemorySupported; }
        }

        /// <summary>已经生成的样本数量。</summary>
        public int SampleCount
        {
            get { return _monitor.SampleCount; }
        }

        /// <summary>采样器抛异常的累计次数。</summary>
        public int SamplerFailureCount
        {
            get { return _monitor.SamplerFailureCount; }
        }

        /// <summary>
        /// 每拍推进采样计时。由组合根注册到 <see cref="TickDriver"/>，业务不调用。
        /// 热路径；非正数、NaN 和无穷大的增量被忽略，未到采样间隔时零分配。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量秒数，由驱动器传入已经夹紧的值。</param>
        public void OnTick(double deltaSeconds)
        {
            if (!(deltaSeconds > 0d) || double.IsInfinity(deltaSeconds))
            {
                return;
            }

            _monitor.Tick((float)deltaSeconds);
        }

        /// <summary>查询总体压力是否不高于上限，热路径，零分配。</summary>
        /// <param name="limit">允许的最高压力。</param>
        /// <returns>总体压力小于等于上限时返回 true。</returns>
        public bool IsPressureAtMost(PerformancePressure limit)
        {
            return _monitor.IsPressureAtMost(limit);
        }

        /// <summary>取总体压力对应的预算系数，热路径，零分配。</summary>
        /// <returns>0.15 到 1 之间的系数。</returns>
        public float GetBudgetFactor()
        {
            return _monitor.GetBudgetFactor();
        }

        /// <summary>统计最近一段时间的性能数据，冷路径，不分配。</summary>
        /// <param name="windowSeconds">窗口秒数，小于等于 0 表示全部历史。</param>
        /// <param name="stats">成功时写入统计结果；失败时写入默认值。</param>
        /// <returns>窗口内至少有一个样本时返回 true。</returns>
        public bool TryGetStats(float windowSeconds, out PerformanceStats stats)
        {
            return _monitor.TryGetStats(windowSeconds, out stats);
        }

        /// <summary>按新到旧拷贝最近的样本，冷路径，不分配。</summary>
        /// <param name="destination">目标缓冲区，由调用方提供。</param>
        /// <returns>实际写入的样本数量。</returns>
        public int CopyRecentSamples(Span<PerformanceSample> destination)
        {
            return _monitor.CopyRecentSamples(destination);
        }
    }
}
