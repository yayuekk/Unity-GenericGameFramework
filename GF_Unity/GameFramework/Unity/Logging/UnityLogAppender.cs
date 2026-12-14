using System.Globalization;
using GameFramework.Logging;
using UnityEngine;

namespace GameFramework.Unity.Logging
{
    /// <summary>
    /// Unity 控制台附加器，位于 Unity 层。实现 Core 的 <see cref="ILogAppender"/>，
    /// 把 <see cref="LogRecord"/> 转成 <see cref="Debug"/> 调用，并用富文本按级别给整行着色：
    /// Debug 蓝、Info 绿、Warning 橙、Error 红、Fatal 粉。
    /// 由 Unity 入口在启动时创建并注册，随 Runtime 存活，属于启动期长生命分配。
    /// <para>
    /// 线程：必须在 Unity 主线程调用。<see cref="LogSystem"/> 只串行化附加器，不保证
    /// Unity API 的线程安全；IO 或工作线程的日志应先在 Runtime 的主线程邮筒排队。
    /// </para>
    /// </summary>
    public sealed class UnityLogAppender : LogAppenderBase
    {
        /// <summary>Debug 颜色的十六进制文本。构造时生成一次。</summary>
        private readonly string _debugColor;

        /// <summary>Info 颜色的十六进制文本。构造时生成一次。</summary>
        private readonly string _infoColor;

        /// <summary>Warning 颜色的十六进制文本。构造时生成一次。</summary>
        private readonly string _warningColor;

        /// <summary>Error 颜色的十六进制文本。构造时生成一次。</summary>
        private readonly string _errorColor;

        /// <summary>Fatal 颜色的十六进制文本。构造时生成一次。</summary>
        private readonly string _fatalColor;

        /// <summary>
        /// 创建 Unity 控制台附加器。
        /// </summary>
        /// <param name="minimumLevel">本附加器接受的最低级别，默认 Debug。</param>
        public UnityLogAppender(LogLevel minimumLevel = LogLevel.Debug)
            : base(minimumLevel)
        {
            _debugColor = ToHex(LogColors.Debug);
            _infoColor = ToHex(LogColors.Info);
            _warningColor = ToHex(LogColors.Warning);
            _errorColor = ToHex(LogColors.Error);
            _fatalColor = ToHex(LogColors.Fatal);
        }

        /// <summary>
        /// 把记录写到 Unity 控制台。由 <see cref="LogSystem"/> 在锁内、主线程调用。
        /// </summary>
        /// <param name="record">日志快照，只在本次调用期间有效。</param>
        protected override void AppendCore(in LogRecord record)
        {
            string text = string.Concat(
                "<color=#",
                GetColor(record.Level),
                ">[",
                GetLevelText(record.Level),
                "] [",
                record.Channel.Name,
                "] ",
                record.Message,
                "</color>");

            switch (record.Level)
            {
                case LogLevel.Error:
                case LogLevel.Fatal:
                    Debug.LogError(text);
                    break;
                case LogLevel.Warning:
                    Debug.LogWarning(text);
                    break;
                default:
                    Debug.Log(text);
                    break;
            }
        }

        /// <summary>
        /// 取级别对应的缓存颜色文本。
        /// </summary>
        /// <param name="level">日志级别。</param>
        /// <returns>RRGGBB 十六进制文本，非法级别返回空字符串。</returns>
        private string GetColor(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Debug:
                    return _debugColor;
                case LogLevel.Info:
                    return _infoColor;
                case LogLevel.Warning:
                    return _warningColor;
                case LogLevel.Error:
                    return _errorColor;
                case LogLevel.Fatal:
                    return _fatalColor;
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// 取级别的固定文本。返回编译期常量，不分配。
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
        /// 把 Core 的颜色转成 Unity 富文本用的 RRGGBB。构造时调用，允许分配。
        /// </summary>
        /// <param name="color">Core 颜色。</param>
        /// <returns>不含 # 的 RRGGBB 文本。</returns>
        private static string ToHex(LogColor color)
        {
            return string.Concat(
                color.R.ToString("X2", CultureInfo.InvariantCulture),
                color.G.ToString("X2", CultureInfo.InvariantCulture),
                color.B.ToString("X2", CultureInfo.InvariantCulture));
        }
    }
}
