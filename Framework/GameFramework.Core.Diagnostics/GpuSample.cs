namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 一次 GPU 采样结果，位于 Core.Diagnostics。由宿主实现的 <see cref="IGpuSampler"/> 填写，
    /// 值类型，不持有任何资源。
    /// </summary>
    public readonly struct GpuSample
    {
        /// <summary>创建一次 GPU 采样。构造期分配零字节。</summary>
        /// <param name="usage">GPU 帧耗时 ÷ 帧预算，通常是 0..1；未知时填 0，并让采样器返回 false。</param>
        /// <param name="frameMilliseconds">GPU 一帧的耗时，毫秒；未知时填 0。</param>
        public GpuSample(float usage, float frameMilliseconds)
        {
            Usage = usage;
            FrameMilliseconds = frameMilliseconds;
        }

        /// <summary>GPU 帧耗时 ÷ 帧预算。无 GPU 数据的宿主不应产生采样结果。</summary>
        public float Usage { get; }

        /// <summary>GPU 帧耗时，毫秒。未知时为 0。</summary>
        public float FrameMilliseconds { get; }
    }
}
