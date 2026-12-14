using System;

namespace GameFramework.Cache
{
    /// <summary>
    /// 单个缓存条目的过期设置，位于 Core。由调用方在 <see cref="LruCache{TKey, TValue}.Set(TKey, TValue, in CacheEntryOptions)"/>
    /// 时按值传入，缓存只读这一份拷贝。值类型，不分配。
    /// <para>
    /// 两个时长互相独立：绝对时长从写入时开始算，写入后不再延长；滑动时长从最后一次命中开始算，
    /// 每次命中重算。两者同时给时，任意一个到期就移除。取 0 表示该维度不设过期。
    /// </para>
    /// </summary>
    public readonly struct CacheEntryOptions
    {
        /// <summary>创建一个带绝对时长和滑动时长的过期设置。构造属于冷路径，不分配。</summary>
        /// <param name="timeToLiveSeconds">绝对存活秒数，从写入时算；必须为有限非负数，0 表示不按绝对时长过期。</param>
        /// <param name="slidingSeconds">滑动存活秒数，从最后一次命中算；必须为有限非负数，0 表示不按滑动时长过期。</param>
        /// <exception cref="ArgumentOutOfRangeException">任一时长为负数、NaN 或无穷大。</exception>
        public CacheEntryOptions(double timeToLiveSeconds, double slidingSeconds)
        {
            Validate(timeToLiveSeconds, nameof(timeToLiveSeconds));
            Validate(slidingSeconds, nameof(slidingSeconds));
            TimeToLiveSeconds = timeToLiveSeconds;
            SlidingSeconds = slidingSeconds;
        }

        /// <summary>不过期的默认设置，两个时长都是 0。</summary>
        public static CacheEntryOptions None
        {
            get { return default; }
        }

        /// <summary>绝对存活秒数，从写入时开始算；0 表示不按绝对时长过期。</summary>
        public double TimeToLiveSeconds { get; }

        /// <summary>滑动存活秒数，从最后一次命中开始算；0 表示不按滑动时长过期。</summary>
        public double SlidingSeconds { get; }

        /// <summary>两个时长是否都为 0，即条目不会因时间被移除。</summary>
        public bool IsEmpty
        {
            get { return TimeToLiveSeconds == 0 && SlidingSeconds == 0; }
        }

        /// <summary>创建只带绝对时长的过期设置。</summary>
        /// <param name="seconds">从写入时开始算的存活秒数，必须为有限非负数。</param>
        /// <returns>只设置 <see cref="TimeToLiveSeconds"/> 的过期设置。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 为负数、NaN 或无穷大。</exception>
        public static CacheEntryOptions FromSeconds(double seconds)
        {
            return new CacheEntryOptions(seconds, 0);
        }

        /// <summary>创建只带滑动时长的过期设置。</summary>
        /// <param name="seconds">从最后一次命中开始算的存活秒数，必须为有限非负数。</param>
        /// <returns>只设置 <see cref="SlidingSeconds"/> 的过期设置。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 为负数、NaN 或无穷大。</exception>
        public static CacheEntryOptions Sliding(double seconds)
        {
            return new CacheEntryOptions(0, seconds);
        }

        /// <summary>校验时长是有限非负数，负数、NaN 和无穷大都视为调用方写错。</summary>
        /// <param name="seconds">待校验的秒数。</param>
        /// <param name="paramName">抛出异常时报告的参数名。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 为负数、NaN 或无穷大。</exception>
        private static void Validate(double seconds, string paramName)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            {
                throw new ArgumentOutOfRangeException(paramName, "缓存时长必须是有限的非负数。");
            }
        }
    }
}
