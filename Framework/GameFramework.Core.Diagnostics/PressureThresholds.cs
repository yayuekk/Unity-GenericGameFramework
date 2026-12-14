using System;

namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 单个指标的压力阈值，位于 Core.Diagnostics。保存 Elevated、High、Critical 三个比值，
    /// 由 <see cref="PerformanceMonitor"/> 用的 <see cref="PerformanceThresholds"/> 组合。
    /// <para>
    /// 值类型，默认实例（三个字段都为 0）表示未配置阈值，此时 <see cref="Classify"/> 始终返回
    /// <see cref="PerformancePressure.Normal"/>，不会因为零值误报 Critical。
    /// 正常构造会校验 <c>0 &lt;= Elevated &lt; High &lt; Critical</c>。
    /// </para>
    /// </summary>
    public readonly struct PressureThresholds
    {
        /// <summary>创建一组单调递增的阈值。构造期分配零字节。</summary>
        /// <param name="elevated">Elevated 的下界，必须大于等于 0。</param>
        /// <param name="high">High 的下界，必须大于 <paramref name="elevated"/>。</param>
        /// <param name="critical">Critical 的下界，必须大于 <paramref name="high"/>。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// 任一值为 NaN，或顺序不是 <c>0 &lt;= elevated &lt; high &lt; critical</c>。
        /// </exception>
        public PressureThresholds(float elevated, float high, float critical)
        {
            if (float.IsNaN(elevated) || float.IsNaN(high) || float.IsNaN(critical)
                || elevated < 0f || high <= elevated || critical <= high)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(elevated),
                    "压力阈值必须满足 0 <= elevated < high < critical。");
            }

            Elevated = elevated;
            High = high;
            Critical = critical;
        }

        /// <summary>Elevated 的下界。未配置阈值的默认实例为 0。</summary>
        public float Elevated { get; }

        /// <summary>High 的下界。未配置阈值的默认实例为 0。</summary>
        public float High { get; }

        /// <summary>Critical 的下界。未配置阈值的默认实例为 0。</summary>
        public float Critical { get; }

        /// <summary>
        /// 把比值分成四级。未配置阈值（<see cref="Critical"/> 小于等于 0）时始终返回
        /// <see cref="PerformancePressure.Normal"/>；配置后，负数、NaN 返回
        /// <see cref="PerformancePressure.Unknown"/>。
        /// </summary>
        /// <param name="value">指标比值，通常是 0..1。</param>
        /// <returns>对应的压力等级。</returns>
        public PerformancePressure Classify(float value)
        {
            if (Critical <= 0f)
            {
                return PerformancePressure.Normal;
            }

            if (float.IsNaN(value) || value < 0f)
            {
                return PerformancePressure.Unknown;
            }

            if (value >= Critical)
            {
                return PerformancePressure.Critical;
            }

            if (value >= High)
            {
                return PerformancePressure.High;
            }

            if (value >= Elevated)
            {
                return PerformancePressure.Elevated;
            }

            return PerformancePressure.Normal;
        }
    }
}
