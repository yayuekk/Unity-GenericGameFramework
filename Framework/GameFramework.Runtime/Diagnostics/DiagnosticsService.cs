using System;
using GameFramework.Diagnostics;

namespace GameFramework.Runtime.Diagnostics
{
    /// <summary>
    /// 性能模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器都通过本类型读取压力等级、
    /// 预算系数和历史统计，不持有 <see cref="DiagnosticsModule"/>，也不自己创建
    /// <see cref="PerformanceMonitor"/>。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入；
    /// 采样跟随组合根的 Tick 推进，本类型不驱动采样，也不暴露 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，
    /// 不释放模块。属性读取是一次字段读取，查询属于冷路径，都不分配。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class DiagnosticsService
    {
        /// <summary>已装入的性能服务。为 null 表示组合根还没初始化。</summary>
        private static IDiagnosticsService? _service;

        /// <summary>是否已装入性能服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>最近一次采样快照。还没有采到样本时是默认值，各项压力为 Unknown。</summary>
        public static PerformanceSample Current
        {
            get { return CurrentOrThrow.Current; }
        }

        /// <summary>最近一次 CPU 压力；没有 CPU 采样器或取不到数据时为 Unknown。</summary>
        public static PerformancePressure CpuPressure
        {
            get { return CurrentOrThrow.CpuPressure; }
        }

        /// <summary>最近一次 GPU 压力；没有 GPU 采样器或平台不支持时为 Unknown。</summary>
        public static PerformancePressure GpuPressure
        {
            get { return CurrentOrThrow.GpuPressure; }
        }

        /// <summary>最近一次内存压力；没有预算或取不到数据时为 Unknown。</summary>
        public static PerformancePressure MemoryPressure
        {
            get { return CurrentOrThrow.MemoryPressure; }
        }

        /// <summary>当前总体压力，取三项最大并忽略 Unknown。第一个样本之前为 Unknown。</summary>
        public static PerformancePressure OverallPressure
        {
            get { return CurrentOrThrow.OverallPressure; }
        }

        /// <summary>宿主是否声明了可用的 CPU 采样器。只读能力查询，不触发采样。</summary>
        public static bool IsCpuSupported
        {
            get { return CurrentOrThrow.IsCpuSupported; }
        }

        /// <summary>宿主是否声明了可用的 GPU 采样器。只读能力查询，不触发采样。</summary>
        public static bool IsGpuSupported
        {
            get { return CurrentOrThrow.IsGpuSupported; }
        }

        /// <summary>宿主是否声明了可用的内存采样器；false 表示退回只看托管堆。</summary>
        public static bool IsMemorySupported
        {
            get { return CurrentOrThrow.IsMemorySupported; }
        }

        /// <summary>已经生成的样本数量，最多等于历史容量。</summary>
        public static int SampleCount
        {
            get { return CurrentOrThrow.SampleCount; }
        }

        /// <summary>采样器抛异常的累计次数。非 0 说明数据可能不可信。</summary>
        public static int SamplerFailureCount
        {
            get { return CurrentOrThrow.SamplerFailureCount; }
        }

        /// <summary>
        /// 查询总体压力是否不高于给定上限，用于「现在能不能做某件事」的快速判断。
        /// 主拍调用，零分配。
        /// </summary>
        /// <param name="limit">允许的最高压力，通常传 Normal 到 Critical。</param>
        /// <returns>总体压力小于等于上限时返回 true；第一个样本之前也返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsPressureAtMost(PerformancePressure limit)
        {
            return CurrentOrThrow.IsPressureAtMost(limit);
        }

        /// <summary>取当前总体压力对应的预算系数，0.15 到 1 之间。主拍调用，零分配。</summary>
        /// <returns>当前的预算系数。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static float GetBudgetFactor()
        {
            return CurrentOrThrow.GetBudgetFactor();
        }

        /// <summary>
        /// 统计最近一段时间的性能数据。窗口按最新样本的时间戳往前推；窗口小于等于 0 时统计全部历史。
        /// 冷路径，在预分配数组里排序，不分配。
        /// </summary>
        /// <param name="windowSeconds">窗口秒数，小于等于 0 表示全部历史。</param>
        /// <param name="stats">成功时写入统计结果；失败时写入默认值。</param>
        /// <returns>窗口内至少有一个样本时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool TryGetStats(float windowSeconds, out PerformanceStats stats)
        {
            return CurrentOrThrow.TryGetStats(windowSeconds, out stats);
        }

        /// <summary>
        /// 按新到旧拷贝最近的样本，用于绘制趋势。冷路径，不分配；目标缓冲区由调用方提供。
        /// </summary>
        /// <param name="destination">目标缓冲区，长度决定最多拷贝多少个样本。</param>
        /// <returns>实际写入的样本数量。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int CopyRecentSamples(Span<PerformanceSample> destination)
        {
            return CurrentOrThrow.CopyRecentSamples(destination);
        }

        /// <summary>
        /// 装入性能服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">性能服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IDiagnosticsService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("性能服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下性能服务。只由组合根在停止 Tick 之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检，
        /// 避免一个模块装上、另一个模块冲突时留下半装状态。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(IDiagnosticsService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static IDiagnosticsService CurrentOrThrow
        {
            get
            {
                IDiagnosticsService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "性能服务未初始化：Runtime 组合根先调用 DiagnosticsService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
