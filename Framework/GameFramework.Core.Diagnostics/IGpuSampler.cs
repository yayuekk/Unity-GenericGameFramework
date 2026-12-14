namespace GameFramework.Diagnostics
{
    /// <summary>
    /// GPU 采样端口，位于 Core.Diagnostics。Unity 层用 <c>FrameTimingManager</c> 实现，
    /// 服务器用空实现并把 <see cref="IsSupported"/> 返回 false。
    /// 由 <see cref="PerformanceMonitor"/> 在每拍到达采样间隔时调用。
    /// <para>
    /// 实现只在主拍被调用，不需要加锁。实现自己管理寿命，监控器不释放它。
    /// 没有 GPU 数据的宿主必须让 <see cref="IsSupported"/> 返回 false，
    /// 让调用方明确知道缺的是能力而不是零压力。
    /// </para>
    /// </summary>
    public interface IGpuSampler
    {
        /// <summary>当前平台是否能提供 GPU 耗时。无 GPU 或平台不开放时返回 false。</summary>
        bool IsSupported { get; }

        /// <summary>
        /// 取一次 GPU 采样。由主拍调用；返回 false 时监控器把这一次记为
        /// <see cref="PerformancePressure.Unknown"/>，不抛异常。
        /// </summary>
        /// <param name="sample">成功时写入采样结果；失败时写入默认值。</param>
        /// <returns>取到有效 GPU 数据时返回 true。</returns>
        bool TryGetSample(out GpuSample sample);
    }
}
