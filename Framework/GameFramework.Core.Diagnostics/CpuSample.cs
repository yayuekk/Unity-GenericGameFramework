namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 一次 CPU 采样结果，位于 Core.Diagnostics。由宿主实现的 <see cref="ICpuSampler"/> 填写，
    /// 值类型，不持有任何资源。
    /// </summary>
    public readonly struct CpuSample
    {
        /// <summary>创建一次 CPU 采样。构造期分配零字节。</summary>
        /// <param name="usage">
        /// 相对占用率。Unity 填主线程帧耗时 ÷ 帧预算（0..1）；服务器填按逻辑核数归一化的
        /// 进程 CPU 利用率（通常 0..1）。未知时填 0，并让采样器返回 false。
        /// </param>
        /// <param name="frameMilliseconds">主线程一帧的 CPU 耗时，毫秒；宿主拿不到时填 0。</param>
        public CpuSample(float usage, float frameMilliseconds)
        {
            Usage = usage;
            FrameMilliseconds = frameMilliseconds;
        }

        /// <summary>相对占用率。0 表示空闲；服务器按逻辑核数归一化，通常 0..1。</summary>
        public float Usage { get; }

        /// <summary>主线程帧耗时，毫秒。宿主拿不到时为 0。</summary>
        public float FrameMilliseconds { get; }
    }
}
