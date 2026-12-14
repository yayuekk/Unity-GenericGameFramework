using System;
using System.Collections.Generic;

namespace GameFramework.Logging
{
    /// <summary>
    /// 日志通道注册表，位于 Core。按不区分大小写的名字驻留通道，同名重复创建返回同一实例。
    /// 由 <see cref="LogSystem"/> 在构造时创建并持有，随日志系统存活，属于启动期长生命分配。
    /// <para>
    /// 线程：创建和查找都加锁，可以从任意线程调用。日志输出热路径不访问本表；
    /// 热路径持有 <see cref="LogChannel"/> 引用直接写日志。
    /// </para>
    /// </summary>
    public sealed class LogChannelRegistry
    {
        /// <summary>通道表。键是规范化的通道名，值是长生命通道对象。启动时按容量创建，之后只增不减。</summary>
        private readonly Dictionary<string, LogChannel> _channels;

        /// <summary>保护通道表的锁。只在创建、查找和快照时进入。</summary>
        private readonly object _sync;

        /// <summary>所属日志系统。通道通过它完成实际输出。</summary>
        private readonly LogSystem _system;

        /// <summary>下一个通道 id。只在锁内递增。</summary>
        private int _nextId;

        /// <summary>
        /// 创建注册表。只由 <see cref="LogSystem"/> 调用。
        /// </summary>
        /// <param name="system">所属日志系统，不得为 null。</param>
        /// <param name="initialCapacity">初始通道容量，必须大于 0。启动期一次分配。</param>
        internal LogChannelRegistry(LogSystem system, int initialCapacity)
        {
            _system = system;
            _sync = new object();
            _channels = new Dictionary<string, LogChannel>(initialCapacity, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 当前已注册的通道数量。加锁读取，用于诊断界面。
        /// </summary>
        public int Count
        {
            get
            {
                lock (_sync)
                {
                    return _channels.Count;
                }
            }
        }

        /// <summary>
        /// 取得或创建通道。名字去掉首尾空白后按不区分大小写比较；同名重复调用返回同一实例。
        /// 创建通道属于冷路径，会分配字符串和通道对象；日志热路径应缓存返回的引用。
        /// </summary>
        /// <param name="name">通道名，不得为 null 或空白。</param>
        /// <returns>已存在的或新建的通道，进程内长期有效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="name"/> 去掉空白后为空。</exception>
        public LogChannel GetOrCreate(string name)
        {
            string normalized = NormalizeName(name);
            lock (_sync)
            {
                if (_channels.TryGetValue(normalized, out LogChannel existing))
                {
                    return existing;
                }

                LogChannel channel = new LogChannel(_system, normalized, _nextId++, false);
                _channels.Add(normalized, channel);
                return channel;
            }
        }

        /// <summary>
        /// 按名字查找通道，不创建新通道。名字按不区分大小写比较。
        /// </summary>
        /// <param name="name">通道名。null 或空白时返回 false。</param>
        /// <param name="channel">找到的通道；未找到时为 null。</param>
        /// <returns>找到时返回 true。</returns>
        public bool TryGet(string name, out LogChannel? channel)
        {
            channel = null;
            if (name == null)
            {
                return false;
            }

            string normalized = name.Trim();
            if (normalized.Length == 0)
            {
                return false;
            }

            lock (_sync)
            {
                return _channels.TryGetValue(normalized, out channel);
            }
        }

        /// <summary>
        /// 把当前通道复制到调用方数组。用于诊断界面等冷路径，会产生一次遍历但不分配新数组。
        /// </summary>
        /// <param name="destination">目标数组，由调用方创建和持有。</param>
        /// <returns>实际写入的通道数量，最多为数组长度。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="destination"/> 为 null。</exception>
        public int CopyTo(LogChannel[] destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            lock (_sync)
            {
                int count = 0;
                foreach (LogChannel channel in _channels.Values)
                {
                    if (count == destination.Length)
                    {
                        break;
                    }

                    destination[count] = channel;
                    count++;
                }

                return count;
            }
        }

        /// <summary>
        /// 创建保留通道。只由 <see cref="LogSystem"/> 在构造时调用，用于默认通道。
        /// </summary>
        /// <param name="name">通道名，不得为 null 或空白。</param>
        /// <returns>保留通道。同名的已有通道会被直接返回。</returns>
        internal LogChannel CreateReserved(string name)
        {
            string normalized = NormalizeName(name);
            lock (_sync)
            {
                if (_channels.TryGetValue(normalized, out LogChannel existing))
                {
                    return existing;
                }

                LogChannel channel = new LogChannel(_system, normalized, _nextId++, true);
                _channels.Add(normalized, channel);
                return channel;
            }
        }

        /// <summary>
        /// 清空注册表。只在 <see cref="LogSystem"/> 释放时调用；已发出去的通道引用仍然可用，
        /// 但日志系统关闭后写入会被忽略。
        /// </summary>
        internal void Clear()
        {
            lock (_sync)
            {
                _channels.Clear();
            }
        }

        /// <summary>
        /// 规范化通道名：去掉首尾空白，空名抛异常。发生在冷路径。
        /// </summary>
        /// <param name="name">原始通道名。</param>
        /// <returns>去掉首尾空白后的名字。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="name"/> 去掉空白后为空。</exception>
        private static string NormalizeName(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            string normalized = name.Trim();
            if (normalized.Length == 0)
            {
                throw new ArgumentException("通道名不能为空或只有空白。", nameof(name));
            }

            return normalized;
        }
    }
}
