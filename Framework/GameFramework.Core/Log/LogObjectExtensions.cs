using System;

namespace GameFramework.Logging
{
    /// <summary>
    /// 让任意引用类型直接 <c>this.Debug(...)</c>、<c>this.Info(...)</c> 的扩展方法，位于 Core。
    /// 通道按调用方的静态类型名自动创建并缓存，同一个类只创建一次，不需要手动 <c>GetOrCreate</c>。
    /// 引用 <c>GameFramework.Core.dll</c> 的工程都能用。
    /// <para>
    /// 调用方按类隔离日志后，仍然可以用 <see cref="Log.Filter"/> 的 solo 模式只看某个类，
    /// 或用 <see cref="Log.Channel"/> 屏蔽别的类。通道名取类型名，例如 <c>PlayerService</c> 的通道就是
    /// <c>PlayerService</c>。
    /// </para>
    /// <para>
    /// 线程：任意线程可调用，串行化由 <see cref="LogSystem"/> 负责。
    /// 接收者约束为引用类型，结构体上使用会编译失败，避免热路径装箱。
    /// 每条日志都要查一次类型缓存，最紧的循环应自己缓存 <see cref="LogChannel"/>。
    /// </para>
    /// </summary>
    public static class LogObjectExtensions
    {
        /// <summary>
        /// 取调用方类型对应的通道。适合在字段里缓存一次：<c>private readonly LogChannel _log = this.Channel();</c>。
        /// </summary>
        /// <typeparam name="TOwner">调用方类型，必须是引用类型。</typeparam>
        /// <param name="owner">调用方实例。仅用于类型推导，本方法不持有它。</param>
        /// <returns>该类型对应的通道，同一个类型始终返回同一实例。</returns>
        public static LogChannel Channel<TOwner>(this TOwner owner)
            where TOwner : class
        {
            return OwnerChannelCache.Get(typeof(TOwner));
        }

        /// <summary>写一条该类型通道的 Debug 日志。级别关闭时不分配。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Debug<TOwner>(this TOwner owner, string message)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Debug(message);
        }

        /// <summary>写一条该类型通道的 Info 日志。级别关闭时不分配。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Info<TOwner>(this TOwner owner, string message)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Info(message);
        }

        /// <summary>写一条该类型通道的 Warning 日志。级别关闭时不分配。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Warning<TOwner>(this TOwner owner, string message)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Warning(message);
        }

        /// <summary>写一条该类型通道的 Error 日志。级别关闭时不分配。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Error<TOwner>(this TOwner owner, string message)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Error(message);
        }

        /// <summary>写一条该类型通道的 Fatal 日志。级别关闭时不分配。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="message">消息文本，null 按空字符串处理。</param>
        public static void Fatal<TOwner>(this TOwner owner, string message)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Fatal(message);
        }

        /// <summary>
        /// 写一条该类型通道的 Error 日志并附带异常。级别关闭时不调用 <see cref="Exception.ToString"/>。
        /// </summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="exception">要记录的异常，为 null 时忽略。</param>
        public static void Error<TOwner>(this TOwner owner, Exception exception)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Error(exception);
        }

        /// <summary>
        /// 写一条该类型通道的 Fatal 日志并附带异常。级别关闭时不调用 <see cref="Exception.ToString"/>。
        /// </summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="exception">要记录的异常，为 null 时忽略。</param>
        public static void Fatal<TOwner>(this TOwner owner, Exception exception)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Fatal(exception);
        }

        /// <summary>写一条该类型通道的 Debug 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Debug<TOwner, T1>(this TOwner owner, string format, T1 arg1)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Debug(format, arg1);
        }

        /// <summary>写一条该类型通道的 Debug 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Debug<TOwner, T1, T2>(this TOwner owner, string format, T1 arg1, T2 arg2)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Debug(format, arg1, arg2);
        }

        /// <summary>写一条该类型通道的 Debug 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Debug<TOwner, T1, T2, T3>(this TOwner owner, string format, T1 arg1, T2 arg2, T3 arg3)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Debug(format, arg1, arg2, arg3);
        }

        /// <summary>写一条该类型通道的 Info 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Info<TOwner, T1>(this TOwner owner, string format, T1 arg1)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Info(format, arg1);
        }

        /// <summary>写一条该类型通道的 Info 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Info<TOwner, T1, T2>(this TOwner owner, string format, T1 arg1, T2 arg2)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Info(format, arg1, arg2);
        }

        /// <summary>写一条该类型通道的 Info 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Info<TOwner, T1, T2, T3>(this TOwner owner, string format, T1 arg1, T2 arg2, T3 arg3)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Info(format, arg1, arg2, arg3);
        }

        /// <summary>写一条该类型通道的 Warning 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Warning<TOwner, T1>(this TOwner owner, string format, T1 arg1)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Warning(format, arg1);
        }

        /// <summary>写一条该类型通道的 Warning 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Warning<TOwner, T1, T2>(this TOwner owner, string format, T1 arg1, T2 arg2)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Warning(format, arg1, arg2);
        }

        /// <summary>写一条该类型通道的 Warning 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Warning<TOwner, T1, T2, T3>(this TOwner owner, string format, T1 arg1, T2 arg2, T3 arg3)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Warning(format, arg1, arg2, arg3);
        }

        /// <summary>写一条该类型通道的 Error 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Error<TOwner, T1>(this TOwner owner, string format, T1 arg1)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Error(format, arg1);
        }

        /// <summary>写一条该类型通道的 Error 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Error<TOwner, T1, T2>(this TOwner owner, string format, T1 arg1, T2 arg2)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Error(format, arg1, arg2);
        }

        /// <summary>写一条该类型通道的 Error 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Error<TOwner, T1, T2, T3>(this TOwner owner, string format, T1 arg1, T2 arg2, T3 arg3)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Error(format, arg1, arg2, arg3);
        }

        /// <summary>写一条该类型通道的 Fatal 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        public static void Fatal<TOwner, T1>(this TOwner owner, string format, T1 arg1)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Fatal(format, arg1);
        }

        /// <summary>写一条该类型通道的 Fatal 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        public static void Fatal<TOwner, T1, T2>(this TOwner owner, string format, T1 arg1, T2 arg2)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Fatal(format, arg1, arg2);
        }

        /// <summary>写一条该类型通道的 Fatal 格式化日志，先判断级别再格式化。属于冷路径。</summary>
        /// <typeparam name="TOwner">调用方类型。</typeparam>
        /// <typeparam name="T1">第一个参数类型。</typeparam>
        /// <typeparam name="T2">第二个参数类型。</typeparam>
        /// <typeparam name="T3">第三个参数类型。</typeparam>
        /// <param name="owner">调用方实例。</param>
        /// <param name="format">复合格式字符串。</param>
        /// <param name="arg1">第一个格式化参数。</param>
        /// <param name="arg2">第二个格式化参数。</param>
        /// <param name="arg3">第三个格式化参数。</param>
        public static void Fatal<TOwner, T1, T2, T3>(this TOwner owner, string format, T1 arg1, T2 arg2, T3 arg3)
            where TOwner : class
        {
            OwnerChannelCache.Get(typeof(TOwner)).Fatal(format, arg1, arg2, arg3);
        }
    }
}
