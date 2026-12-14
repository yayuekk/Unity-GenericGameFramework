using GameFramework.Diagnostics;
using UnityEngine;

namespace GameFramework.Unity.Diagnostics
{
    /// <summary>
    /// Unity GPU 采样器，位于 Unity 层。实现 Core.Diagnostics 的 <see cref="IGpuSampler"/>，
    /// 用 <see cref="FrameTimingManager"/> 读取最新一帧的 GPU 耗时，换算成帧预算占用率。
    /// <para>
    /// 平台不开放帧计时（<see cref="FrameTimingManager.IsFeatureEnabled"/> 为 false）时，
    /// <see cref="IsSupported"/> 返回 false，压力记为 Unknown，不把它当成零压力。
    /// 没有 GPU 的专用服务器宿主应直接不注册这个采样器。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="GameFramework.Unity.Host.UnityRuntimeBootstrap"/> 在启动时创建，属于启动期长生命分配；
    /// <see cref="FrameTiming"/> 数组在这里分配一次。由主线程调用，不使用锁，没有需要释放的原生资源。
    /// </para>
    /// </summary>
    public sealed class UnityGpuSampler : IGpuSampler
    {
        /// <summary>主线程帧预算毫秒数，用于把 GPU 耗时换算成占用率。</summary>
        private readonly float _frameBudgetMilliseconds;

        /// <summary>读取最新帧耗时的缓冲区。构造时分配，之后复用。</summary>
        private readonly FrameTiming[] _timings;

        /// <summary>平台是否开放帧计时。构造时查询一次。</summary>
        private readonly bool _supported;

        /// <summary>
        /// 创建 GPU 采样器。
        /// </summary>
        /// <param name="frameBudgetMilliseconds">
        /// 帧预算毫秒数；小于等于 0 时按目标帧率、垂直同步刷新率或 60 FPS 自动解析。
        /// </param>
        public UnityGpuSampler(float frameBudgetMilliseconds = 0f)
        {
            _frameBudgetMilliseconds = UnityFrameBudget.Resolve(frameBudgetMilliseconds);
            _timings = new FrameTiming[3];
            _supported = FrameTimingManager.IsFeatureEnabled();
        }

        /// <summary>当前平台是否能提供 GPU 帧耗时。无数据时调用方应把压力当成 Unknown。</summary>
        public bool IsSupported
        {
            get { return _supported; }
        }

        /// <summary>构造时使用的帧预算毫秒数，供诊断和画曲线使用。</summary>
        public float FrameBudgetMilliseconds
        {
            get { return _frameBudgetMilliseconds; }
        }

        /// <summary>
        /// 读取一次 GPU 占用。主线程调用；没有有效 GPU 帧耗时时返回 false，不抛异常。
        /// 缓冲区由本类型持有，调用方不需要释放任何东西。
        /// </summary>
        /// <param name="sample">成功时写入占用率和 GPU 帧耗时；失败时写入默认值。</param>
        /// <returns>取到大于 0 的 GPU 帧耗时时返回 true。</returns>
        public bool TryGetSample(out GpuSample sample)
        {
            sample = default;
            if (!_supported)
            {
                return false;
            }

            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings((uint)_timings.Length, _timings);
            if (count == 0u)
            {
                return false;
            }

            double gpuFrameTime = _timings[0].gpuFrameTime;
            if (gpuFrameTime <= 0d)
            {
                return false;
            }

            float frameMilliseconds = (float)gpuFrameTime;
            float usage = frameMilliseconds / _frameBudgetMilliseconds;
            usage = usage < 0f ? 0f : (usage > 1f ? 1f : usage);
            sample = new GpuSample(usage, frameMilliseconds);
            return true;
        }
    }
}
