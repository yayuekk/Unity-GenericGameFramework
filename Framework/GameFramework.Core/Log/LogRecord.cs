using System;

namespace GameFramework.Logging
{
    /// <summary>
    /// 一条待输出日志的只读快照，位于 Core。由 <see cref="LogSystem"/> 在过滤通过后创建，
    /// 以 <c>in</c> 参数传给附加器，存放在栈上，不产生堆分配。
    /// 附加器不得缓存 <see cref="Message"/> 之外的引用；需要延长寿命时由附加器自行复制。
    /// </summary>
    public readonly struct LogRecord
    {
        /// <summary>本条日志的级别。附加器按它选择控制台方法或颜色。</summary>
        public LogLevel Level { get; }

        /// <summary>产生本条日志的通道。通道由 <see cref="LogChannelRegistry"/> 创建并长期持有。</summary>
        public LogChannel Channel { get; }

        /// <summary>已构造好的消息文本。由调用方传入，<see cref="LogSystem"/> 不负责释放。</summary>
        public string Message { get; }

        /// <summary>UTC 时间戳，单位是 <see cref="DateTime.Ticks"/>。附加器按需格式化。</summary>
        public long TimestampUtcTicks { get; }

        /// <summary>写入线程的托管线程 id，用于排查跨线程日志。</summary>
        public int ManagedThreadId { get; }

        /// <summary>级别对应的默认颜色。值类型读取，不分配。</summary>
        public LogColor Color
        {
            get { return LogColors.ForLevel(Level); }
        }

        /// <summary>UTC 时间戳的结构体形式，供附加器格式化。值类型，不分配。</summary>
        public DateTime TimestampUtc
        {
            get { return new DateTime(TimestampUtcTicks, DateTimeKind.Utc); }
        }

        /// <summary>
        /// 创建一条日志快照。通常只由 <see cref="LogSystem"/> 调用；自定义附加器和测试也可以构造。
        /// </summary>
        /// <param name="level">日志级别，不应为 <see cref="LogLevel.Off"/>。</param>
        /// <param name="channel">来源通道，不得为 null。</param>
        /// <param name="message">消息文本，不得为 null。所有权仍属于调用方，附加器不释放。</param>
        /// <param name="timestampUtcTicks">UTC 时间戳，单位是 <see cref="DateTime.Ticks"/>。</param>
        /// <param name="managedThreadId">写入线程的托管线程 id。</param>
        public LogRecord(
            LogLevel level,
            LogChannel channel,
            string message,
            long timestampUtcTicks,
            int managedThreadId)
        {
            Level = level;
            Channel = channel;
            Message = message;
            TimestampUtcTicks = timestampUtcTicks;
            ManagedThreadId = managedThreadId;
        }
    }
}
