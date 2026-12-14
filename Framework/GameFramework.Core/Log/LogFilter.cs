using System.Threading;

namespace GameFramework.Logging
{
    /// <summary>
    /// 全局日志过滤器，位于 Core。负责全局最低级别和「只看某通道」的 solo 模式；
    /// 通道自己的静音和通道级最低级别保存在 <see cref="LogChannel"/>。
    /// 由 <see cref="LogSystem"/> 在构造时创建并持有，随日志系统存活，属于启动期长生命分配。
    /// <para>
    /// 线程：最低级别和 solo 通道用 Volatile 读写，任意线程可以查询和修改。
    /// </para>
    /// </summary>
    public sealed class LogFilter
    {
        /// <summary>所属日志系统。用于校验 solo 通道的归属。</summary>
        private readonly LogSystem _system;

        /// <summary>全局最低级别，整型存储，Volatile 读写。默认 Debug。</summary>
        private int _minimumLevel;

        /// <summary>solo 通道。为 null 表示不启用 solo；非 null 时只显示该通道和保留通道。</summary>
        private LogChannel? _solo;

        /// <summary>
        /// 创建过滤器。只由 <see cref="LogSystem"/> 调用。
        /// </summary>
        /// <param name="system">所属日志系统，不得为 null。</param>
        internal LogFilter(LogSystem system)
        {
            _system = system;
            _minimumLevel = (int)LogLevel.Debug;
        }

        /// <summary>
        /// 全局最低级别。低于它的日志在进入附加器前被丢弃，对所有通道生效，包括保留通道。
        /// 赋值超出 Debug 到 Off 时自动夹紧，不抛异常。
        /// </summary>
        public LogLevel MinimumLevel
        {
            get { return (LogLevel)Volatile.Read(ref _minimumLevel); }
            set
            {
                int raw = (int)value;
                if (raw < (int)LogLevel.Debug)
                {
                    raw = (int)LogLevel.Debug;
                }
                else if (raw > (int)LogLevel.Off)
                {
                    raw = (int)LogLevel.Off;
                }

                Volatile.Write(ref _minimumLevel, raw);
            }
        }

        /// <summary>
        /// 当前 solo 通道。为 null 表示没有启用 solo 模式。
        /// </summary>
        public LogChannel? SoloChannel
        {
            get { return Volatile.Read(ref _solo); }
        }

        /// <summary>
        /// 是否启用了 solo 模式。
        /// </summary>
        public bool IsSolo
        {
            get { return Volatile.Read(ref _solo) != null; }
        }

        /// <summary>
        /// 查询一条日志在当前过滤设置下是否应该输出。由 <see cref="LogSystem"/> 和
        /// <see cref="LogChannel.IsEnabled"/> 调用，热路径只读，不分配。
        /// </summary>
        /// <param name="channel">来源通道，不得为 null。</param>
        /// <param name="level">日志级别。</param>
        /// <returns>全局阈值、通道阈值、静音和 solo 都通过时返回 true。</returns>
        public bool IsEnabled(LogChannel channel, LogLevel level)
        {
            if (channel == null || !ReferenceEquals(channel.System, _system))
            {
                return false;
            }

            int raw = (int)level;
            if (raw < (int)LogLevel.Debug || raw > (int)LogLevel.Fatal)
            {
                return false;
            }

            if (raw < Volatile.Read(ref _minimumLevel))
            {
                return false;
            }

            if (channel.IsMuted || raw < (int)channel.MinimumLevel)
            {
                return false;
            }

            LogChannel? solo = Volatile.Read(ref _solo);
            if (solo != null && !channel.IsReserved && !ReferenceEquals(solo, channel))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// 只显示指定通道。保留通道会绕过 solo 继续显示，避免默认错误日志被过滤。
        /// 只接受本日志系统创建的通道。
        /// </summary>
        /// <param name="channel">要显示的通道，不得为 null。</param>
        /// <returns>设置成功返回 true；通道为 null 或不属于本系统时返回 false。</returns>
        public bool ShowOnly(LogChannel channel)
        {
            if (channel == null || !ReferenceEquals(channel.System, _system))
            {
                return false;
            }

            Volatile.Write(ref _solo, channel);
            return true;
        }

        /// <summary>
        /// 退出 solo 模式，恢复所有未静音通道的输出。
        /// </summary>
        public void ClearSolo()
        {
            Volatile.Write(ref _solo, null);
        }
    }
}
