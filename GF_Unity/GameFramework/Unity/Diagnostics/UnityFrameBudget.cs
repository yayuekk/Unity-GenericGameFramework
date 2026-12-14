using UnityEngine;

namespace GameFramework.Unity.Diagnostics
{
    /// <summary>
    /// 帧预算解析，位于 Unity 层 Diagnostics 目录。只供 Unity 采样器使用，把
    /// 显式传入的毫秒换算成最终预算：显式值优先，其次是 <see cref="Application.targetFrameRate"/>，
    /// 再次是垂直同步下的屏幕刷新率，最后退回 60 FPS。纯计算，不分配，主线程调用。
    /// </summary>
    internal static class UnityFrameBudget
    {
        /// <summary>
        /// 解析帧预算毫秒数。显式值大于 0 时直接使用，不做平台查询。
        /// </summary>
        /// <param name="explicitMilliseconds">调用方指定的预算毫秒数；小于等于 0 表示自动解析。</param>
        /// <returns>大于 0 的帧预算毫秒数。</returns>
        internal static float Resolve(float explicitMilliseconds)
        {
            if (explicitMilliseconds > 0f)
            {
                return explicitMilliseconds;
            }

            int targetFrameRate = Application.targetFrameRate;
            if (targetFrameRate > 0)
            {
                return 1000f / targetFrameRate;
            }

            if (QualitySettings.vSyncCount > 0)
            {
                double refreshRate = Screen.currentResolution.refreshRateRatio.value;
                if (refreshRate > 0d)
                {
                    return (float)(1000d / refreshRate);
                }
            }

            return 1000f / 60f;
        }
    }
}
