using System;
using GameFramework.Diagnostics;
using UnityEngine;
using UnityEngine.Profiling;

namespace GameFramework.Unity.Diagnostics
{
    /// <summary>
    /// Unity 内存采样器，位于 Unity 层。实现 Core.Diagnostics 的 <see cref="IMemorySampler"/>，
    /// 读取托管堆、引擎总分配、预留量和设备物理内存，交给 <see cref="PerformanceMonitor"/> 与内存预算比较。
    /// <para>
    /// 工作集字节数在 Unity 里没有稳定的跨平台接口，填 0；监控器会优先使用
    /// <see cref="MemorySample.TotalAllocatedBytes"/> 作为压力分级依据。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="GameFramework.Unity.Host.UnityRuntimeBootstrap"/> 在启动时创建，属于启动期长生命分配。
    /// 本类型不持有 Unity 对象，也没有需要释放的资源。由主线程调用，不使用锁。
    /// </para>
    /// </summary>
    public sealed class UnityMemorySampler : IMemorySampler
    {
        /// <summary>Unity 主线程始终能读 GC 计数，所以固定返回 true。</summary>
        public bool IsSupported
        {
            get { return true; }
        }

        /// <summary>
        /// 读取一次内存数据。主线程调用，每次约一秒钟一次，属于冷路径。
        /// 不分配；失败时返回 false，让监控器退回托管堆。
        /// </summary>
        /// <param name="sample">成功时写入内存数据；失败时写入默认值。</param>
        /// <returns>成功读到托管堆时返回 true。</returns>
        public bool TryGetSample(out MemorySample sample)
        {
            try
            {
                long managedHeapBytes = GC.GetTotalMemory(false);
                long totalAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
                long totalReservedBytes = Profiler.GetTotalReservedMemoryLong();
                long systemMemoryBytes = (long)SystemInfo.systemMemorySize * 1024L * 1024L;
                sample = new MemorySample(
                    managedHeapBytes,
                    totalAllocatedBytes,
                    totalReservedBytes,
                    0L,
                    systemMemoryBytes);
                return true;
            }
            catch (Exception)
            {
                sample = default;
                return false;
            }
        }
    }
}
