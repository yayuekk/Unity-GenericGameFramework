using System;
using System.Globalization;
using System.Threading;

namespace GameFramework.Logging
{
    /// <summary>
    /// 一条日志通道，位于 Core。开发者按模块或人名创建自己的通道，从而只打开自己的日志、
    /// 静音别人的日志。通道由 <see cref="LogChannelRegistry"/> 在启动或首次使用时创建，
    /// 之后长期持有，属于启动期长生命分配。
    /// <para>
    /// 默认通道（<see cref="IsReserved"/> 为 true）不能被静音，也不能被
    /// <see cref="LogFilter.ShowOnly"/> 过滤掉；这样框架自身的错误不会因为某个开发者的
    /// 过滤设置而消失。全局 <see cref="LogFilter.MinimumLevel"/> 仍然对默认通道生效。
    /// </para>
    /// <para>
    /// 线程：级别和静音状态用 Volatile 读写，可以从任意线程查询和修改；实际输出由
    /// <see cref="LogSystem"/> 串行化。
    /// </para>
    /// </summary>
    public sealed class LogChannel
    {
        /// <summary>通道所属的日志系统。由创建者传入，通道存活期间不变。</summary>
        private readonly LogSystem _system;

        /// <summary>通道名。创建时规范化并驻留在本字段，之后不变。</summary>
        private readonly string _name;

        /// <summary>通道 id。由注册表递增分配，进程内唯一，之后不变。</summary>
        private readonly int _id;

        /// <summary>是否为保留通道。保留通道拒绝静音和通道级阈值修改。</summary>
        private readonly bool _reserved;

        /// <summary>静音标志，0 表示未静音。只由 <see cref="SetMuted"/> 修改，Volatile 读写。</summary>
        private int _muted;

        /// <summary>通道级最低级别。只由 <see cref="SetMinimumLevel"/> 修改，Volatile 读写。</summary>
        private int _minimumLevel;

        /// <summary>
        /// 创建一个通道。只由 <see cref="LogChannelRegistry"/> 调用，外部用
        /// <see cref="LogChannelRegistry.GetOrCreate"/> 取得通道。
        /// </summary>
        /// <param name="system">所属日志系统，不得为 null。</param>
        /// <param name="name">已规范化的通道名，不得为空。</param>
        /// <param name="id">注册表分配的进程内唯一 id。</param>
        /// <param name="reserved">是否为不可静音的保留通道。</param>
        internal LogChannel(LogSystem system, string name, int id, bool reserved)
        {
            _system = system;
            _name = name;
            _id = id;
            _reserved = reserved;
            _minimumLevel = (int)LogLevel.Debug;
        }

        /// <summary>通道名。注册表按不区分大小写的方式去重，这里保存首次创建时的写法。</summary>
        public string Name
        {
            get { return _name; }
        }

        /// <summary>通道 id。由注册表递增分配，进程内唯一，适合诊断界面；跨进程配置请用 <see cref="Name"/>。</summary>
        public int Id
        {
            get { return _id; }
        }

        /// <summary>
        /// 是否为保留通道。保留通道是框架默认通道，不能被静音，
        /// 也不受 <see cref="LogFilter.ShowOnly"/> 影响。
        /// </summary>
        public bool IsReserved
        {
            get { return _reserved; }
        }

        /// <summary>
        /// 通道是否已被静音。保留通道永远返回 false。
        /// </summary>
        public bool IsMuted
        {
            get { return !_reserved && Volatile.Read(ref _muted) != 0; }
        }

        /// <summary>
        /// 通道级最低级别。低于它的记录在该通道上被丢弃。
        /// 保留通道永远返回 <see cref="LogLevel.Debug"/>。
        /// </summary>
        public LogLevel MinimumLevel
        {
            get { return (LogLevel)Volatile.Read(ref _minimumLevel); }
        }

        /// <summary>
        /// 所属日志系统。只在本程序集内用于校验通道归属，不暴露给业务层。
        /// </summary>
        internal LogSystem System
        {
            get { return _system; }
        }

        /// <summary>
        /// 查询本通道是否由指定日志系统创建。用于诊断和缓存校验，任意线程可调用。
        /// </summary>
        /// <param name="system">要比较的日志系统，可以为 null；为 null 时返回 false。</param>
        /// <returns>通道属于该系统时返回 true。</returns>
        public bool IsOwnedBy(LogSystem system)
        {
            return ReferenceEquals(_system, system);
        }

        /// <summary>
        /// 查询当前设置下该级别是否会被输出。格式化日志前先调用它，可以避免关闭日志时的字符串分配。
        /// 线程安全，任意线程可调用。
        /// </summary>
        /// <param name="level">要查询的级别。</param>
        /// <returns>全局阈值、通道阈值、静音和 solo 过滤都通过时返回 true。</returns>
        public bool IsEnabled(LogLevel level)
        {
            return _system.IsEnabled(this, level);
        }

        /// <summary>
        /// 静音本通道。保留通道拒绝该请求。
        /// </summary>
        /// <returns>请求被接受时返回 true；保留通道返回 false。</returns>
        public bool Mute()
        {
            return SetMuted(true);
        }

        /// <summary>
        /// 取消本通道的静音。保留通道本来就没有静音，调用返回 true。
        /// </summary>
        /// <returns>请求被接受时返回 true。</returns>
        public bool Unmute()
        {
            return SetMuted(false);
        }

        /// <summary>
        /// 设置静音状态。保留通道拒绝静音，但接受取消静音。
        /// 线程安全，任意线程可调用。
        /// </summary>
        /// <param name="muted">true 表示静音，false 表示取消静音。</param>
        /// <returns>请求被接受时返回 true；对保留通道请求静音时返回 false。</returns>
        public bool SetMuted(bool muted)
        {
            if (_reserved)
            {
                return !muted;
            }

            Volatile.Write(ref _muted, muted ? 1 : 0);
            return true;
        }

        /// <summary>
        /// 设置通道级最低级别。低于该级别的记录在该通道上被丢弃。
        /// 保留通道拒绝修改，避免默认日志被悄悄关掉；发布包的级别由
        /// <see cref="LogFilter.MinimumLevel"/> 统一控制。
        /// </summary>
        /// <param name="level">新的最低级别，Debug 到 Off。</param>
        /// <returns>修改被接受时返回 true；保留通道或非法级别返回 false。</returns>
        public bool SetMinimumLevel(LogLevel level)
        {
            int raw = (int)level;
            if (_reserved || raw < (int)LogLevel.Debug || raw > (int)LogLevel.Off)
            {
                return false;
            }

            Volatile.Write(ref _minimumLevel, raw);
            return true;
        }

        /// <summary>
        /// 写一条指定级别的日志。级别关闭时直接返回，不分配。
        /// </summary>
        /// <param name="level">日志级别。传入 <see cref="LogLevel.Off"/> 时忽略。</param>
        /// <param name="message">消息文本，null 按空字符串处理。调用方保留所有权。</param>
        public void Write(LogLevel level, string message)
        {
            _system.Write(level, this, message);
        }

        /// <summary>
        /// 写一条带异常的指定级别日志。异常文本只在级别开启时才拼接。
        /// </summary>
        /// <param name="level">日志级别。传入 <see cref="LogLevel.Off"/> 时忽略。</param>
        /// <param name="message">消息文本，可以为 null。调用方保留所有权。</param>
        /// <param name="exception">异常对象，可以为 null。不会被框架释放。</param>
        public void Write(LogLevel level, string message, Exception exception)
        {
            if (!IsEnabled(level))
            {
                return;
            }

            _system.Write(level, this, FormatException(message, exception));
        }

        /// <summary>写一条 Debug 日志。级别关闭时直接返回，不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Debug(string message)
        {
            _system.Write(LogLevel.Debug, this, message);
        }

        /// <summary>写一条 Info 日志。级别关闭时直接返回，不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Info(string message)
        {
            _system.Write(LogLevel.Info, this, message);
        }

        /// <summary>写一条 Warning 日志。级别关闭时直接返回，不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Warning(string message)
        {
            _system.Write(LogLevel.Warning, this, message);
        }

        /// <summary>写一条 Error 日志。级别关闭时直接返回，不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Error(string message)
        {
            _system.Write(LogLevel.Error, this, message);
        }

        /// <summary>写一条 Fatal 日志。级别关闭时直接返回，不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Fatal(string message)
        {
            _system.Write(LogLevel.Fatal, this, message);
        }

        /// <summary>
        /// 写一条 Error 日志并附带异常。级别关闭时不调用 <see cref="Exception.ToString"/>。
        /// </summary>
        /// <param name="exception">要记录的异常，不得为 null；为 null 时本方法直接返回。</param>
        public void Error(Exception exception)
        {
            if (exception == null || !IsEnabled(LogLevel.Error))
            {
                return;
            }

            _system.Write(LogLevel.Error, this, FormatException(null, exception));
        }

        /// <summary>
        /// 写一条 Fatal 日志并附带异常。级别关闭时不调用 <see cref="Exception.ToString"/>。
        /// </summary>
        /// <param name="exception">要记录的异常，不得为 null；为 null 时本方法直接返回。</param>
        public void Fatal(Exception exception)
        {
            if (exception == null || !IsEnabled(LogLevel.Fatal))
            {
                return;
            }

            _system.Write(LogLevel.Fatal, this, FormatException(null, exception));
        }

        /// <summary>
        /// 写一条 Error 日志并附带消息和异常。两者都在级别开启后才拼接。
        /// </summary>
        /// <param name="message">消息文本，可以为 null。</param>
        /// <param name="exception">异常对象，可以为 null。</param>
        public void Error(string message, Exception exception)
        {
            Write(LogLevel.Error, message, exception);
        }

        /// <summary>
        /// 写一条 Fatal 日志并附带消息和异常。两者都在级别开启后才拼接。
        /// </summary>
        /// <param name="message">消息文本，可以为 null。</param>
        /// <param name="exception">异常对象，可以为 null。</param>
        public void Fatal(string message, Exception exception)
        {
            Write(LogLevel.Fatal, message, exception);
        }

        /// <summary>
        /// 写一条 Debug 格式化日志。先做级别判断，再调用 <see cref="string.Format(IFormatProvider, string, object)"/>，
        /// 因此关闭级别时没有字符串分配。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。值类型会装箱，只在级别开启时发生。</param>
        public void Debug<T1>(string format, T1 arg1)
        {
            if (!IsEnabled(LogLevel.Debug))
            {
                return;
            }

            _system.Write(LogLevel.Debug, this, SafeFormat(format, arg1));
        }

        /// <summary>
        /// 写一条 Debug 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public void Debug<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            if (!IsEnabled(LogLevel.Debug))
            {
                return;
            }

            _system.Write(LogLevel.Debug, this, SafeFormat(format, arg1, arg2));
        }

        /// <summary>
        /// 写一条 Debug 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public void Debug<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            if (!IsEnabled(LogLevel.Debug))
            {
                return;
            }

            _system.Write(LogLevel.Debug, this, SafeFormat(format, arg1, arg2, arg3));
        }

        /// <summary>
        /// 写一条 Info 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public void Info<T1>(string format, T1 arg1)
        {
            if (!IsEnabled(LogLevel.Info))
            {
                return;
            }

            _system.Write(LogLevel.Info, this, SafeFormat(format, arg1));
        }

        /// <summary>
        /// 写一条 Info 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public void Info<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            if (!IsEnabled(LogLevel.Info))
            {
                return;
            }

            _system.Write(LogLevel.Info, this, SafeFormat(format, arg1, arg2));
        }

        /// <summary>
        /// 写一条 Info 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public void Info<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            if (!IsEnabled(LogLevel.Info))
            {
                return;
            }

            _system.Write(LogLevel.Info, this, SafeFormat(format, arg1, arg2, arg3));
        }

        /// <summary>
        /// 写一条 Warning 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public void Warning<T1>(string format, T1 arg1)
        {
            if (!IsEnabled(LogLevel.Warning))
            {
                return;
            }

            _system.Write(LogLevel.Warning, this, SafeFormat(format, arg1));
        }

        /// <summary>
        /// 写一条 Warning 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public void Warning<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            if (!IsEnabled(LogLevel.Warning))
            {
                return;
            }

            _system.Write(LogLevel.Warning, this, SafeFormat(format, arg1, arg2));
        }

        /// <summary>
        /// 写一条 Warning 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public void Warning<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            if (!IsEnabled(LogLevel.Warning))
            {
                return;
            }

            _system.Write(LogLevel.Warning, this, SafeFormat(format, arg1, arg2, arg3));
        }

        /// <summary>
        /// 写一条 Error 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public void Error<T1>(string format, T1 arg1)
        {
            if (!IsEnabled(LogLevel.Error))
            {
                return;
            }

            _system.Write(LogLevel.Error, this, SafeFormat(format, arg1));
        }

        /// <summary>
        /// 写一条 Error 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public void Error<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            if (!IsEnabled(LogLevel.Error))
            {
                return;
            }

            _system.Write(LogLevel.Error, this, SafeFormat(format, arg1, arg2));
        }

        /// <summary>
        /// 写一条 Error 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public void Error<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            if (!IsEnabled(LogLevel.Error))
            {
                return;
            }

            _system.Write(LogLevel.Error, this, SafeFormat(format, arg1, arg2, arg3));
        }

        /// <summary>
        /// 写一条 Fatal 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public void Fatal<T1>(string format, T1 arg1)
        {
            if (!IsEnabled(LogLevel.Fatal))
            {
                return;
            }

            _system.Write(LogLevel.Fatal, this, SafeFormat(format, arg1));
        }

        /// <summary>
        /// 写一条 Fatal 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public void Fatal<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            if (!IsEnabled(LogLevel.Fatal))
            {
                return;
            }

            _system.Write(LogLevel.Fatal, this, SafeFormat(format, arg1, arg2));
        }

        /// <summary>
        /// 写一条 Fatal 格式化日志。先做级别判断，再格式化。格式化属于冷路径。
        /// </summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串，不得为 null。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public void Fatal<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            if (!IsEnabled(LogLevel.Fatal))
            {
                return;
            }

            _system.Write(LogLevel.Fatal, this, SafeFormat(format, arg1, arg2, arg3));
        }

        /// <summary>
        /// 拼接消息和异常文本。只在级别开启后调用，失败时返回消息原文而不抛出。
        /// </summary>
        /// <param name="message">消息文本，可以为 null。</param>
        /// <param name="exception">异常对象，可以为 null。</param>
        /// <returns>消息和异常详情拼成的文本。两者都为空时返回空字符串。</returns>
        private static string FormatException(string? message, Exception? exception)
        {
            if (exception == null)
            {
                return message ?? string.Empty;
            }

            string detail = exception.ToString();
            if (string.IsNullOrEmpty(message))
            {
                return detail;
            }

            return string.Concat(message, Environment.NewLine, detail);
        }

        /// <summary>
        /// 安全的单参数格式化。格式串为 null 或格式非法时返回原文，不让日志调用抛出。
        /// </summary>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <returns>格式化后的文本，失败时返回格式串原文。</returns>
        private static string SafeFormat(string? format, object? arg1)
        {
            if (format == null)
            {
                return string.Empty;
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, format, arg1);
            }
            catch (FormatException)
            {
                return format;
            }
        }

        /// <summary>
        /// 安全的两参数格式化。格式串为 null 或格式非法时返回原文，不让日志调用抛出。
        /// </summary>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <returns>格式化后的文本，失败时返回格式串原文。</returns>
        private static string SafeFormat(string? format, object? arg1, object? arg2)
        {
            if (format == null)
            {
                return string.Empty;
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, format, arg1, arg2);
            }
            catch (FormatException)
            {
                return format;
            }
        }

        /// <summary>
        /// 安全的三参数格式化。格式串为 null 或格式非法时返回原文，不让日志调用抛出。
        /// </summary>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        /// <returns>格式化后的文本，失败时返回格式串原文。</returns>
        private static string SafeFormat(string? format, object? arg1, object? arg2, object? arg3)
        {
            if (format == null)
            {
                return string.Empty;
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, format, arg1, arg2, arg3);
            }
            catch (FormatException)
            {
                return format;
            }
        }
    }
}
