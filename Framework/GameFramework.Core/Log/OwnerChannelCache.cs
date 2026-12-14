using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace GameFramework.Logging
{
    /// <summary>
    /// <c>this.Debug(...)</c> 一类的通道缓存，位于 Core 内部。
    /// 按调用方类型缓存 <see cref="LogChannel"/>，避免每次写日志都拼通道名。
    /// 缓存只在冷路径创建条目，命中时无锁、无分配；<see cref="Log"/> 更换系统时清空。
    /// </summary>
    internal static class OwnerChannelCache
    {
        /// <summary>缓存容量初值。通道数按类型数量增长，属于启动与运行期的一次性分配。</summary>
        private const int InitialCapacity = 64;

        /// <summary>类型到通道的缓存。整体替换来清空，读取用 Volatile。</summary>
        private static ConcurrentDictionary<Type, LogChannel> _cache =
            new ConcurrentDictionary<Type, LogChannel>(2, InitialCapacity);

        /// <summary>
        /// 取得类型对应的通道。命中时无锁；未命中时向当前日志系统注册一次。
        /// </summary>
        /// <param name="type">调用方类型，不得为 null。</param>
        /// <returns>该类型对应的通道；缓存里的通道不属于当前系统时重新创建。</returns>
        public static LogChannel Get(Type type)
        {
            if (type == null)
            {
                return Log.Default;
            }

            LogSystem system = Log.Current;
            ConcurrentDictionary<Type, LogChannel> cache = Volatile.Read(ref _cache);
            if (cache.TryGetValue(type, out LogChannel? cached) && cached.IsOwnedBy(system))
            {
                return cached;
            }

            LogChannel created = system.Channels.GetOrCreate(FormatName(type));
            cache[type] = created;
            return created;
        }

        /// <summary>
        /// 清空缓存。由 <see cref="Log.Install"/> 和 <see cref="Log.Shutdown"/> 在锁外调用。
        /// 之后的第一次访问会按新的日志系统重新建立条目。
        /// </summary>
        public static void Clear()
        {
            Volatile.Write(ref _cache, new ConcurrentDictionary<Type, LogChannel>(2, InitialCapacity));
        }

        /// <summary>
        /// 把类型名转成稳定的通道名。去掉泛型参数后缀，嵌套类型用点连接。
        /// 只在缓存未命中时调用。
        /// </summary>
        /// <param name="type">调用方类型。</param>
        /// <returns>用作通道名的类型名，不会是空字符串。</returns>
        private static string FormatName(Type type)
        {
            string name = type.Name;
            int genericTick = name.IndexOf('`');
            if (genericTick >= 0)
            {
                name = name.Substring(0, genericTick);
            }

            string? declaring = type.DeclaringType?.Name;
            if (string.IsNullOrEmpty(declaring))
            {
                return name;
            }

            int declaringTick = declaring.IndexOf('`');
            if (declaringTick >= 0)
            {
                declaring = declaring.Substring(0, declaringTick);
            }

            return string.Concat(declaring, ".", name);
        }
    }
}
