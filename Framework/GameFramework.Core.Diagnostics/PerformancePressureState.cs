namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 三项当前压力等级，位于 Core.Diagnostics。由 <see cref="PerformanceMonitor"/> 在等级变化时构造，
    /// 通过 <see cref="IPerformancePressureObserver"/> 以 <c>in</c> 参数传递，不装箱。
    /// 值类型，调用方可以任意拷贝。
    /// </summary>
    public readonly struct PerformancePressureState
    {
        /// <summary>创建一份压力状态。构造期分配零字节。</summary>
        /// <param name="cpu">CPU 压力。</param>
        /// <param name="gpu">GPU 压力。</param>
        /// <param name="memory">内存压力。</param>
        public PerformancePressureState(
            PerformancePressure cpu,
            PerformancePressure gpu,
            PerformancePressure memory)
        {
            Cpu = cpu;
            Gpu = gpu;
            Memory = memory;
            Overall = Combine(cpu, gpu, memory);
        }

        /// <summary>CPU 压力等级。没有 CPU 数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure Cpu { get; }

        /// <summary>GPU 压力等级。没有 GPU 数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure Gpu { get; }

        /// <summary>内存压力等级。没有内存预算或没有数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure Memory { get; }

        /// <summary>三项取最大值，忽略 <see cref="PerformancePressure.Unknown"/>；全未知时为 Normal。</summary>
        public PerformancePressure Overall { get; }

        /// <summary>
        /// 取三项压力中的最大值，<see cref="PerformancePressure.Unknown"/> 不参与比较。
        /// 纯计算，不分配。
        /// </summary>
        /// <param name="cpu">CPU 压力。</param>
        /// <param name="gpu">GPU 压力。</param>
        /// <param name="memory">内存压力。</param>
        /// <returns>三项里最高的已知等级；全未知时返回 <see cref="PerformancePressure.Normal"/>。</returns>
        internal static PerformancePressure Combine(
            PerformancePressure cpu,
            PerformancePressure gpu,
            PerformancePressure memory)
        {
            PerformancePressure result = PerformancePressure.Normal;

            if ((int)cpu > (int)result)
            {
                result = cpu;
            }

            if ((int)gpu > (int)result)
            {
                result = gpu;
            }

            if ((int)memory > (int)result)
            {
                result = memory;
            }

            return result;
        }
    }
}
