using System;

namespace GameFramework.Time
{
    /// <summary>
    /// 宿主时钟端口，位于 Core。由 Unity 层、服务器宿主或自检程序实现，在每一个主拍由
    /// <see cref="TimeSystem.Tick()"/> 读取一次，Core 不直接访问 <c>UnityEngine.Time</c> 或系统时钟。
    /// <para>
    /// 线程：只在主拍读取，实现里不要阻塞。两个成员都不允许分配。
    /// </para>
    /// <para>
    /// <see cref="DeltaSeconds"/> 是这一拍的游戏时间增量，宿主可以按暂停、慢动作等规则缩放；
    /// 暂停玩法时返回 0。<see cref="UtcNow"/> 是用于整分、整点、整天边界的墙上时钟，必须是 UTC。
    /// </para>
    /// </summary>
    public interface ITimeSource
    {
        /// <summary>
        /// 当前 UTC 时间，用于判断整分、整点、整天是否跨过。由宿主提供，不归框架所有。
        /// </summary>
        DateTime UtcNow { get; }

        /// <summary>
        /// 距离上一次读取的游戏时间增量，单位为秒，通常大于等于 0。宿主暂停时返回 0。
        /// 同一个主拍只读取一次，时钟跳变或回拨由 <see cref="TimeSystem"/> 负责处理。
        /// </summary>
        double DeltaSeconds { get; }
    }
}
