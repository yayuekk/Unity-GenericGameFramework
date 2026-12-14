using System;
using System.Threading;

namespace GameFramework.Logging
{
    /// <summary>
    /// 日志静态门面，位于 Core。给所有工程（Core.Net、Core.Diagnostics、Runtime、Unity、XLua、服务器）
    /// 提供 <c>Log.Debug(...)</c>、<c>Log.Info(...)</c> 这类直接调用，不需要自己创建通道或持有
    /// <see cref="LogSystem"/> 引用。引用 <c>GameFramework.Core.dll</c> 的工程都能用。
    /// <para>
    /// 寿命：宿主在启动时用 <see cref="Install"/> 显式装入自己的 <see cref="LogSystem"/>，
    /// 退出时调用 <see cref="Shutdown"/>。没有 Install 时，本类型会创建一份控制台回退实例，
    /// 保证启动早期的日志也能直接打印；这个回退由本类型创建并持有，Install 或 Shutdown 时释放。
    /// 回退属于一次性的启动期分配，之后不再创建。
    /// </para>
    /// <para>
    /// 线程：可以从任意线程调用。写日志的串行化由 <see cref="LogSystem"/> 负责，
    /// 本类型只做一次字段读取和转发。
    /// </para>
    /// </summary>
    public static class Log
    {
        /// <summary>保护 Install、Shutdown 和回退创建的锁。只在身份切换时进入。</summary>
        private static readonly object Sync = new object();

        /// <summary>当前日志系统。为 null 表示尚未 Install，下一次访问会创建控制台回退。</summary>
        private static LogSystem? _system;

        /// <summary>当前系统是否由本类型创建（回退实例）。只有为 true 时 Shutdown 才释放它。</summary>
        private static bool _ownsSystem;

        /// <summary>当前系统是否是内置回退。为 true 表示宿主还没有 Install 自己的系统。</summary>
        private static bool _isFallback;

        /// <summary>
        /// 当前日志系统。尚未 Install 时返回并持有控制台回退实例，所以永远不会为 null。
        /// 读取无锁；创建回退只在第一次访问时发生。
        /// </summary>
        public static LogSystem Current
        {
            get
            {
                LogSystem? system = Volatile.Read(ref _system);
                if (system != null)
                {
                    return system;
                }

                lock (Sync)
                {
                    system = Volatile.Read(ref _system);
                    if (system == null)
                    {
                        system = CreateFallback();
                        Volatile.Write(ref _system, system);
                        _ownsSystem = true;
                        _isFallback = true;
                    }

                    return system;
                }
            }
        }

        /// <summary>
        /// 当前是否在使用内置控制台回退。宿主 Install 之后为 false。
        /// 用于诊断和自检，不影响日志输出。
        /// </summary>
        public static bool IsFallback
        {
            get { return Volatile.Read(ref _system) == null || Volatile.Read(ref _isFallback); }
        }

        /// <summary>默认保留通道。写 <c>Log.Debug(...)</c> 等价于写这个通道。</summary>
        public static LogChannel Default
        {
            get { return Current.Default; }
        }

        /// <summary>通道注册表。需要独立通道时用 <see cref="Channel"/> 或这里的 GetOrCreate。</summary>
        public static LogChannelRegistry Channels
        {
            get { return Current.Channels; }
        }

        /// <summary>全局过滤器。设置全局最低级别和 solo 通道。</summary>
        public static LogFilter Filter
        {
            get { return Current.Filter; }
        }

        /// <summary>
        /// 全局最低级别。等价于 <c>Log.Filter.MinimumLevel</c>。
        /// 赋值超出 Debug 到 Off 时自动夹紧。
        /// </summary>
        public static LogLevel MinimumLevel
        {
            get { return Current.Filter.MinimumLevel; }
            set { Current.Filter.MinimumLevel = value; }
        }

        /// <summary>当前附加器抛异常并被抓到的次数，等价于 <c>Log.Current.AppenderFailureCount</c>。</summary>
        public static int AppenderFailureCount
        {
            get { return Current.AppenderFailureCount; }
        }

        /// <summary>
        /// 装入宿主自己的日志系统，替换当前系统（包括回退实例）。
        /// 属于冷路径，由 Runtime 组合根或入口在启动时调用一次。
        /// </summary>
        /// <param name="system">新的日志系统，不得为 null。</param>
        /// <param name="takeOwnership">
        /// true 表示交给 <see cref="Shutdown"/> 释放；false 表示调用方自己持有并在退出时释放。
        /// 无论哪种，替换掉的旧回退实例都会被释放。
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="system"/> 为 null。</exception>
        public static void Install(LogSystem system, bool takeOwnership = false)
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }

            LogSystem? previous;
            bool disposePrevious;
            lock (Sync)
            {
                previous = Volatile.Read(ref _system);
                disposePrevious = _ownsSystem && previous != null && !ReferenceEquals(previous, system);
                Volatile.Write(ref _system, system);
                _ownsSystem = takeOwnership;
                _isFallback = false;
            }

            // 缓存按系统重建，在锁外清理，避免与并发写日志的锁顺序纠缠。
            OwnerChannelCache.Clear();

            if (previous != null && !ReferenceEquals(previous, system))
            {
                FlushQuietly(previous);
                if (disposePrevious)
                {
                    previous.Dispose();
                }
            }
        }

        /// <summary>
        /// 卸下当前日志系统。由本类型创建的回退实例，以及安装时指定
        /// <c>takeOwnership: true</c> 的系统会被释放；<c>takeOwnership: false</c> 的外部系统只 Flush 不释放。
        /// 之后下一次访问 <see cref="Current"/> 会再创建一份新的控制台回退，因此不要在退出流程之后继续写日志。
        /// </summary>
        public static void Shutdown()
        {
            LogSystem? system;
            bool owns;
            lock (Sync)
            {
                system = Volatile.Read(ref _system);
                owns = _ownsSystem;
                Volatile.Write(ref _system, null);
                _ownsSystem = false;
                _isFallback = false;
            }

            OwnerChannelCache.Clear();

            if (system == null)
            {
                return;
            }

            FlushQuietly(system);
            if (owns)
            {
                system.Dispose();
            }
        }

        /// <summary>
        /// 取得或创建命名通道。名字不区分大小写，同名返回同一实例。属于冷路径，热路径应缓存返回的引用。
        /// </summary>
        /// <param name="name">通道名，不得为 null 或只有空白。</param>
        /// <returns>已存在的或新建的通道。</returns>
        public static LogChannel Channel(string name)
        {
            return Current.Channels.GetOrCreate(name);
        }

        /// <summary>
        /// 取某个对象所属类型对应的通道，供 <c>this.Debug(...)</c> 一类的调用使用。
        /// 通道名取类型名，去泛型后缀，嵌套类型用点连接；同一类型只创建一次。
        /// 属于冷路径，热路径应在字段里缓存返回的通道。
        /// </summary>
        /// <typeparam name="TOwner">调用方类型，必须是引用类型，避免结构体装箱。</typeparam>
        /// <param name="owner">调用方实例，只用于类型推导，可为 null。本方法不持有它；为 null 时仍返回该类型的通道。</param>
        /// <returns>该类型对应的通道。</returns>
        public static LogChannel For<TOwner>(TOwner owner)
            where TOwner : class
        {
            return OwnerChannelCache.Get(typeof(TOwner));
        }

        /// <summary>
        /// 查询指定级别在默认通道上是否输出。格式化日志前先调用可以避免关闭日志时的字符串分配。
        /// </summary>
        /// <param name="level">要查询的级别。</param>
        /// <returns>当前过滤设置下会输出时返回 true。</returns>
        public static bool IsEnabled(LogLevel level)
        {
            return Current.IsEnabled(level);
        }

        /// <summary>写一条默认通道的 Debug 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Debug(string message)
        {
            Current.Debug(message);
        }

        /// <summary>写一条默认通道的 Info 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Info(string message)
        {
            Current.Info(message);
        }

        /// <summary>写一条默认通道的 Warning 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Warning(string message)
        {
            Current.Warning(message);
        }

        /// <summary>写一条默认通道的 Error 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Error(string message)
        {
            Current.Error(message);
        }

        /// <summary>写一条默认通道的 Fatal 日志。级别关闭时不分配。</summary>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Fatal(string message)
        {
            Current.Fatal(message);
        }

        /// <summary>
        /// 写一条默认通道的 Error 日志并附带异常。级别关闭时不调用 <see cref="Exception.ToString"/>。
        /// </summary>
        /// <param name="exception">要记录的异常，不得为 null；为 null 时忽略。</param>
        public static void Error(Exception exception)
        {
            Current.Default.Error(exception);
        }

        /// <summary>
        /// 写一条默认通道的 Fatal 日志并附带异常。级别关闭时不调用 <see cref="Exception.ToString"/>。
        /// </summary>
        /// <param name="exception">要记录的异常，不得为 null；为 null 时忽略。</param>
        public static void Fatal(Exception exception)
        {
            Current.Default.Fatal(exception);
        }

        /// <summary>
        /// 写一条指定级别的默认通道日志。级别不在 Debug 到 Fatal 之间时忽略。
        /// </summary>
        /// <param name="level">日志级别。</param>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Write(LogLevel level, string message)
        {
            Current.Write(level, Current.Default, message);
        }

        /// <summary>
        /// 写一条指定级别的默认通道日志并附带异常。级别关闭时不拼接异常文本。
        /// </summary>
        /// <param name="level">日志级别。</param>
        /// <param name="message">消息文本，可以为 null。</param>
        /// <param name="exception">异常对象，可以为 null。</param>
        public static void Write(LogLevel level, string message, Exception exception)
        {
            LogChannel channel = Current.Default;
            channel.Write(level, message, exception);
        }

        /// <summary>写一条 Debug 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Debug<T1>(string format, T1 arg1)
        {
            Current.Default.Debug(format, arg1);
        }

        /// <summary>写一条 Debug 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Debug<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            Current.Default.Debug(format, arg1, arg2);
        }

        /// <summary>写一条 Debug 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Debug<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            Current.Default.Debug(format, arg1, arg2, arg3);
        }

        /// <summary>写一条 Info 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Info<T1>(string format, T1 arg1)
        {
            Current.Default.Info(format, arg1);
        }

        /// <summary>写一条 Info 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Info<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            Current.Default.Info(format, arg1, arg2);
        }

        /// <summary>写一条 Info 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Info<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            Current.Default.Info(format, arg1, arg2, arg3);
        }

        /// <summary>写一条 Warning 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Warning<T1>(string format, T1 arg1)
        {
            Current.Default.Warning(format, arg1);
        }

        /// <summary>写一条 Warning 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Warning<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            Current.Default.Warning(format, arg1, arg2);
        }

        /// <summary>写一条 Warning 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Warning<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            Current.Default.Warning(format, arg1, arg2, arg3);
        }

        /// <summary>写一条 Error 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Error<T1>(string format, T1 arg1)
        {
            Current.Default.Error(format, arg1);
        }

        /// <summary>写一条 Error 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Error<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            Current.Default.Error(format, arg1, arg2);
        }

        /// <summary>写一条 Error 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Error<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            Current.Default.Error(format, arg1, arg2, arg3);
        }

        /// <summary>写一条 Fatal 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Fatal<T1>(string format, T1 arg1)
        {
            Current.Default.Fatal(format, arg1);
        }

        /// <summary>写一条 Fatal 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Fatal<T1, T2>(string format, T1 arg1, T2 arg2)
        {
            Current.Default.Fatal(format, arg1, arg2);
        }

        /// <summary>写一条 Fatal 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Fatal<T1, T2, T3>(string format, T1 arg1, T2 arg2, T3 arg3)
        {
            Current.Default.Fatal(format, arg1, arg2, arg3);
        }

        /// <summary>
        /// 创建内置控制台回退实例。只在第一次访问且宿主没有 Install 时调用一次。
        /// 回退不带 ANSI 颜色，避免在未知宿主（例如 Unity 编辑器控制台）里出现转义字符；
        /// 宿主正式 Install 时再按自己的输出目标决定是否着色。
        /// </summary>
        /// <returns>带一个控制台附加器的日志系统，由本类型持有。</returns>
        private static LogSystem CreateFallback()
        {
            LogSystem system = new LogSystem("Default", 32, 1);
            system.AddAppender(new ConsoleLogAppender(useAnsiColor: false));
            return system;
        }

        /// <summary>
        /// 在不打断退出流程的前提下刷新一个系统。已经释放的系统会被忽略。
        /// </summary>
        /// <param name="system">要刷新的系统，不得为 null。</param>
        private static void FlushQuietly(LogSystem system)
        {
            try
            {
                system.Flush();
            }
            catch (ObjectDisposedException)
            {
                // 退出流程里附加器可能已经释放了输出目标，这里只保证流程继续。
            }
        }
    }
}
