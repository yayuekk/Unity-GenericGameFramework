using System;

namespace GameFramework.Timer
{
    /// <summary>
    /// 计时器的固定间隔类型，位于 Core。由 <see cref="TimerSystem.Schedule(TimerType, int, ITimerListener)"/> 使用，决定每次回调之间的时间。
    /// 间隔是固定的整秒、整分或整时，不支持自定义倍数；需要别的间隔时使用多个计时器组合。
    /// </summary>
    public enum TimerType
    {
        /// <summary>按秒计时，间隔 1 秒。</summary>
        Second = 0,

        /// <summary>按分计时，间隔 60 秒。</summary>
        Minute = 1,

        /// <summary>按小时计时，间隔 3600 秒。</summary>
        Hour = 2,
    }
}
