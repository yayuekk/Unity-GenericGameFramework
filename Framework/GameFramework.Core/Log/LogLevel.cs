namespace GameFramework.Logging
{
    /// <summary>
    /// 日志级别，位于 Core。数值越大越严重，过滤器和附加器按数值比较。
    /// 该枚举只作为方法参数和阈值使用，不做字典键，也不装箱进集合。
    /// </summary>
    public enum LogLevel
    {
        /// <summary>开发期诊断信息，默认颜色为蓝色。发布包通常关闭。</summary>
        Debug = 0,

        /// <summary>正常运行信息，默认颜色为绿色。</summary>
        Info = 1,

        /// <summary>可恢复的异常情况，默认颜色为橙色。</summary>
        Warning = 2,

        /// <summary>功能失败但仍可继续运行，默认颜色为红色。</summary>
        Error = 3,

        /// <summary>进程无法继续运行的严重错误，默认颜色为粉色。</summary>
        Fatal = 4,

        /// <summary>
        /// 关闭阈值。只用于过滤器的最低级别，不用于写日志。
        /// 作为 <see cref="LogFilter.MinimumLevel"/> 时表示全部静音。
        /// </summary>
        Off = 5
    }
}
