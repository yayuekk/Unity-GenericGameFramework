using System;
using GameFramework.Logging;

namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 性能监控器，位于 Core.Diagnostics。把宿主注入的 CPU、GPU、内存采样器聚合成压力等级和
    /// <see cref="PerformanceSample"/>，用预分配的环形缓冲保存历史，对上提供当前值、区间统计和压力变化通知。
    /// 由 Runtime 组合根在启动时创建并持有，随进程存活；退出时丢弃实例即可，本类型没有需要释放的原生资源。
    /// <para>
    /// 驱动：Runtime 每拍调用 <see cref="Tick"/>。未到采样间隔时只做几次浮点累加，不读采样器、不分配；
    /// 到达间隔后生成一个样本并写环形缓冲。阈值、回差和内存预算在构造时确定，运行期不再分配。
    /// </para>
    /// <para>
    /// 线程：只允许主拍调用全部成员，没有锁，也不使用 <c>Interlocked</c>。
    /// 采样器只在主拍被调用；观察者在主拍同步回调，某个观察者抛异常会被捕获并写一条 Warning。
    /// </para>
    /// </summary>
    public sealed class PerformanceMonitor
    {
        /// <summary>CPU 采样器，可为 null。由宿主创建和释放，本类型不 Dispose 它。</summary>
        private readonly ICpuSampler? _cpu;

        /// <summary>GPU 采样器，可为 null。由宿主创建和释放，本类型不 Dispose 它。</summary>
        private readonly IGpuSampler? _gpu;

        /// <summary>内存采样器，可为 null。为 null 时用托管堆兜底。</summary>
        private readonly IMemorySampler? _memory;

        /// <summary>构造时保存的只读选项。运行期不改，历史数组按它的容量一次分配。</summary>
        private readonly PerformanceMonitorOptions _options;

        /// <summary>CPU 阈值副本。从选项取出后不再读取选项。</summary>
        private readonly PressureThresholds _cpuThresholds;

        /// <summary>GPU 阈值副本。从选项取出后不再读取选项。</summary>
        private readonly PressureThresholds _gpuThresholds;

        /// <summary>内存阈值副本。从选项取出后不再读取选项。</summary>
        private readonly PressureThresholds _memoryThresholds;

        /// <summary>
        /// 历史样本环形缓冲。构造时按 <see cref="PerformanceMonitorOptions.HistoryCapacity"/> 一次分配，
        /// 覆盖旧样本，不扩容；实例存活期间一直持有。
        /// </summary>
        private readonly PerformanceSample[] _history;

        /// <summary>
        /// 计算分位数用的帧耗时 scratch 数组。构造时和历史缓冲同容量，只在
        /// <see cref="TryGetStats"/> 里原地排序，不分配新数组。
        /// </summary>
        private readonly float[] _frameScratch;

        /// <summary>观察者数组。构造时按选项容量分配；订阅和退订只在冷路径改它。</summary>
        private readonly IPerformancePressureObserver[] _observers;

        /// <summary>当前观察者数量。只由 <see cref="Subscribe"/> 和 <see cref="Unsubscribe"/> 修改。</summary>
        private int _observerCount;

        /// <summary>环形缓冲下一次写入位置。写入后对容量取模。</summary>
        private int _historyHead;

        /// <summary>环形缓冲里的有效样本数量，最大等于容量。</summary>
        private int _historyCount;

        /// <summary>累加的总样本数量，<see cref="ClearHistory"/> 时清零。</summary>
        private int _sampleCount;

        /// <summary>采样器抛异常的总次数。失败只计数和记一条 Warning，不打断 Tick。</summary>
        private int _samplerFailureCount;

        /// <summary>距上次采样的秒数。达到采样间隔时清零。</summary>
        private double _accumulatedSeconds;

        /// <summary>监控器创建以来的秒数，用作样本时间戳。只增不减。</summary>
        private double _clockSeconds;

        /// <summary>当前采样窗口内累加的帧耗时秒数，采样后清零。</summary>
        private double _windowFrameSeconds;

        /// <summary>当前采样窗口内的帧数，采样后清零。</summary>
        private int _windowFrameCount;

        /// <summary>最近一次采样快照。没有样本时是默认值。</summary>
        private PerformanceSample _current;

        /// <summary>最近一次 CPU 压力等级。Unknown 表示没有数据。</summary>
        private PerformancePressure _cpuPressure;

        /// <summary>最近一次 GPU 压力等级。Unknown 表示没有数据。</summary>
        private PerformancePressure _gpuPressure;

        /// <summary>最近一次内存压力等级。Unknown 表示没有数据。</summary>
        private PerformancePressure _memoryPressure;

        /// <summary>最近一次三项压力里的最高等级，忽略 Unknown。</summary>
        private PerformancePressure _overallPressure;

        /// <summary>CPU 采样器是否已经记过失败日志。只记一次，避免每秒刷屏。</summary>
        private bool _cpuFailureLogged;

        /// <summary>GPU 采样器是否已经记过失败日志。</summary>
        private bool _gpuFailureLogged;

        /// <summary>内存采样器是否已经记过失败日志。</summary>
        private bool _memoryFailureLogged;

        /// <summary>
        /// 用默认选项创建监控器：1 秒采样、120 个样本、默认阈值、512 MB 内存预算。
        /// 三个采样器都可以为 null；CPU 和 GPU 为 null 时对应压力始终为
        /// <see cref="PerformancePressure.Unknown"/>，内存用托管堆兜底。
        /// </summary>
        /// <param name="cpu">CPU 采样器，可为 null；本类型不持有所有权，也不释放它。</param>
        /// <param name="gpu">GPU 采样器，可为 null；无 GPU 的宿主传 null。</param>
        /// <param name="memory">内存采样器，可为 null；为 null 时退回 <c>GC.GetTotalMemory(false)</c>。</param>
        public PerformanceMonitor(ICpuSampler? cpu, IGpuSampler? gpu, IMemorySampler? memory)
            : this(cpu, gpu, memory, PerformanceMonitorOptions.Default)
        {
        }

        /// <summary>
        /// 用显式选项创建监控器。历史数组、scratch 数组和观察者数组在这里一次分配，
        /// 属于启动期长生命；之后不再扩容。三个采样器都由宿主持有，本类型不释放它们。
        /// </summary>
        /// <param name="cpu">CPU 采样器，可为 null；本类型不持有所有权，也不释放它。</param>
        /// <param name="gpu">GPU 采样器，可为 null；无 GPU 的宿主传 null。</param>
        /// <param name="memory">内存采样器，可为 null；为 null 时退回 <c>GC.GetTotalMemory(false)</c>。</param>
        /// <param name="options">采样间隔、容量、阈值、内存预算和回差，构造后只读。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// 选项无效，例如未使用 <see cref="PerformanceMonitorOptions.Default"/> 而直接传入默认结构体。
        /// </exception>
        public PerformanceMonitor(
            ICpuSampler? cpu,
            IGpuSampler? gpu,
            IMemorySampler? memory,
            in PerformanceMonitorOptions options)
        {
            if (float.IsNaN(options.SampleIntervalSeconds)
                || float.IsInfinity(options.SampleIntervalSeconds)
                || options.SampleIntervalSeconds <= 0f
                || options.HistoryCapacity < 2
                || options.MemoryBudgetBytes < 0L
                || float.IsNaN(options.PressureHysteresis)
                || float.IsInfinity(options.PressureHysteresis)
                || options.PressureHysteresis < 0f
                || options.ObserverCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    "监控选项无效；请使用 PerformanceMonitorOptions.Default 或通过它的构造函数创建。");
            }

            _cpu = cpu;
            _gpu = gpu;
            _memory = memory;
            _options = options;
            _cpuThresholds = options.Thresholds.Cpu;
            _gpuThresholds = options.Thresholds.Gpu;
            _memoryThresholds = options.Thresholds.Memory;
            _history = new PerformanceSample[options.HistoryCapacity];
            _frameScratch = new float[options.HistoryCapacity];
            _observers = new IPerformancePressureObserver[options.ObserverCapacity];
            _cpuPressure = PerformancePressure.Unknown;
            _gpuPressure = PerformancePressure.Unknown;
            _memoryPressure = PerformancePressure.Unknown;
            _overallPressure = PerformancePressure.Unknown;
        }

        /// <summary>构造时保存的选项副本。纯读取，不分配。</summary>
        public PerformanceMonitorOptions Options
        {
            get { return _options; }
        }

        /// <summary>最近一次采样快照。还没有采到样本时是默认值，各项压力为 Unknown。</summary>
        public PerformanceSample Current
        {
            get { return _current; }
        }

        /// <summary>最近一次 CPU 压力。没有 CPU 数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure CpuPressure
        {
            get { return _cpuPressure; }
        }

        /// <summary>最近一次 GPU 压力。没有 GPU 数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure GpuPressure
        {
            get { return _gpuPressure; }
        }

        /// <summary>最近一次内存压力。没有预算或数据时为 <see cref="PerformancePressure.Unknown"/>。</summary>
        public PerformancePressure MemoryPressure
        {
            get { return _memoryPressure; }
        }

        /// <summary>
        /// 当前总体压力，取三项最大并忽略 Unknown。第一个样本之前为
        /// <see cref="PerformancePressure.Unknown"/>；采样后全未知时为 Normal。
        /// </summary>
        public PerformancePressure OverallPressure
        {
            get { return _overallPressure; }
        }

        /// <summary>宿主是否声明了可用的 CPU 采样器。只读能力查询，不触发采样。</summary>
        public bool IsCpuSupported
        {
            get { return _cpu != null && _cpu.IsSupported; }
        }

        /// <summary>宿主是否声明了可用的 GPU 采样器。只读能力查询，不触发采样。</summary>
        public bool IsGpuSupported
        {
            get { return _gpu != null && _gpu.IsSupported; }
        }

        /// <summary>宿主是否装了内存采样器。false 不代表没有内存数据，监控器仍会用托管堆兜底。</summary>
        public bool IsMemorySupported
        {
            get { return _memory != null && _memory.IsSupported; }
        }

        /// <summary>累加的总样本数量。<see cref="ClearHistory"/> 时清零。</summary>
        public int SampleCount
        {
            get { return _sampleCount; }
        }

        /// <summary>采样器抛异常并被捕获的次数。用于发现写坏了的宿主采样器。</summary>
        public int SamplerFailureCount
        {
            get { return _samplerFailureCount; }
        }

        /// <summary>
        /// 推进一帧。累加帧统计和采样计时；到达
        /// <see cref="PerformanceMonitorOptions.SampleIntervalSeconds"/> 时读采样器并生成样本。
        /// 主拍调用；非正数、NaN 和无穷大的 delta 被忽略。未到采样点时零分配。
        /// </summary>
        /// <param name="deltaSeconds">本帧耗时秒数，通常来自宿主的非缩放时间。</param>
        public void Tick(float deltaSeconds)
        {
            if (!(deltaSeconds > 0f) || float.IsInfinity(deltaSeconds))
            {
                return;
            }

            _clockSeconds += deltaSeconds;
            _accumulatedSeconds += deltaSeconds;
            _windowFrameSeconds += deltaSeconds;
            _windowFrameCount++;

            if (_accumulatedSeconds < _options.SampleIntervalSeconds)
            {
                return;
            }

            _accumulatedSeconds = 0d;
            TakeSample();
        }

        /// <summary>
        /// 查询总体压力是否不高于给定上限，用于「现在能不能做某件事」的快速判断。
        /// 第一个样本之前 Unknown 也返回 true，避免启动阶段被误判为压力过高。
        /// 主拍调用，零分配。
        /// </summary>
        /// <param name="limit">允许的最高压力，通常传 Normal 到 Critical。</param>
        /// <returns>总体压力小于等于上限时返回 true。</returns>
        public bool IsPressureAtMost(PerformancePressure limit)
        {
            return (int)_overallPressure <= (int)limit;
        }

        /// <summary>
        /// 取当前总体压力对应的预算系数，等价于 <c>OverallPressure.ToBudgetFactor()</c>。
        /// 主拍调用，零分配。
        /// </summary>
        /// <returns>0.15 到 1 之间的系数。</returns>
        public float GetBudgetFactor()
        {
            return _overallPressure.ToBudgetFactor();
        }

        /// <summary>
        /// 统计最近一段时间的性能数据。窗口按最新样本的时间戳往前推；窗口小于等于 0 时统计全部历史。
        /// 分位数在预分配数组里排序，属于冷路径，不分配。没有样本时返回 false。
        /// </summary>
        /// <param name="windowSeconds">窗口秒数，小于等于 0 表示全部历史。</param>
        /// <param name="stats">成功时写入统计结果；失败时写入默认值。</param>
        /// <returns>窗口内至少有一个样本时返回 true。</returns>
        public bool TryGetStats(float windowSeconds, out PerformanceStats stats)
        {
            if (_historyCount == 0)
            {
                stats = default;
                return false;
            }

            double newest = _current.TimestampSeconds;
            double oldestAllowed = windowSeconds > 0f
                ? newest - windowSeconds
                : double.NegativeInfinity;
            int capacity = _history.Length;
            int count = 0;
            double frameSum = 0d;
            float frameMin = float.MaxValue;
            float frameMax = 0f;
            double cpuSum = 0d;
            float cpuMax = 0f;
            int cpuCount = 0;
            double gpuSum = 0d;
            float gpuMax = 0f;
            int gpuCount = 0;
            double managedSum = 0d;
            long managedMax = 0L;
            double workingSum = 0d;
            long workingMax = 0L;
            int workingCount = 0;

            for (int i = 0; i < _historyCount; i++)
            {
                int index = _historyHead - _historyCount + i;
                if (index < 0)
                {
                    index += capacity;
                }

                PerformanceSample sample = _history[index];
                if (sample.TimestampSeconds < oldestAllowed)
                {
                    continue;
                }

                _frameScratch[count] = sample.FrameMilliseconds;
                count++;
                frameSum += sample.FrameMilliseconds;

                if (sample.FrameMilliseconds < frameMin)
                {
                    frameMin = sample.FrameMilliseconds;
                }

                if (sample.FrameMilliseconds > frameMax)
                {
                    frameMax = sample.FrameMilliseconds;
                }

                if (sample.HasCpu)
                {
                    cpuSum += sample.CpuUsage;
                    cpuCount++;

                    if (sample.CpuUsage > cpuMax)
                    {
                        cpuMax = sample.CpuUsage;
                    }
                }

                if (sample.HasGpu)
                {
                    gpuSum += sample.GpuUsage;
                    gpuCount++;

                    if (sample.GpuUsage > gpuMax)
                    {
                        gpuMax = sample.GpuUsage;
                    }
                }

                managedSum += sample.Memory.ManagedHeapBytes;
                if (sample.Memory.ManagedHeapBytes > managedMax)
                {
                    managedMax = sample.Memory.ManagedHeapBytes;
                }

                if (sample.Memory.WorkingSetBytes > 0L)
                {
                    workingSum += sample.Memory.WorkingSetBytes;
                    workingCount++;

                    if (sample.Memory.WorkingSetBytes > workingMax)
                    {
                        workingMax = sample.Memory.WorkingSetBytes;
                    }
                }
            }

            if (count == 0)
            {
                stats = default;
                return false;
            }

            Array.Sort(_frameScratch, 0, count);

            stats = new PerformanceStats(
                count,
                (float)(frameSum / count),
                frameMin,
                frameMax,
                Percentile(count, 0.50f),
                Percentile(count, 0.95f),
                Percentile(count, 0.99f),
                cpuCount > 0 ? (float)(cpuSum / cpuCount) : 0f,
                cpuMax,
                gpuCount > 0 ? (float)(gpuSum / gpuCount) : 0f,
                gpuMax,
                (long)(managedSum / count),
                managedMax,
                workingCount > 0 ? (long)(workingSum / workingCount) : 0L,
                workingMax);
            return true;
        }

        /// <summary>
        /// 把环形缓冲里的样本按**从新到旧**写进调用方提供的区域，最多写
        /// <c>destination.Length</c> 个。冷路径，不分配，不修改监控器状态。
        /// 典型用途是画曲线或写诊断快照。
        /// </summary>
        /// <param name="destination">调用方拥有的目标区域，监控器不保留引用。</param>
        /// <returns>写入的样本数量。</returns>
        public int CopyRecentSamples(Span<PerformanceSample> destination)
        {
            if (destination.Length == 0 || _historyCount == 0)
            {
                return 0;
            }

            int capacity = _history.Length;
            int written = 0;
            for (int offset = 0; offset < _historyCount && written < destination.Length; offset++)
            {
                int index = _historyHead - 1 - offset;
                if (index < 0)
                {
                    index += capacity;
                }

                destination[written] = _history[index];
                written++;
            }

            return written;
        }

        /// <summary>
        /// 注册压力变化观察者。重复注册同一实例是空操作；容量满时返回 false，不扩容。
        /// 冷路径，线性查重，不分配。本类型不持有观察者的所有权，退订由调用方负责。
        /// </summary>
        /// <param name="observer">要注册的观察者，不得为 null；本类型只保存引用。</param>
        /// <returns>注册成功或已存在时返回 true；容量已满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="observer"/> 为 null。</exception>
        public bool Subscribe(IPerformancePressureObserver observer)
        {
            if (observer == null)
            {
                throw new ArgumentNullException(nameof(observer));
            }

            for (int i = 0; i < _observerCount; i++)
            {
                if (ReferenceEquals(_observers[i], observer))
                {
                    return true;
                }
            }

            if (_observerCount == _observers.Length)
            {
                return false;
            }

            _observers[_observerCount] = observer;
            _observerCount++;
            return true;
        }

        /// <summary>
        /// 退订压力变化观察者，保持其余观察者的注册顺序。冷路径，不分配。
        /// </summary>
        /// <param name="observer">要退订的观察者。null 或未注册时返回 false。</param>
        /// <returns>找到并移除时返回 true。</returns>
        public bool Unsubscribe(IPerformancePressureObserver observer)
        {
            if (observer == null)
            {
                return false;
            }

            for (int i = 0; i < _observerCount; i++)
            {
                if (!ReferenceEquals(_observers[i], observer))
                {
                    continue;
                }

                int last = _observerCount - 1;
                for (int move = i; move < last; move++)
                {
                    _observers[move] = _observers[move + 1];
                }

                _observers[last] = null!;
                _observerCount = last;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 清空历史样本、当前快照和窗口累加值，保留采样器、阈值、观察者和累计时钟。
        /// 切场景或重新开始时调用，属于冷路径。清空后 <see cref="OverallPressure"/> 回到 Unknown。
        /// </summary>
        public void ClearHistory()
        {
            Array.Clear(_history, 0, _history.Length);
            _historyHead = 0;
            _historyCount = 0;
            _sampleCount = 0;
            _accumulatedSeconds = 0d;
            _windowFrameSeconds = 0d;
            _windowFrameCount = 0;
            _current = default;
            _cpuPressure = PerformancePressure.Unknown;
            _gpuPressure = PerformancePressure.Unknown;
            _memoryPressure = PerformancePressure.Unknown;
            _overallPressure = PerformancePressure.Unknown;
        }

        /// <summary>
        /// 生成一个样本：读三项采样器、分级、写环形缓冲，并在等级变化时通知观察者。
        /// 只由 <see cref="Tick"/> 在采样点调用，不分配。
        /// </summary>
        private void TakeSample()
        {
            float frameMilliseconds = _windowFrameCount > 0
                ? (float)(_windowFrameSeconds * 1000d / _windowFrameCount)
                : 0f;
            int frameCount = _windowFrameCount;
            _windowFrameSeconds = 0d;
            _windowFrameCount = 0;

            CpuSample cpuSample = default;
            bool hasCpu = TrySampleCpu(out cpuSample);
            GpuSample gpuSample = default;
            bool hasGpu = TrySampleGpu(out gpuSample);
            MemorySample memorySample;
            bool hasMemory = TrySampleMemory(out memorySample);

            float cpuUsage = hasCpu ? SanitizeUsage(cpuSample.Usage) : 0f;
            float gpuUsage = hasGpu ? SanitizeUsage(gpuSample.Usage) : 0f;
            float memoryRatio = _options.MemoryBudgetBytes > 0L && memorySample.UsageBytes > 0L
                ? (float)((double)memorySample.UsageBytes / _options.MemoryBudgetBytes)
                : float.NaN;

            PerformancePressure cpuPressure = hasCpu
                ? ApplyHysteresis(cpuUsage, in _cpuThresholds, _cpuPressure)
                : PerformancePressure.Unknown;
            PerformancePressure gpuPressure = hasGpu
                ? ApplyHysteresis(gpuUsage, in _gpuThresholds, _gpuPressure)
                : PerformancePressure.Unknown;
            PerformancePressure memoryPressure = ApplyHysteresis(
                memoryRatio,
                in _memoryThresholds,
                _memoryPressure);
            PerformancePressure overallPressure = PerformancePressureState.Combine(
                cpuPressure,
                gpuPressure,
                memoryPressure);

            bool changed = cpuPressure != _cpuPressure
                || gpuPressure != _gpuPressure
                || memoryPressure != _memoryPressure
                || overallPressure != _overallPressure;

            _cpuPressure = cpuPressure;
            _gpuPressure = gpuPressure;
            _memoryPressure = memoryPressure;
            _overallPressure = overallPressure;

            PerformanceSample sample = new PerformanceSample(
                _clockSeconds,
                frameMilliseconds,
                frameCount,
                cpuUsage,
                cpuSample.FrameMilliseconds,
                hasCpu,
                gpuUsage,
                gpuSample.FrameMilliseconds,
                hasGpu,
                in memorySample,
                hasMemory,
                cpuPressure,
                gpuPressure,
                memoryPressure,
                overallPressure);

            _current = sample;
            _sampleCount++;

            _history[_historyHead] = sample;
            _historyHead++;
            if (_historyHead == _history.Length)
            {
                _historyHead = 0;
            }

            if (_historyCount < _history.Length)
            {
                _historyCount++;
            }

            if (changed)
            {
                NotifyPressureChanged(new PerformancePressureState(
                    cpuPressure,
                    gpuPressure,
                    memoryPressure));
            }
        }

        /// <summary>
        /// 读 CPU 采样器。异常按没有数据处理并计数；只有第一次失败写 Warning。
        /// 由主拍调用，失败路径的日志属于冷路径。
        /// </summary>
        /// <param name="sample">成功时写入采样结果；失败时写入默认值。</param>
        /// <returns>取到数据时返回 true。</returns>
        private bool TrySampleCpu(out CpuSample sample)
        {
            sample = default;
            ICpuSampler? cpu = _cpu;
            if (cpu == null)
            {
                return false;
            }

            try
            {
                if (!cpu.IsSupported)
                {
                    return false;
                }

                return cpu.TryGetSample(out sample);
            }
            catch (Exception exception)
            {
                RecordSamplerFailure(ref _cpuFailureLogged, "CPU", exception);
                return false;
            }
        }

        /// <summary>
        /// 读 GPU 采样器。异常按没有数据处理并计数；只有第一次失败写 Warning。
        /// 由主拍调用，失败路径的日志属于冷路径。
        /// </summary>
        /// <param name="sample">成功时写入采样结果；失败时写入默认值。</param>
        /// <returns>取到数据时返回 true。</returns>
        private bool TrySampleGpu(out GpuSample sample)
        {
            sample = default;
            IGpuSampler? gpu = _gpu;
            if (gpu == null)
            {
                return false;
            }

            try
            {
                if (!gpu.IsSupported)
                {
                    return false;
                }

                return gpu.TryGetSample(out sample);
            }
            catch (Exception exception)
            {
                RecordSamplerFailure(ref _gpuFailureLogged, "GPU", exception);
                return false;
            }
        }

        /// <summary>
        /// 读内存采样器。没有装采样器或采样失败时，用 <c>GC.GetTotalMemory(false)</c> 生成
        /// 只含托管堆的样本，保证内存压力开箱可用。异常按没有数据处理并计数。
        /// </summary>
        /// <param name="sample">总是写入一份可用样本；失败时只含托管堆。</param>
        /// <returns>使用了宿主采样器时返回 true；托管堆兜底时返回 false。</returns>
        private bool TrySampleMemory(out MemorySample sample)
        {
            IMemorySampler? memory = _memory;
            if (memory != null)
            {
                try
                {
                    if (memory.IsSupported && memory.TryGetSample(out sample))
                    {
                        return true;
                    }
                }
                catch (Exception exception)
                {
                    RecordSamplerFailure(ref _memoryFailureLogged, "内存", exception);
                }
            }

            sample = new MemorySample(GC.GetTotalMemory(false), 0L, 0L, 0L, 0L);
            return false;
        }

        /// <summary>
        /// 记录一次采样器失败。异常只在第一次记日志，后续只累加计数，避免每秒刷屏。
        /// 主拍调用，日志路径属于冷路径。
        /// </summary>
        /// <param name="logged">该采样器的首次失败标记，写 true 后不再记日志。</param>
        /// <param name="samplerName">采样器名字，用于日志。</param>
        /// <param name="exception">采样器抛出的异常，只用于首次日志。</param>
        private void RecordSamplerFailure(ref bool logged, string samplerName, Exception exception)
        {
            _samplerFailureCount++;
            if (logged)
            {
                return;
            }

            logged = true;
            this.Warning("性能采样器 {0} 抛出异常，已按不支持处理：{1}", samplerName, exception);
        }

        /// <summary>
        /// 按新数值和上一次等级计算等级。升级立即生效；降级要求低于上一级阈值减
        /// <see cref="PerformanceMonitorOptions.PressureHysteresis"/>，避免在阈值边缘抖动。
        /// </summary>
        /// <param name="value">本次指标比值；NaN 表示没有数据。</param>
        /// <param name="thresholds">该指标的阈值。</param>
        /// <param name="previous">上一次等级。</param>
        /// <returns>本次应使用的等级。</returns>
        private PerformancePressure ApplyHysteresis(
            float value,
            in PressureThresholds thresholds,
            PerformancePressure previous)
        {
            if (float.IsNaN(value))
            {
                return PerformancePressure.Unknown;
            }

            PerformancePressure next = thresholds.Classify(value);
            if (next == PerformancePressure.Unknown || previous == PerformancePressure.Unknown)
            {
                return next;
            }

            if ((int)next >= (int)previous)
            {
                return next;
            }

            float holdLevel = ThresholdFor(in thresholds, previous) - _options.PressureHysteresis;
            if (holdLevel < 0f)
            {
                holdLevel = 0f;
            }

            return value < holdLevel ? next : previous;
        }

        /// <summary>
        /// 取某个等级对应的阈值下界，用于计算降级回差。
        /// </summary>
        /// <param name="thresholds">该指标的阈值。</param>
        /// <param name="pressure">要取阈值的等级。</param>
        /// <returns>等级对应的下界；Normal 和 Unknown 返回 0。</returns>
        private static float ThresholdFor(in PressureThresholds thresholds, PerformancePressure pressure)
        {
            switch (pressure)
            {
                case PerformancePressure.Critical:
                    return thresholds.Critical;
                case PerformancePressure.High:
                    return thresholds.High;
                case PerformancePressure.Elevated:
                    return thresholds.Elevated;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// 把宿主返回的占用率限制在合理范围：NaN 和负数按 0，正无穷按 1。
        /// 宿主偶尔给出略大于 1 的归一化值时保留，不做上限截断。
        /// </summary>
        /// <param name="usage">宿主返回的占用率。</param>
        /// <returns>可用于分级和保存的占用率。</returns>
        private static float SanitizeUsage(float usage)
        {
            if (float.IsNaN(usage) || usage < 0f)
            {
                return 0f;
            }

            return float.IsInfinity(usage) ? 1f : usage;
        }

        /// <summary>
        /// 在已排序的 scratch 数组里取百分位，使用最近秩法。不分配。
        /// </summary>
        /// <param name="count">已排序元素数量，必须大于 0。</param>
        /// <param name="percentile">0..1 的百分位。</param>
        /// <returns>对应该百分位的帧耗时。</returns>
        private float Percentile(int count, float percentile)
        {
            int index = (int)Math.Ceiling(percentile * count) - 1;
            if (index < 0)
            {
                index = 0;
            }
            else if (index >= count)
            {
                index = count - 1;
            }

            return _frameScratch[index];
        }

        /// <summary>
        /// 按注册顺序通知观察者。单个观察者抛异常会被捕获并写一条 Warning，不影响其它观察者或 Tick。
        /// 只在等级变化时调用，属于冷路径；参数用 <c>in</c> 传递，不装箱。
        /// </summary>
        /// <param name="state">最新的三项压力，只在本次通知期间有效。</param>
        private void NotifyPressureChanged(in PerformancePressureState state)
        {
            for (int i = 0; i < _observerCount; i++)
            {
                IPerformancePressureObserver? observer = _observers[i];
                if (observer == null)
                {
                    continue;
                }

                try
                {
                    observer.OnPressureChanged(in state);
                }
                catch (Exception exception)
                {
                    this.Warning("性能压力观察者抛出异常，已忽略：{0}", exception);
                }
            }
        }
    }
}
