using System;
using System.Diagnostics;

namespace GameFramework.Time
{
    /// <summary>
    /// 基于 <see cref="Stopwatch"/> 和 <see cref="DateTime.UtcNow"/> 的宿主时钟，位于 Core。
    /// 给没有引擎时钟的服务器进程、控制台自检和工具使用；Unity 层应实现自己的
    /// <see cref="ITimeSource"/>，用 <c>Time.deltaTime</c> 一类的引擎时间。
    /// <para>
    /// 寿命：由宿主在启动期创建并持有，内部只有一个 <see cref="Stopwatch"/>，没有非托管资源。
    /// 不创建线程，不做定时，只被动读取。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用。每次读取 <see cref="DeltaSeconds"/> 都会推进上次时间戳，
    /// 因此同一个主拍不要重复读取。
    /// </para>
    /// </summary>
    public sealed class SystemTimeSource : ITimeSource
    {
        /// <summary>单调计时器，构造时启动，之后一直运行。由本类型持有。</summary>
        private readonly Stopwatch _stopwatch;

        /// <summary>上一次读取到的单调秒数，用于计算增量。每次读取后更新。</summary>
        private double _lastSeconds;

        /// <summary>
        /// 创建时钟并启动单调计时器。构造属于启动期分配，之后读取不分配。
        /// </summary>
        public SystemTimeSource()
        {
            _stopwatch = Stopwatch.StartNew();
            _lastSeconds = 0d;
        }

        /// <summary>当前 UTC 时间，直接转发系统墙上时钟。</summary>
        public DateTime UtcNow
        {
            get { return DateTime.UtcNow; }
        }

        /// <summary>
        /// 距离上一次读取的单调时间增量，单位为秒。首次读取返回构造到现在的秒数。
        /// 系统时钟回拨不会影响本属性，因为增量来自 <see cref="Stopwatch"/>。
        /// </summary>
        public double DeltaSeconds
        {
            get
            {
                double now = _stopwatch.Elapsed.TotalSeconds;
                double delta = now - _lastSeconds;
                _lastSeconds = now;
                return delta > 0d ? delta : 0d;
            }
        }
    }
}
