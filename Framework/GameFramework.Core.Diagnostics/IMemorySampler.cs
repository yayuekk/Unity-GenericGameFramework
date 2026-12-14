namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 内存采样端口，位于 Core.Diagnostics。桌面和服务器可以直接用
    /// <see cref="ProcessMemorySampler"/>，Unity 用自己的采样器读取 GC 与 Profiler 计数。
    /// 由 <see cref="PerformanceMonitor"/> 在每拍到达采样间隔时调用。
    /// <para>
    /// 实现只在主拍被调用，不需要加锁。实现自己管理寿命，监控器不释放它。
    /// 即使不装采样器，监控器也会用 <c>GC.GetTotalMemory(false)</c> 兜底，
    /// 所以托管内存始终有数据。
    /// </para>
    /// </summary>
    public interface IMemorySampler
    {
        /// <summary>当前平台是否能提供内存数据。</summary>
        bool IsSupported { get; }

        /// <summary>
        /// 取一次内存采样。由主拍调用；返回 false 时监控器退回只看托管堆。
        /// </summary>
        /// <param name="sample">成功时写入采样结果；失败时写入默认值。</param>
        /// <returns>取到有效数据时返回 true。</returns>
        bool TryGetSample(out MemorySample sample);
    }
}
