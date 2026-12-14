using System;
using GameFramework.Diagnostics;
using Unity.Profiling;
using UnityEngine;

namespace GameFramework.Unity.Diagnostics
{
    /// <summary>
    /// Unity 主线程 CPU 采样器，位于 Unity 层。实现 Core.Diagnostics 的 <see cref="ICpuSampler"/>，
    /// 把主线程一帧的 CPU 耗时换算成帧预算占用率（0..1），交给 <see cref="PerformanceMonitor"/> 分级。
    /// <para>
    /// 数据来源按优先级：<see cref="ProfilerRecorder"/> 的 Main Thread 标记、
    /// <see cref="FrameTimingManager"/> 的 CPU 帧耗时、最后退回 <see cref="UnityEngine.Time.unscaledDeltaTime"/>。
    /// 最后一种包含等待垂直同步的时间，此时按「帧时间超出预算的比例」估算压力，
    /// 稳定满帧不会误报 Critical，只作为保守近似。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="GameFramework.Unity.Host.UnityRuntimeBootstrap"/> 在启动时创建，属于启动期长生命分配；
    /// 采样器的 <see cref="FrameTiming"/> 数组和 Profiler 记录器也只在这里分配一次。
    /// 由主线程调用，不使用锁。退出播放模式时调用 <see cref="Dispose"/> 释放 Profiler 记录器。
    /// </para>
    /// </summary>
    public sealed class UnityCpuSampler : ICpuSampler, IDisposable
    {
        /// <summary>主线程帧预算毫秒数。构造时确定，用于把帧耗时换算成 0..1 占用率。</summary>
        private readonly float _frameBudgetMilliseconds;

        /// <summary>
        /// 读取最新帧耗时的缓冲区。构造时按固定长度分配，之后复用；由本类型持有，不转移所有权。
        /// </summary>
        private readonly FrameTiming[] _timings;

        /// <summary>Main Thread 标记的 Profiler 记录器。平台不支持时 Valid 为 false。</summary>
        private ProfilerRecorder _mainThreadRecorder;

        /// <summary>记录器是否成功启动。false 时改用帧计时或 deltaTime。</summary>
        private bool _recorderStarted;

        /// <summary>是否已经释放。释放后不再取数。</summary>
        private bool _disposed;

        /// <summary>
        /// 创建主线程 CPU 采样器。
        /// </summary>
        /// <param name="frameBudgetMilliseconds">
        /// 帧预算毫秒数；小于等于 0 时按目标帧率、垂直同步刷新率或 60 FPS 自动解析。
        /// </param>
        public UnityCpuSampler(float frameBudgetMilliseconds = 0f)
        {
            _frameBudgetMilliseconds = UnityFrameBudget.Resolve(frameBudgetMilliseconds);
            _timings = new FrameTiming[3];

            try
            {
                _mainThreadRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
                _recorderStarted = _mainThreadRecorder.Valid;
            }
            catch (Exception)
            {
                _recorderStarted = false;
            }
        }

        /// <summary>构造时使用的帧预算毫秒数，供诊断和画曲线使用。</summary>
        public float FrameBudgetMilliseconds
        {
            get { return _frameBudgetMilliseconds; }
        }

        /// <summary>Unity 主线程始终能给出一个近似值，所以只要没释放就返回 true。</summary>
        public bool IsSupported
        {
            get { return !_disposed; }
        }

        /// <summary>
        /// 读取一次 CPU 占用。优先用 Profiler 的 Main Thread 耗时，其次用 FrameTimingManager，
        /// 最后退回非缩放帧时间。主线程调用；换算结果限制在 0..1，取不到有效耗时时返回 false。
        /// </summary>
        /// <param name="sample">成功时写入帧预算占用率和帧耗时；失败时写入默认值。</param>
        /// <returns>取到有效帧耗时时返回 true。</returns>
        public bool TryGetSample(out CpuSample sample)
        {
            sample = default;
            if (_disposed)
            {
                return false;
            }

            float frameMilliseconds = 0f;
            bool approximate = false;

            if (_recorderStarted)
            {
                long nanoseconds = _mainThreadRecorder.LastValue;
                if (nanoseconds > 0L)
                {
                    frameMilliseconds = nanoseconds / 1000000f;
                }
            }

            if (frameMilliseconds <= 0f && FrameTimingManager.IsFeatureEnabled() && TryGetCpuFrameTime(out float cpuFrameTime))
            {
                frameMilliseconds = cpuFrameTime;
            }

            if (frameMilliseconds <= 0f)
            {
                frameMilliseconds = UnityEngine.Time.unscaledDeltaTime * 1000f;
                approximate = true;
            }

            if (frameMilliseconds <= 0f)
            {
                return false;
            }

            float usage;
            if (approximate)
            {
                // 只有第三种来源包含等待垂直同步的时间，按超出帧预算的比例估算压力，
                // 满帧且稳定时不误报 Critical。
                usage = frameMilliseconds > _frameBudgetMilliseconds
                    ? (frameMilliseconds - _frameBudgetMilliseconds) / _frameBudgetMilliseconds
                    : 0f;
                usage = usage > 1f ? 1f : usage;
            }
            else
            {
                usage = frameMilliseconds / _frameBudgetMilliseconds;
                usage = usage < 0f ? 0f : (usage > 1f ? 1f : usage);
            }

            sample = new CpuSample(usage, frameMilliseconds);
            return true;
        }

        /// <summary>
        /// 释放 Profiler 记录器。由启动入口在退出播放模式时调用，重复调用是空操作。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_recorderStarted)
            {
                _mainThreadRecorder.Dispose();
                _recorderStarted = false;
            }
        }

        /// <summary>
        /// 从 <see cref="FrameTimingManager"/> 取最新一帧的 CPU 耗时。只读，不分配。
        /// </summary>
        /// <param name="frameMilliseconds">成功时写入毫秒数。</param>
        /// <returns>取到大于 0 的耗时时返回 true。</returns>
        private bool TryGetCpuFrameTime(out float frameMilliseconds)
        {
            frameMilliseconds = 0f;
            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings((uint)_timings.Length, _timings);
            if (count == 0u)
            {
                return false;
            }

            double cpuFrameTime = _timings[0].cpuFrameTime;
            if (cpuFrameTime <= 0d)
            {
                return false;
            }

            frameMilliseconds = (float)cpuFrameTime;
            return true;
        }
    }
}
