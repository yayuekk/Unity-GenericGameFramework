namespace GameFramework.Logging
{
    /// <summary>
    /// 日志输出端口，位于 Core，由宿主实现。Unity 层实现写 <c>UnityEngine.Debug</c>，
    /// 服务器实现写控制台或滚动文件；Core 只认这个接口。
    /// 实例由宿主创建并注册到 <see cref="LogSystem"/>，通常随进程存活，属于启动期长生命分配。
    /// <para>
    /// 线程：<see cref="LogSystem"/> 在自己的锁内调用本接口，附加器不需要额外加锁。
    /// 禁止在 <see cref="Append"/> 里反向调用同一个 <see cref="LogSystem"/>，否则会死锁。
    /// 实现不得把异常抛给调用方；<see cref="LogSystem"/> 会捕获并计入失败计数。
    /// </para>
    /// </summary>
    public interface ILogAppender
    {
        /// <summary>
        /// 本附加器接受的最低级别。低于该级别的记录不会被 <see cref="Append"/>。
        /// </summary>
        LogLevel MinimumLevel { get; }

        /// <summary>
        /// 查询本附加器是否处理该级别。由 <see cref="LogSystem"/> 在锁内调用。
        /// </summary>
        /// <param name="level">要查询的级别。</param>
        /// <returns>级别不低于 <see cref="MinimumLevel"/> 且不是 <see cref="LogLevel.Off"/> 时返回 true。</returns>
        bool IsEnabled(LogLevel level);

        /// <summary>
        /// 输出一条已经通过全局过滤的日志。由 <see cref="LogSystem"/> 在锁内调用。
        /// </summary>
        /// <param name="record">日志快照，只在本次调用期间有效，附加器不得长期持有。</param>
        void Append(in LogRecord record);

        /// <summary>
        /// 把附加器内部缓冲写到目标。由 <see cref="LogSystem.Flush"/> 或退出流程调用。
        /// </summary>
        void Flush();
    }
}
