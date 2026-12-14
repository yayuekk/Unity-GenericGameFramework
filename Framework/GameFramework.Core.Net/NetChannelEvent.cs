using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 一条通道生命周期事件，位于 Core.Net。连接、断开和错误都由 IO 线程产生，
    /// 进入分发器后在主拍交给监听器。
    /// <para>
    /// 寿命与分配：连接和断开属于冷路径，每次创建一个实例；监听器不得在回调之后继续持有。
    /// </para>
    /// </summary>
    public sealed class NetChannelEvent
    {
        /// <summary>
        /// 创建通道事件。由通道和分发器在状态变化时调用。
        /// </summary>
        /// <param name="kind">事件类型。</param>
        /// <param name="channel">通道类型。</param>
        /// <param name="connectionId">通道实例编号。</param>
        /// <param name="error">错误对象，可为 null。本类型只保存引用，不释放。</param>
        /// <param name="detail">补充说明，可为 null。本类型只保存引用，不释放。</param>
        public NetChannelEvent(
            NetChannelEventKind kind,
            NetChannelKind channel,
            int connectionId,
            Exception? error = null,
            string? detail = null)
        {
            Kind = kind;
            Channel = channel;
            ConnectionId = connectionId;
            Error = error;
            Detail = detail;
        }

        /// <summary>事件类型。</summary>
        public NetChannelEventKind Kind { get; }

        /// <summary>通道类型。</summary>
        public NetChannelKind Channel { get; }

        /// <summary>通道实例编号。</summary>
        public int ConnectionId { get; }

        /// <summary>错误对象；不是错误事件时为 null。监听器不得释放它。</summary>
        public Exception? Error { get; }

        /// <summary>补充说明；没有补充说明时为 null。</summary>
        public string? Detail { get; }
    }
}
