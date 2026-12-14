namespace GameFramework.Diagnostics
{
    /// <summary>
    /// CPU、GPU、内存三组压力阈值，位于 Core.Diagnostics。由宿主在
    /// <see cref="PerformanceMonitorOptions"/> 里设置，监控器只在构造时读取一次并保存副本。
    /// <para>
    /// 值类型。默认实例的三组阈值都是 0，表示都不配置；项目应使用
    /// <see cref="Default"/> 或显式传入自己的三组 <see cref="PressureThresholds"/>。
    /// </para>
    /// </summary>
    public readonly struct PerformanceThresholds
    {
        /// <summary>创建三组阈值。构造期分配零字节。</summary>
        /// <param name="cpu">CPU 比值阈值。</param>
        /// <param name="gpu">GPU 比值阈值。</param>
        /// <param name="memory">内存占用 ÷ 内存预算的比值阈值。</param>
        public PerformanceThresholds(PressureThresholds cpu, PressureThresholds gpu, PressureThresholds memory)
        {
            Cpu = cpu;
            Gpu = gpu;
            Memory = memory;
        }

        /// <summary>
        /// 默认阈值：CPU 为 0.55 / 0.75 / 0.90，GPU 为 0.60 / 0.80 / 0.95，
        /// 内存为 0.65 / 0.85 / 0.95。每次读取都返回一份新结构体，不分配。
        /// </summary>
        public static PerformanceThresholds Default
        {
            get
            {
                return new PerformanceThresholds(
                    new PressureThresholds(0.55f, 0.75f, 0.90f),
                    new PressureThresholds(0.60f, 0.80f, 0.95f),
                    new PressureThresholds(0.65f, 0.85f, 0.95f));
            }
        }

        /// <summary>CPU 比值阈值。</summary>
        public PressureThresholds Cpu { get; }

        /// <summary>GPU 比值阈值。</summary>
        public PressureThresholds Gpu { get; }

        /// <summary>内存占用 ÷ 内存预算的比值阈值。</summary>
        public PressureThresholds Memory { get; }
    }
}
