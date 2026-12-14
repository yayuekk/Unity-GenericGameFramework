using System;

namespace GameFramework.Time
{
    /// <summary>
    /// 时间边界种类，位于 Core。由 <see cref="TimeSystem.Subscribe"/> 使用，可以同时订阅多种边界。
    /// 边界按 <see cref="TimeSystem"/> 读取到的 UTC 时间判断，不使用本机时区。
    /// </summary>
    [Flags]
    public enum TimeBoundaryKind
    {
        /// <summary>不订阅任何边界。传给 <see cref="TimeSystem.Subscribe"/> 时视为非法参数。</summary>
        None = 0,

        /// <summary>整分边界，即 UTC 秒数为 0 的那一刻。</summary>
        Minute = 1,

        /// <summary>整点边界，即 UTC 分钟和秒数都为 0 的那一刻。</summary>
        Hour = 2,

        /// <summary>整天边界，即 UTC 0 点 0 分 0 秒。</summary>
        Day = 4,

        /// <summary>同时订阅整分、整点、整天三种边界。</summary>
        All = Minute | Hour | Day,
    }
}
