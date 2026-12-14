namespace GameFramework.Diagnostics
{
    /// <summary>
    /// <see cref="PerformancePressure"/> 的映射帮助方法，位于 Core.Diagnostics。
    /// 只做纯计算，不读历史、不改变状态，可以在主拍或冷路径直接调用。
    /// </summary>
    public static class PerformancePressureExtensions
    {
        /// <summary>
        /// 把压力等级映射成业务可以直接乘的预算系数：<see cref="PerformancePressure.Normal"/> 和
        /// <see cref="PerformancePressure.Unknown"/> 为 1，<see cref="PerformancePressure.Elevated"/> 为 0.7，
        /// <see cref="PerformancePressure.High"/> 为 0.4，<see cref="PerformancePressure.Critical"/> 为 0.15。
        /// 只给系数，不替业务决定削减哪些工作。
        /// </summary>
        /// <param name="pressure">要映射的压力等级。</param>
        /// <returns>0.15 到 1 之间的系数。</returns>
        public static float ToBudgetFactor(this PerformancePressure pressure)
        {
            switch (pressure)
            {
                case PerformancePressure.Critical:
                    return 0.15f;
                case PerformancePressure.High:
                    return 0.4f;
                case PerformancePressure.Elevated:
                    return 0.7f;
                default:
                    return 1f;
            }
        }
    }
}
