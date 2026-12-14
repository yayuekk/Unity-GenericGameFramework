using System;
using System.Globalization;
using System.IO;

namespace GameFramework.Logging
{
    /// <summary>
    /// 控制台附加器，位于 Core，只依赖 BCL，用于服务器和开发期命令行调试。
    /// 按级别给整行上色：Debug 蓝、Info 绿、Warning 橙、Error 红、Fatal 粉。
    /// 由宿主在启动期创建并注册，属于启动期长生命分配；改写一次输出，不做缓冲。
    /// <para>
    /// 线程：<see cref="LogSystem"/> 已在锁内调用；本类型再加自己的锁，支持直接调用和刷新。
    /// 控制台输出属于 IO 冷路径，允许每次产生时间戳等字符串分配。
    /// </para>
    /// </summary>
    public sealed class ConsoleLogAppender : LogAppenderBase
    {
        /// <summary>ANSI 重置码，输出完一行后恢复默认颜色。</summary>
        private const string AnsiReset = "\u001b[0m";

        /// <summary>保护输出目标的锁，避免直接调用时多线程交错。</summary>
        private readonly object _sync;

        /// <summary>输出目标。默认取构造时的 <see cref="Console.Out"/>，由宿主持有。</summary>
        private readonly TextWriter _writer;

        /// <summary>是否输出 ANSI 颜色。输出被重定向时自动关闭。</summary>
        private readonly bool _useAnsiColor;

        /// <summary>是否输出本地时间。</summary>
        private readonly bool _includeTimestamp;

        /// <summary>是否输出托管线程 id。</summary>
        private readonly bool _includeThreadId;

        /// <summary>Debug 颜色的 ANSI 前缀。构造时生成一次，输出时复用。</summary>
        private readonly string _debugColorCode;

        /// <summary>Info 颜色的 ANSI 前缀。构造时生成一次，输出时复用。</summary>
        private readonly string _infoColorCode;

        /// <summary>Warning 颜色的 ANSI 前缀。构造时生成一次，输出时复用。</summary>
        private readonly string _warningColorCode;

        /// <summary>Error 颜色的 ANSI 前缀。构造时生成一次，输出时复用。</summary>
        private readonly string _errorColorCode;

        /// <summary>Fatal 颜色的 ANSI 前缀。构造时生成一次，输出时复用。</summary>
        private readonly string _fatalColorCode;

        /// <summary>
        /// 创建控制台附加器。
        /// </summary>
        /// <param name="minimumLevel">本附加器接受的最低级别，默认 Debug。</param>
        /// <param name="useAnsiColor">是否输出 ANSI 24 位颜色。输出重定向时自动关闭。</param>
        /// <param name="includeTimestamp">是否在行首输出本地时间。</param>
        /// <param name="includeThreadId">是否在通道后输出托管线程 id。</param>
        /// <param name="writer">输出目标。null 表示 <see cref="Console.Out"/>，所有权仍属于调用方。</param>
        public ConsoleLogAppender(
            LogLevel minimumLevel = LogLevel.Debug,
            bool useAnsiColor = true,
            bool includeTimestamp = true,
            bool includeThreadId = false,
            TextWriter? writer = null)
            : base(minimumLevel)
        {
            _sync = new object();
            _writer = writer ?? Console.Out;
            _useAnsiColor = useAnsiColor && (writer != null || !Console.IsOutputRedirected);
            _includeTimestamp = includeTimestamp;
            _includeThreadId = includeThreadId;
            _debugColorCode = BuildAnsiColor(LogColors.Debug);
            _infoColorCode = BuildAnsiColor(LogColors.Info);
            _warningColorCode = BuildAnsiColor(LogColors.Warning);
            _errorColorCode = BuildAnsiColor(LogColors.Error);
            _fatalColorCode = BuildAnsiColor(LogColors.Fatal);
        }

        /// <summary>
        /// 写一行彩色日志。由 <see cref="LogSystem"/> 在锁内调用。
        /// </summary>
        /// <param name="record">日志快照，只在本次调用期间有效。</param>
        protected override void AppendCore(in LogRecord record)
        {
            lock (_sync)
            {
                if (_useAnsiColor)
                {
                    _writer.Write(GetColorCode(record.Level));
                }

                if (_includeTimestamp)
                {
                    _writer.Write('[');
                    _writer.Write(FormatTimestamp(record.TimestampUtcTicks));
                    _writer.Write("] ");
                }

                _writer.Write('[');
                _writer.Write(GetLevelText(record.Level));
                _writer.Write("] [");
                _writer.Write(record.Channel.Name);
                if (_includeThreadId)
                {
                    _writer.Write(" #");
                    _writer.Write(record.ManagedThreadId.ToString(CultureInfo.InvariantCulture));
                }

                _writer.Write("] ");
                _writer.Write(record.Message);
                if (_useAnsiColor)
                {
                    _writer.Write(AnsiReset);
                }

                _writer.WriteLine();
            }
        }

        /// <summary>
        /// 刷新输出目标。
        /// </summary>
        public override void Flush()
        {
            lock (_sync)
            {
                _writer.Flush();
            }
        }

        /// <summary>
        /// 取级别对应的缓存颜色前缀。未启用颜色时返回空字符串。
        /// </summary>
        /// <param name="level">日志级别。</param>
        /// <returns>ANSI 颜色前缀或空字符串。</returns>
        private string GetColorCode(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Debug:
                    return _debugColorCode;
                case LogLevel.Info:
                    return _infoColorCode;
                case LogLevel.Warning:
                    return _warningColorCode;
                case LogLevel.Error:
                    return _errorColorCode;
                case LogLevel.Fatal:
                    return _fatalColorCode;
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// 取级别的固定文本。返回编译期常量字符串，不分配。
        /// </summary>
        /// <param name="level">日志级别。</param>
        /// <returns>级别名。</returns>
        private static string GetLevelText(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Debug:
                    return "Debug";
                case LogLevel.Info:
                    return "Info";
                case LogLevel.Warning:
                    return "Warning";
                case LogLevel.Error:
                    return "Error";
                case LogLevel.Fatal:
                    return "Fatal";
                default:
                    return "Unknown";
            }
        }

        /// <summary>
        /// 把 UTC tick 转成本地时间文本。控制台 IO 属冷路径，允许分配。
        /// </summary>
        /// <param name="utcTicks">UTC 时间戳，单位是 <see cref="DateTime.Ticks"/>。</param>
        /// <returns>HH:mm:ss.fff 格式的本地时间。</returns>
        private static string FormatTimestamp(long utcTicks)
        {
            return new DateTime(utcTicks, DateTimeKind.Utc)
                .ToLocalTime()
                .ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 生成 ANSI 24 位前景色前缀。只在构造时调用一次。
        /// </summary>
        /// <param name="color">颜色。值类型。</param>
        /// <returns>形如 <c>\u001b[38;2;R;G;Bm</c> 的前缀。</returns>
        private static string BuildAnsiColor(LogColor color)
        {
            return string.Concat(
                "\u001b[38;2;",
                color.R.ToString(CultureInfo.InvariantCulture),
                ";",
                color.G.ToString(CultureInfo.InvariantCulture),
                ";",
                color.B.ToString(CultureInfo.InvariantCulture),
                "m");
        }
    }
}
