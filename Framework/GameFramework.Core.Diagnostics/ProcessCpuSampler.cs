using System;
using System.Diagnostics;

namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 进程 CPU 采样器，位于 Core.Diagnostics。用 <see cref="Process.TotalProcessorTime"/> 的增量
    /// 除以墙钟增量和逻辑核数，得到进程 CPU 利用率；桌面和服务器可以直接使用。
    /// <para>
    /// 构造时缓存当前进程并读取一次基线，属于启动期长生命分配；之后每次
    /// <see cref="TryGetSample"/> 只做一次时间读取和一次进程刷新，约一秒钟一次，属于冷路径。
    /// 平台不支持（例如部分 IL2CPP 目标）时构造不抛异常，<see cref="IsSupported"/> 返回 false。
    /// </para>
    /// <para>
    /// 只由主拍调用；不使用锁。本类型持有 <see cref="Process"/>，由宿主调用 <see cref="Dispose"/> 释放。
    /// </para>
    /// </summary>
    public sealed class ProcessCpuSampler : ICpuSampler, IDisposable
    {
        /// <summary>缓存的当前进程。构造失败时为 null；由本类型 Dispose，不转移所有权。</summary>
        private readonly Process? _process;

        /// <summary>逻辑处理器数量，用于把累计 CPU 时间换算成 0..1 以上的利用率。</summary>
        private readonly int _processorCount;

        /// <summary><see cref="Stopwatch"/> 每秒的计时器刻度数，构造时读取一次。</summary>
        private readonly double _timestampFrequency;

        /// <summary>构造时是否成功建立基线。false 表示平台不支持或读取失败。</summary>
        private readonly bool _supported;

        /// <summary>上一次采样的累计 CPU 秒数。每次成功采样后更新。</summary>
        private double _lastCpuSeconds;

        /// <summary>上一次采样的 <see cref="Stopwatch.GetTimestamp"/> 值。</summary>
        private long _lastTimestamp;

        /// <summary>是否已经释放。释放后 <see cref="IsSupported"/> 返回 false。</summary>
        private bool _disposed;

        /// <summary>
        /// 缓存当前进程并建立 CPU 时间基线。桌面和服务器可用；平台不支持时静默降级为
        /// <see cref="IsSupported"/> 返回 false，不抛异常。
        /// </summary>
        public ProcessCpuSampler()
        {
            _processorCount = Environment.ProcessorCount;
            _timestampFrequency = Stopwatch.Frequency;

            try
            {
                Process process = Process.GetCurrentProcess();
                _process = process;
                _lastCpuSeconds = process.TotalProcessorTime.TotalSeconds;
                _lastTimestamp = Stopwatch.GetTimestamp();
                _supported = _processorCount > 0 && _timestampFrequency > 0d;
            }
            catch (Exception)
            {
                _process = null;
                _supported = false;
            }
        }

        /// <summary>当前平台是否能读进程 CPU 时间。释放后返回 false。</summary>
        public bool IsSupported
        {
            get { return _supported && !_disposed && _process != null; }
        }

        /// <summary>
        /// 读取一次进程 CPU 利用率。计算两次调用之间的累计 CPU 时间增量除以墙钟增量和核数，
        /// 多核满载时接近 1。主拍调用；读取失败时返回 false，不抛异常。
        /// </summary>
        /// <param name="sample">成功时写入利用率；失败时写入默认值。</param>
        /// <returns>成功换算时返回 true。</returns>
        public bool TryGetSample(out CpuSample sample)
        {
            sample = default;
            Process? process = _process;
            if (!_supported || _disposed || process == null)
            {
                return false;
            }

            try
            {
                long now = Stopwatch.GetTimestamp();
                double wallSeconds = (now - _lastTimestamp) / _timestampFrequency;
                if (wallSeconds <= 0d)
                {
                    return false;
                }

                process.Refresh();
                double cpuSeconds = process.TotalProcessorTime.TotalSeconds;
                double deltaCpuSeconds = cpuSeconds - _lastCpuSeconds;
                _lastCpuSeconds = cpuSeconds;
                _lastTimestamp = now;

                if (deltaCpuSeconds < 0d)
                {
                    deltaCpuSeconds = 0d;
                }

                double usage = deltaCpuSeconds / (wallSeconds * _processorCount);
                sample = new CpuSample((float)usage, 0f);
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
