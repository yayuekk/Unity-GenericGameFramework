using System;
using System.Threading;

namespace GameFramework.Logging
{
    /// <summary>
    /// 日志系统外观，位于 Core。把级别、通道、过滤器和附加器组装成唯一入口，
    /// 对上只暴露写日志和调整过滤的少量方法。由 Runtime 组合根在启动时创建并持有，
    /// 随进程存活，属于启动期长生命分配；退出时调用 <see cref="Dispose"/>。
    /// <para>
    /// 线程：输出由本类型的锁串行化，可以从任意线程写日志。过滤判断在锁外完成，
    /// 关闭的级别不进入锁、不分配。附加器在本类型的锁内调用，禁止反向调用本类型。
    /// </para>
    /// <para>
    /// 默认通道是保留通道，不能被静音，也不受 solo 过滤影响，框架自身的错误日志不会消失。
    /// </para>
    /// </summary>
    public sealed class LogSystem : IDisposable
    {
        /// <summary>保护附加器数组和释放状态的锁。只在输出、增删附加器和释放时进入。</summary>
        private readonly object _sync;

        /// <summary>通道注册表。构造时创建，随日志系统存活。</summary>
        private readonly LogChannelRegistry _channels;

        /// <summary>全局过滤器。构造时创建，随日志系统存活。</summary>
        private readonly LogFilter _filter;

        /// <summary>默认保留通道。构造时创建，随日志系统存活。</summary>
        private readonly LogChannel _defaultChannel;

        /// <summary>附加器数组。启动期按容量创建，增删时只在冷路径扩容。由本类型持有。</summary>
        private ILogAppender[] _appenders;

        /// <summary>当前附加器数量。写入在锁内，读取用 Volatile。</summary>
        private int _appenderCount;

        /// <summary>附加器抛异常的次数。用于诊断，不参与日志输出。</summary>
        private int _appenderFailureCount;

        /// <summary>释放标志，0 表示可用。释放后所有写入直接返回。</summary>
        private int _disposed;

        /// <summary>
        /// 创建日志系统。默认通道和过滤器在这里一次性分配。
        /// </summary>
        /// <param name="defaultChannelName">默认保留通道名，不得为 null 或空白。</param>
        /// <param name="initialChannelCapacity">初始通道表容量，必须大于 0。</param>
        /// <param name="initialAppenderCapacity">初始附加器数组容量，必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException">容量参数小于 1。</exception>
        public LogSystem(
            string defaultChannelName = "Default",
            int initialChannelCapacity = 32,
            int initialAppenderCapacity = 4)
        {
            if (initialChannelCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(initialChannelCapacity));
            }

            if (initialAppenderCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(initialAppenderCapacity));
            }

            _sync = new object();
            _channels = new LogChannelRegistry(this, initialChannelCapacity);
            _defaultChannel = _channels.CreateReserved(defaultChannelName);
            _filter = new LogFilter(this);
            _appenders = new ILogAppender[initialAppenderCapacity];
        }

        /// <summary>
        /// 默认保留通道。框架自身的日志写到这里；该通道不能被静音。
        /// </summary>
        public LogChannel Default
        {
            get { return _defaultChannel; }
        }

        /// <summary>
        /// 通道注册表。开发者按模块名取自己的通道，例如 <c>Channels.GetOrCreate("Player")</c>。
        /// </summary>
        public LogChannelRegistry Channels
        {
            get { return _channels; }
        }

        /// <summary>
        /// 全局过滤器。用于设置全局最低级别和 solo 通道。
        /// </summary>
        public LogFilter Filter
        {
            get { return _filter; }
        }

        /// <summary>当前已注册的附加器数量。加锁外读取，用于诊断。</summary>
        public int AppenderCount
        {
            get { return Volatile.Read(ref _appenderCount); }
        }

        /// <summary>附加器抛异常并被捕获的次数。用于发现写坏了的附加器。</summary>
        public int AppenderFailureCount
        {
            get { return Volatile.Read(ref _appenderFailureCount); }
        }

        /// <summary>
        /// 查询指定通道和级别是否会被输出。格式化日志前先调用它，可以避免关闭日志时的字符串分配。
        /// </summary>
        /// <param name="channel">来源通道，不得为 null。</param>
        /// <param name="level">要查询的级别。</param>
        /// <returns>当前过滤设置下会输出时返回 true。</returns>
        public bool IsEnabled(LogChannel channel, LogLevel level)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            return _filter.IsEnabled(channel, level);
        }

        /// <summary>
        /// 查询默认通道在指定级别下是否会被输出。
        /// </summary>
        /// <param name="level">要查询的级别。</param>
        /// <returns>当前过滤设置下会输出时返回 true。</returns>
        public bool IsEnabled(LogLevel level)
        {
            return IsEnabled(_defaultChannel, level);
        }

        /// <summary>
        /// 写一条日志。过滤不通过时直接返回，不创建记录、不取时间、不分配。
        /// 时间戳在过滤通过后才读取。
        /// </summary>
        /// <param name="level">日志级别。Debug 到 Fatal 之外的级别被忽略。</param>
        /// <param name="channel">来源通道，必须属于本日志系统，不得为 null。</param>
        /// <param name="message">消息文本，null 按空字符串处理。调用方保留所有权。</param>
        public void Write(LogLevel level, LogChannel channel, string message)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            if ((int)level < (int)LogLevel.Debug || (int)level > (int)LogLevel.Fatal)
            {
                return;
            }

            if (channel == null || !ReferenceEquals(channel.System, this))
            {
                return;
            }

            if (!_filter.IsEnabled(channel, level))
            {
                return;
            }

            LogRecord record = new LogRecord(
                level,
                channel,
                message ?? string.Empty,
                DateTime.UtcNow.Ticks,
                Environment.CurrentManagedThreadId);
            Append(in record);
        }

        /// <summary>写一条默认通道的 Debug 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Debug(string message)
        {
            Write(LogLevel.Debug, _defaultChannel, message);
        }

        /// <summary>写一条默认通道的 Info 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Info(string message)
        {
            Write(LogLevel.Info, _defaultChannel, message);
        }

        /// <summary>写一条默认通道的 Warning 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Warning(string message)
        {
            Write(LogLevel.Warning, _defaultChannel, message);
        }

        /// <summary>写一条默认通道的 Error 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Error(string message)
        {
            Write(LogLevel.Error, _defaultChannel, message);
        }

        /// <summary>写一条默认通道的 Fatal 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public void Fatal(string message)
        {
            Write(LogLevel.Fatal, _defaultChannel, message);
        }

        /// <summary>
        /// 注册一个附加器。重复注册同一实例不会重复添加。属于冷路径，可能扩数组。
        /// 本类型不释放附加器，生命周期由宿主负责。
        /// </summary>
        /// <param name="appender">要注册的附加器，不得为 null。</param>
        /// <returns>注册成功或已存在时返回 true；日志系统已释放时返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="appender"/> 为 null。</exception>
        public bool AddAppender(ILogAppender appender)
        {
            if (appender == null)
            {
                throw new ArgumentNullException(nameof(appender));
            }

            lock (_sync)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return false;
                }

                int count = _appenderCount;
                for (int i = 0; i < count; i++)
                {
                    if (ReferenceEquals(_appenders[i], appender))
                    {
                        return true;
                    }
                }

                if (count == _appenders.Length)
                {
                    Array.Resize(ref _appenders, _appenders.Length * 2);
                }

                _appenders[count] = appender;
                Volatile.Write(ref _appenderCount, count + 1);
                return true;
            }
        }

        /// <summary>
        /// 移除已注册的附加器，保持其余附加器的顺序。本类型不释放附加器。
        /// </summary>
        /// <param name="appender">要移除的附加器。null 或未注册时返回 false。</param>
        /// <returns>找到并移除时返回 true。</returns>
        public bool RemoveAppender(ILogAppender appender)
        {
            if (appender == null)
            {
                return false;
            }

            lock (_sync)
            {
                for (int i = 0; i < _appenderCount; i++)
                {
                    if (!ReferenceEquals(_appenders[i], appender))
                    {
                        continue;
                    }

                    int last = _appenderCount - 1;
                    for (int move = i; move < last; move++)
                    {
                        _appenders[move] = _appenders[move + 1];
                    }

                    _appenders[last] = null!;
                    Volatile.Write(ref _appenderCount, last);
                    return true;
                }

                return false;
            }
        }

        /// <summary>
        /// 移除全部附加器并清空数组引用。不释放附加器实例。
        /// </summary>
        public void ClearAppenders()
        {
            lock (_sync)
            {
                Array.Clear(_appenders, 0, _appenderCount);
                Volatile.Write(ref _appenderCount, 0);
            }
        }

        /// <summary>
        /// 让所有附加器把内部缓冲写到目标。异常被捕获并计入失败计数。
        /// </summary>
        public void Flush()
        {
            lock (_sync)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                for (int i = 0; i < _appenderCount; i++)
                {
                    ILogAppender? appender = _appenders[i];
                    if (appender == null)
                    {
                        continue;
                    }

                    try
                    {
                        appender.Flush();
                    }
                    catch (Exception)
                    {
                        Interlocked.Increment(ref _appenderFailureCount);
                    }
                }
            }
        }

        /// <summary>
        /// 关闭日志系统。先刷一次附加器，再清空附加器引用和通道表。
        /// 不释放附加器；调用方自己创建的目标（控制台、文件、Unity）由调用方释放。
        /// 释放后写入被忽略，已发出的通道引用仍然安全，但不会产生输出。
        /// </summary>
        public void Dispose()
        {
            lock (_sync)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                Volatile.Write(ref _disposed, 1);
                for (int i = 0; i < _appenderCount; i++)
                {
                    ILogAppender? appender = _appenders[i];
                    if (appender == null)
                    {
                        continue;
                    }

                    try
                    {
                        appender.Flush();
                    }
                    catch (Exception)
                    {
                        Interlocked.Increment(ref _appenderFailureCount);
                    }
                }

                Array.Clear(_appenders, 0, _appenderCount);
                Volatile.Write(ref _appenderCount, 0);
            }

            _channels.Clear();
        }

        /// <summary>
        /// 把记录交给所有附加器。异常被捕获并计数，不让一个坏附加器打断其它附加器或业务线程。
        /// </summary>
        /// <param name="record">日志快照，只在本次调用期间有效。</param>
        private void Append(in LogRecord record)
        {
            lock (_sync)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    return;
                }

                for (int i = 0; i < _appenderCount; i++)
                {
                    ILogAppender? appender = _appenders[i];
                    if (appender == null)
                    {
                        continue;
                    }

                    try
                    {
                        if (appender.IsEnabled(record.Level))
                        {
                            appender.Append(in record);
                        }
                    }
                    catch (Exception)
                    {
                        Interlocked.Increment(ref _appenderFailureCount);
                    }
                }
            }
        }
    }
}
