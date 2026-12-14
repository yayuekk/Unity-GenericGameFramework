namespace GameFramework.Diagnostics
{
    /// <summary>
    /// CPU 采样端口，位于 Core.Diagnostics。由宿主实现：Unity 填主线程帧预算占用率，
    /// 服务器和桌面可以填进程 CPU 利用率。由 <see cref="PerformanceMonitor"/> 在每拍到达采样间隔时调用。
    /// <para>
    /// 实现只在主拍被调用，不需要加锁。实现自己管理寿命，监控器不释放它。
    /// 读不到数据时返回 false，不要把失败当成 0 占用；<see cref="IsSupported"/> 如实报告能力。
    /// </para>
    /// </summary>
    public interface ICpuSampler
    {
        /// <summary>当前平台是否能提供 CPU 数据。无 CPU 计数的宿主返回 false。</summary>
        bool IsSupported { get; }

        /// <summary>
        /// 取一次 CPU 采样。由主拍调用；返回 false 时监控器把这一次记为
        /// <see cref="PerformancePressure.Unknown"/>，不抛异常。
        /// </summary>
        /// <param name="sample">成功时写入采样结果；失败时写入默认值。</param>
        /// <returns>取到有效数据时返回 true。</returns>
        bool TryGetSample(out CpuSample sample);
    }
}
