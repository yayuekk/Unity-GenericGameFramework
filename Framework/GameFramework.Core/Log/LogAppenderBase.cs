using System.Threading;

namespace GameFramework.Logging
{
    /// <summary>
    /// 附加器基类，位于 Core。用模板方法固定「先按最低级别过滤，再调用具体输出」的顺序，
    /// 子类只实现 <see cref="AppendCore"/>。颜色、控制台、Unity 的差异留在子类。
    /// 实例由宿主在启动期创建并注册，属于启动期长生命分配。
    /// </summary>
    public abstract class LogAppenderBase : ILogAppender
    {
        /// <summary>最低级别的整型存储。用 Volatile 读写，允许运行期在诊断界面调整。</summary>
        private int _minimumLevel;

        /// <summary>
        /// 创建附加器。
        /// </summary>
        /// <param name="minimumLevel">本附加器接受的最低级别。默认为 Debug。</param>
        protected LogAppenderBase(LogLevel minimumLevel)
        {
            _minimumLevel = ClampLevel(minimumLevel);
        }

        /// <summary>
        /// 本附加器接受的最低级别。低于它的记录在 <see cref="Append"/> 里直接返回。
        /// 运行期可改，写入是原子的。
        /// </summary>
        public LogLevel MinimumLevel
        {
            get { return (LogLevel)Volatile.Read(ref _minimumLevel); }
            set { Volatile.Write(ref _minimumLevel, ClampLevel(value)); }
        }

        /// <summary>
        /// 查询本附加器是否处理该级别。
        /// </summary>
        /// <param name="level">要查询的级别。</param>
        /// <returns>级别在 Debug 到 Fatal 之间且不低于 <see cref="MinimumLevel"/> 时返回 true。</returns>
        public bool IsEnabled(LogLevel level)
        {
            int raw = (int)level;
            return raw >= (int)LogLevel.Debug
                && raw <= (int)LogLevel.Fatal
                && raw >= Volatile.Read(ref _minimumLevel);
        }

        /// <summary>
        /// 模板方法入口。先做附加器级过滤，再交给 <see cref="AppendCore"/>。
        /// 由 <see cref="LogSystem"/> 在锁内调用。
        /// </summary>
        /// <param name="record">日志快照，只在本次调用期间有效。</param>
        public void Append(in LogRecord record)
        {
            if (!IsEnabled(record.Level))
            {
                return;
            }

            AppendCore(in record);
        }

        /// <summary>
        /// 把记录写到具体目标。子类在这里做格式化、着色和 IO。
        /// 由 <see cref="Append"/> 在 <see cref="LogSystem"/> 的锁内调用。
        /// </summary>
        /// <param name="record">日志快照，只在本次调用期间有效，不得缓存。</param>
        protected abstract void AppendCore(in LogRecord record);

        /// <summary>
        /// 默认不缓冲，子类有内部缓冲时覆盖。
        /// </summary>
        public virtual void Flush()
        {
        }

        /// <summary>
        /// 把任意整型转成合法级别，避免外部配置越界。
        /// </summary>
        /// <param name="level">待校验级别。</param>
        /// <returns>Debug 到 Off 之间的级别。</returns>
        private static int ClampLevel(LogLevel level)
        {
            int raw = (int)level;
            if (raw < (int)LogLevel.Debug)
            {
                return (int)LogLevel.Debug;
            }

            if (raw > (int)LogLevel.Off)
            {
                return (int)LogLevel.Off;
            }

            return raw;
        }
    }
}
