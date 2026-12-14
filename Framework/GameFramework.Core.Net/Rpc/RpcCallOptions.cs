using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 单次 RPC 调用选项，位于 Core.Net。默认结构体表示使用客户端的默认超时；
    /// 带超时的调用在本地计时，到期后主动取消并回调 <see cref="RpcStatus.DeadlineExceeded"/>。
    /// <para>
    /// 寿命与分配：只读结构体，不分配。由调用方在发起调用时按值传入。
    /// </para>
    /// </summary>
    public readonly struct RpcCallOptions
    {
        /// <summary>使用客户端默认超时的选项。</summary>
        public static RpcCallOptions Default
        {
            get { return default; }
        }

        /// <summary>
        /// 创建带超时的调用选项。
        /// </summary>
        /// <param name="timeoutSeconds">超时秒数，必须大于等于 0；0 表示不覆盖客户端默认超时。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeoutSeconds"/> 为负数、NaN 或无穷大。</exception>
        public RpcCallOptions(double timeoutSeconds)
        {
            if (double.IsNaN(timeoutSeconds) || double.IsInfinity(timeoutSeconds) || timeoutSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds), "RPC 调用超时秒数必须是有限的非负数。");
            }

            TimeoutSeconds = timeoutSeconds;
        }

        /// <summary>超时秒数，0 表示使用客户端默认超时。</summary>
        public double TimeoutSeconds { get; }

        /// <summary>是否覆盖客户端默认超时。</summary>
        public bool HasTimeout
        {
            get { return TimeoutSeconds > 0; }
        }
    }
}
