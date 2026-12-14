using System;
using GameFramework.Diagnostics;

namespace GameFramework.Runtime.Diagnostics
{
    /// <summary>
    /// 对上层暴露的性能服务，位于 Runtime。Unity、XLua、Lua 和服务器通过静态类
    /// <see cref="DiagnosticsService"/> 取到本接口，不直接创建 <see cref="PerformanceMonitor"/>，
    /// 也不各自持有一份采样器。
    /// <para>
    /// 实现由 Runtime 组合根在启动期创建并持有，采样器由宿主（Unity 层或服务器入口）注入。
    /// 本接口只提供读取和查询，采样推进由宿主持有的 <see cref="IRuntime"/> 或 <see cref="Tick.TickDriver"/>
    /// 驱动，业务不调用 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。属性读取是一次字段读取，<see cref="TryGetStats"/> 和
    /// <see cref="CopyRecentSamples"/> 是冷路径，都不分配。
    /// </para>
    /// </summary>
    public interface IDiagnosticsService
    {
        /// <summary>最近一次采样快照。还没有采到样本时是默认值，各项压力为 <see cref="PerformancePressure.Unknown"/>。</summary>
        PerformanceSample Current { get; }

        /// <summary>最近一次 CPU 压力；没有 CPU 采样器或取不到数据时为 Unknown。</summary>
        PerformancePressure CpuPressure { get; }

        /// <summary>最近一次 GPU 压力；没有 GPU 采样器或平台不支持时为 Unknown。</summary>
        PerformancePressure GpuPressure { get; }

        /// <summary>最近一次内存压力；没有预算或取不到数据时为 Unknown。</summary>
        PerformancePressure MemoryPressure { get; }

        /// <summary>当前总体压力，取三项最大并忽略 Unknown。第一个样本之前为 Unknown。</summary>
        PerformancePressure OverallPressure { get; }

        /// <summary>宿主是否声明了可用的 CPU 采样器。只读能力查询，不触发采样。</summary>
        bool IsCpuSupported { get; }

        /// <summary>宿主是否声明了可用的 GPU 采样器。只读能力查询，不触发采样。</summary>
        bool IsGpuSupported { get; }

        /// <summary>宿主是否声明了可用的内存采样器；false 表示退回只看托管堆。</summary>
        bool IsMemorySupported { get; }

        /// <summary>已经生成的样本数量，最多等于历史容量。</summary>
        int SampleCount { get; }

        /// <summary>采样器抛异常的累计次数。非 0 说明数据可能不可信。</summary>
        int SamplerFailureCount { get; }

        /// <summary>
        /// 查询总体压力是否不高于给定上限，用于「现在能不能做某件事」的快速判断。
        /// 主拍调用，零分配。
        /// </summary>
        /// <param name="limit">允许的最高压力，通常传 Normal 到 Critical。</param>
        /// <returns>总体压力小于等于上限时返回 true；第一个样本之前也返回 true。</returns>
        bool IsPressureAtMost(PerformancePressure limit);

        /// <summary>取当前总体压力对应的预算系数，0.15 到 1 之间。主拍调用，零分配。</summary>
        /// <returns>当前的预算系数。</returns>
        float GetBudgetFactor();

        /// <summary>
        /// 统计最近一段时间的性能数据。窗口按最新样本的时间戳往前推；窗口小于等于 0 时统计全部历史。
        /// 冷路径，在预分配数组里排序，不分配。
        /// </summary>
        /// <param name="windowSeconds">窗口秒数，小于等于 0 表示全部历史。</param>
        /// <param name="stats">成功时写入统计结果；失败时写入默认值。</param>
        /// <returns>窗口内至少有一个样本时返回 true。</returns>
        bool TryGetStats(float windowSeconds, out PerformanceStats stats);

        /// <summary>
        /// 按新到旧拷贝最近的样本，用于绘制趋势。冷路径，不分配；目标缓冲区由调用方提供。
        /// </summary>
        /// <param name="destination">目标缓冲区，长度决定最多拷贝多少个样本。</param>
        /// <returns>实际写入的样本数量。</returns>
        int CopyRecentSamples(Span<PerformanceSample> destination);
    }
}
