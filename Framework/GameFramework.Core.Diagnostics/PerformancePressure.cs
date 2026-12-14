namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 性能压力等级，位于 Core.Diagnostics。由 <see cref="PerformanceMonitor"/> 按阈值给 CPU、GPU、
    /// 内存分别评级，业务据此决定这一帧做多少事、资源一次加载多少。
    /// <para>
    /// 数值越大压力越高。<see cref="Unknown"/> 表示宿主不支持或还没有采到数据，不能当成零压力。
    /// 全部指标都是 <see cref="Unknown"/> 时总体压力按 <see cref="Normal"/> 处理，避免没有数据就降档。
    /// </para>
    /// </summary>
    public enum PerformancePressure
    {
        /// <summary>没有数据：宿主不支持、采样失败或尚未采到第一个样本。不参与取最大值。</summary>
        Unknown = 0,

        /// <summary>正常。业务按正常预算运行。</summary>
        Normal = 1,

        /// <summary>略有压力。建议按预算系数降低非关键工作。</summary>
        Elevated = 2,

        /// <summary>压力明显。建议减少资源加载、特效和同时运行的任务。</summary>
        High = 3,

        /// <summary>接近上限。建议只保留关键工作，其余延后。</summary>
        Critical = 4,
    }
}
