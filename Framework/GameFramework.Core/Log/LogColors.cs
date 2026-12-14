namespace GameFramework.Logging
{
    /// <summary>
    /// 默认日志级别配色，位于 Core。颜色是编译期常量语义的静态只读字段，
    /// 进程启动时初始化一次并一直持有，运行期不分配。
    /// 宿主附加器只读取这些值，不修改。
    /// </summary>
    public static class LogColors
    {
        /// <summary>Debug 级别：蓝色。</summary>
        public static readonly LogColor Debug = new LogColor(33, 150, 243);

        /// <summary>Info 级别：绿色。</summary>
        public static readonly LogColor Info = new LogColor(0, 200, 83);

        /// <summary>Warning 级别：橙色。</summary>
        public static readonly LogColor Warning = new LogColor(255, 152, 0);

        /// <summary>Error 级别：红色。</summary>
        public static readonly LogColor Error = new LogColor(244, 67, 54);

        /// <summary>Fatal 级别：粉色。</summary>
        public static readonly LogColor Fatal = new LogColor(255, 64, 129);

        /// <summary>
        /// 取级别对应的默认颜色。
        /// </summary>
        /// <param name="level">日志级别。<see cref="LogLevel.Off"/> 或非法值返回默认透明色。</param>
        /// <returns>级别颜色。值类型，不分配。</returns>
        public static LogColor ForLevel(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Debug:
                    return Debug;
                case LogLevel.Info:
                    return Info;
                case LogLevel.Warning:
                    return Warning;
                case LogLevel.Error:
                    return Error;
                case LogLevel.Fatal:
                    return Fatal;
                default:
                    return default;
            }
        }
    }
}
