using System;
using System.Diagnostics;

namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 进程内存采样器，位于 Core.Diagnostics。读取 <see cref="Process.WorkingSet64"/> 和
    /// <c>GC.GetTotalMemory(false)</c>，给桌面和服务器提供工作集与托管堆数据。
    /// <para>
    /// 构造时缓存当前进程，属于启动期长生命分配；每次采样做一次进程刷新，约一秒钟一次，属于冷路径。
    /// 平台不支持时构造不抛异常，<see cref="IsSupported"/> 返回 false，监控器会退回只看托管堆。
    /// </para>
    /// <para>
    /// 只由主拍调用；不使用锁。本类型持有 <see cref="Process"/>，由宿主调用 <see cref="Dispose"/> 释放。
    /// </para>
    /// </summary>
    public sealed class ProcessMemorySampler : IMemorySampler, IDisposable
    {
        /// <summary>缓存的当前进程。构造失败时为 null；由本类型 Dispose，不转移所有权。</summary>
        private readonly Process? _process;

        /// <summary>构造时是否成功取得进程句柄。false 表示平台不支持。</summary>
        private readonly bool _supported;

        /// <summary>是否已经释放。释放后 <see cref="IsSupported"/> 返回 false。</summary>
        private bool _disposed;

        /// <summary>
        /// 缓存当前进程。读取失败时静默降级为 <see cref="IsSupported"/> 返回 false，不抛异常。
        /// </summary>
        public ProcessMemorySampler()
        {
            try
            {
                _process = Process.GetCurrentProcess();
                _supported = true;
            }
            catch (Exception)
            {
                _process = null;
                _supported = false;
            }
        }

        /// <summary>当前平台是否能读进程工作集。释放后返回 false。</summary>
        public bool IsSupported
        {
            get { return _supported && !_disposed && _process != null; }
        }

        /// <summary>
        /// 读取一次进程内存。工作集来自 <see cref="Process.WorkingSet64"/>，托管堆来自
        /// <c>GC.GetTotalMemory(false)</c>；总分配、预留和物理内存不在本实现里填，保持 0。
        /// 主拍调用；读取失败时返回 false，不抛异常。
        /// </summary>
        /// <param name="sample">成功时写入内存数据；失败时写入默认值。</param>
        /// <returns>成功读到工作集时返回 true。</returns>
        public bool TryGetSample(out MemorySample sample)
        {
            sample = default;
            Process? process = _process;
            if (!_supported || _disposed || process == null)
            {
                return false;
            }

            try
            {
                process.Refresh();
                long workingSetBytes = process.WorkingSet64;
                long managedHeapBytes = GC.GetTotalMemory(false);
                sample = new MemorySample(managedHeapBytes, 0L, 0L, workingSetBytes, 0L);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 释放缓存的进程句柄。只由宿主调用；重复调用是空操作。释放后不再取数。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _process?.Dispose();
        }
    }
}
