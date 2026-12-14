using System;

namespace GameFramework.Time
{
    /// <summary>
    /// 时间边界监听器，位于 Core。由业务实现并在启动期通过 <see cref="TimeSystem.Subscribe"/> 订阅，
    /// 每次跨过整分、整点或整天时在 <see cref="TimeSystem.Tick()"/> 的主拍里回调。
    /// <para>
    /// 线程：只在主拍调用。回调里可以订阅、取消订阅或创建计时器，不要递归调用
    /// <see cref="TimeSystem.Tick()"/>，也不要阻塞主线程。
    /// </para>
    /// <para>
    /// 回调抛出的异常由 <see cref="TimeSystem"/> 捕获并写 Error 日志，其他监听器继续收到通知。
    /// 同一个监听器同时订阅了多种边界、且一次 Tick 跨过多种边界时，会收到多次回调。
    /// </para>
    /// </summary>
    public interface ITimeBoundaryListener
    {
        /// <summary>
        /// 跨过一种时间边界时调用一次。一次 Tick 跨过多条同类边界时只回调一次，传入最近的那条边界时间。
        /// </summary>
        /// <param name="kind">本次跨过的边界种类，不会是 <see cref="TimeBoundaryKind.None"/>。</param>
        /// <param name="utcBoundaryTime">最近一条边界对应的 UTC 时间，例如整分事件传入分钟数对齐的时间。</param>
        void OnTimeBoundary(TimeBoundaryKind kind, DateTime utcBoundaryTime);
    }
}
