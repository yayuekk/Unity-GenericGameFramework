using System;
using System.Diagnostics;
using System.Threading;
using GameFramework.Logging;

namespace GameFramework.Threading
{
    /// <summary>
    /// 定容工作线程池，位于 Core。启动期创建固定数量的工作线程。外部线程按
    /// <see cref="TaskPriority"/> 投进三条全局队列；工作线程优先执行自己的本地队列，
    /// 再按高、普通、低取全局队列，都空时从其它线程的本地队列顶端窃取。
    /// <para>
    /// 层：Core 的线程基础设施。它不认识任务依赖，也不知道投递进来的是网络包还是寻路请求；
    /// 依赖和汇合由 <see cref="TaskGraphSystem"/> 负责。
    /// </para>
    /// <para>
    /// 工作线程模式（<c>workerCount &gt; 0</c>）在后台执行，顺序除优先级外不确定。
    /// 内联模式（<c>workerCount == 0</c>）不开线程，<see cref="TryEnqueue(IWorkItem)"/> 在调用方线程直接执行。
    /// </para>
    /// <para>
    /// 寿命与分配：全局队列、每线程本地队列和唤醒信号量在构造时一次分配，线程在 <see cref="Start"/> 时创建，
    /// 属于启动期长生命。投递、弹出、窃取不分配、不阻塞主拍。空闲线程用信号量等待，不空转。
    /// </para>
    /// <para>
    /// 线程：<see cref="Start"/>、<see cref="Stop"/> 只在宿主启动和退出阶段调用；
    /// <see cref="TryEnqueue(IWorkItem)"/> 任意线程可调用。<see cref="IWorkItem.Execute"/> 在
    /// 工作线程上运行，不得碰 Unity、Lua 和主拍状态。
    /// </para>
    /// </summary>
    public sealed class WorkerPool
    {
        /// <summary>执行分布的分桶数量。前 7 桶依次是 1、4、16、64、256、1024、4096 微秒，最后一桶是更长的时间。</summary>
        public const int TimingBucketCount = 8;

        /// <summary>当前线程所属的线程池。另一个池的工作线程投递时不使用对方的本地队列。</summary>
        [ThreadStatic]
        private static WorkerPool? t_pool;

        /// <summary>0 表示当前线程不是工作线程。工作线程写入自己的序号加一。</summary>
        [ThreadStatic]
        private static int t_workerSlot;

        /// <summary>高优先级全局队列。外部线程投递，任意工作线程取出。</summary>
        private readonly BoundedQueue<IWorkItem> _high;

        /// <summary>普通优先级全局队列。</summary>
        private readonly BoundedQueue<IWorkItem> _normal;

        /// <summary>低优先级全局队列。</summary>
        private readonly BoundedQueue<IWorkItem> _low;

        /// <summary>每条工作线程一条本地队列。内联模式下长度为 0。</summary>
        private readonly WorkStealingQueue<IWorkItem>[] _localQueues;

        /// <summary>唤醒信号。成功投进别人能看见的队列时释放一次。</summary>
        private readonly SemaphoreSlim _wakeSignal;

        /// <summary>工作线程数组。内联模式下长度为 0。</summary>
        private readonly Thread[] _threads;

        /// <summary>线程名前缀。</summary>
        private readonly string _name;

        /// <summary>1 表示运行，0 表示已停止或未启动。</summary>
        private int _running;

        /// <summary>已经执行完成的工作项数量。</summary>
        private long _executedCount;

        /// <summary>因全局队列已满而投递失败的次数。</summary>
        private long _droppedCount;

        /// <summary>执行中抛异常的次数。</summary>
        private long _faultedCount;

        /// <summary>停止时被丢弃的排队工作项数量。</summary>
        private int _discardedCount;

        /// <summary>窃取成功的次数。</summary>
        private long _stolenCount;

        /// <summary>等待和执行分桶的上界，单位是计时刻度。最后一桶没有上界。构造时一次分配。</summary>
        private readonly long[] _bucketLimits;

        /// <summary>从就绪到开始执行的次数，按 <see cref="TimingBucketCount"/> 分桶。构造时一次分配。</summary>
        private readonly int[] _waitBuckets;

        /// <summary>单次执行耗时的次数，按 <see cref="TimingBucketCount"/> 分桶。构造时一次分配。</summary>
        private readonly int[] _executeBuckets;

        /// <summary>
        /// 创建线程池并按容量预分配三条全局队列、每线程本地队列和唤醒信号，不创建线程。
        /// 构造属于启动期分配。
        /// </summary>
        /// <param name="workerCount">工作线程数量，0 表示内联模式，不能为负数。</param>
        /// <param name="queueCapacity">每条队列的排队上限，必须大于 0；实际容量向上取整到 2 的幂。</param>
        /// <param name="name">线程名前缀，为空时用 <c>GF-Worker</c>。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="workerCount"/> 为负数，或 <paramref name="queueCapacity"/> 小于等于 0。</exception>
        public WorkerPool(int workerCount, int queueCapacity, string? name = null)
        {
            if (workerCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(workerCount), "工作线程数量不能为负数。");
            }

            if (queueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(queueCapacity), "队列容量必须大于 0。");
            }

            _high = new BoundedQueue<IWorkItem>(queueCapacity);
            _normal = new BoundedQueue<IWorkItem>(queueCapacity);
            _low = new BoundedQueue<IWorkItem>(queueCapacity);
            _localQueues = new WorkStealingQueue<IWorkItem>[workerCount];
            for (int i = 0; i < workerCount; i++)
            {
                _localQueues[i] = new WorkStealingQueue<IWorkItem>(queueCapacity);
            }

            _threads = new Thread[workerCount];
            _name = string.IsNullOrEmpty(name) ? "GF-Worker" : name!;
            long wakeLimit = ((long)_high.Capacity * 3) + ((long)workerCount * _high.Capacity) + workerCount + 1;
            if (wakeLimit > int.MaxValue)
            {
                wakeLimit = int.MaxValue;
            }

            _wakeSignal = new SemaphoreSlim(0, (int)wakeLimit);
            _bucketLimits = new long[TimingBucketCount - 1];
            _waitBuckets = new int[TimingBucketCount];
            _executeBuckets = new int[TimingBucketCount];
            _bucketLimits[0] = TicksForMicroseconds(1);
            _bucketLimits[1] = TicksForMicroseconds(4);
            _bucketLimits[2] = TicksForMicroseconds(16);
            _bucketLimits[3] = TicksForMicroseconds(64);
            _bucketLimits[4] = TicksForMicroseconds(256);
            _bucketLimits[5] = TicksForMicroseconds(1024);
            _bucketLimits[6] = TicksForMicroseconds(4096);
        }

        /// <summary>工作线程数量。0 表示内联模式。</summary>
        public int WorkerCount
        {
            get { return _threads.Length; }
        }

        /// <summary>是否处于内联模式，即不开线程、投递即在调用方执行。</summary>
        public bool IsInline
        {
            get { return _threads.Length == 0; }
        }

        /// <summary>是否正在运行。<see cref="Start"/> 之后为 true，<see cref="Stop"/> 之后为 false。</summary>
        public bool IsRunning
        {
            get { return Volatile.Read(ref _running) == 1; }
        }

        /// <summary>单条队列的上限，构造时确定，向上取整到 2 的幂。三条全局队列和每条本地队列都是这个上限。</summary>
        public int QueueCapacity
        {
            get { return _normal.Capacity; }
        }

        /// <summary>全部队列长度的估算值，只用于诊断。</summary>
        public int PendingCount
        {
            get { return SumPending(); }
        }

        /// <summary>已执行完成的工作项数量。</summary>
        public long ExecutedCount
        {
            get { return Interlocked.Read(ref _executedCount); }
        }

        /// <summary>因全局队列已满而投递失败的次数。</summary>
        public long DroppedCount
        {
            get { return Interlocked.Read(ref _droppedCount); }
        }

        /// <summary>执行中抛异常的次数。</summary>
        public long FaultedCount
        {
            get { return Interlocked.Read(ref _faultedCount); }
        }

        /// <summary>停止时被丢弃的排队工作项数量。</summary>
        public int DiscardedCount
        {
            get { return Volatile.Read(ref _discardedCount); }
        }

        /// <summary>从其它工作线程本地队列窃取成功的次数。</summary>
        public long StolenCount
        {
            get { return Interlocked.Read(ref _stolenCount); }
        }

        /// <summary>
        /// 拷贝一份诊断快照。任意线程可调用，不分配。并发下的队列长度是估算。
        /// </summary>
        /// <returns>调用当下的计数。</returns>
        public WorkerPoolStats CopyStats()
        {
            return new WorkerPoolStats(
                SumPending(),
                _high.ApproximateCount,
                _normal.ApproximateCount,
                _low.ApproximateCount,
                ExecutedCount,
                DroppedCount,
                FaultedCount,
                DiscardedCount,
                StolenCount);
        }

        /// <summary>
        /// 把等待分布和执行分布拷贝到调用方准备好的数组。冷路径，不分配。
        /// 下标 0 到 6 依次是小于 1、4、16、64、256、1024、4096 微秒，下标 7 是更长的时间。
        /// 队列满了改成就地执行的节点不经过线程池，不进这两份分布。
        /// </summary>
        /// <param name="waitBuckets">等待次数，长度至少 <see cref="TimingBucketCount"/>。调用方持有。</param>
        /// <param name="executeBuckets">执行次数，长度至少 <see cref="TimingBucketCount"/>。调用方持有。</param>
        /// <exception cref="ArgumentNullException">任一数组为 null。</exception>
        /// <exception cref="ArgumentException">任一数组长度不足。</exception>
        public void CopyTiming(int[] waitBuckets, int[] executeBuckets)
        {
            if (waitBuckets == null)
            {
                throw new ArgumentNullException(nameof(waitBuckets));
            }

            if (executeBuckets == null)
            {
                throw new ArgumentNullException(nameof(executeBuckets));
            }

            if (waitBuckets.Length < TimingBucketCount || executeBuckets.Length < TimingBucketCount)
            {
                throw new ArgumentException("分布数组长度至少要有 " + TimingBucketCount + "。");
            }

            for (int i = 0; i < TimingBucketCount; i++)
            {
                waitBuckets[i] = Volatile.Read(ref _waitBuckets[i]);
                executeBuckets[i] = Volatile.Read(ref _executeBuckets[i]);
            }
        }

        /// <summary>
        /// 启动工作线程。内联模式下只标记运行状态，不创建线程。重复调用是空操作。
        /// 上次停止还有线程没退出时抛异常，避免两条线程共用同一条本地队列。
        /// 线程在宿主启动期创建，属于启动期长生命。
        /// </summary>
        /// <exception cref="InvalidOperationException">线程创建失败，或上次停止的线程还活着。</exception>
        public void Start()
        {
            ReapDeadThreads();
            if (HasLiveThread())
            {
                throw new InvalidOperationException("上次停止还有工作线程没退出，不能再次启动。");
            }

            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            {
                return;
            }

            for (int i = 0; i < _threads.Length; i++)
            {
                int workerIndex = i;
                Thread thread = new Thread(() => WorkerLoop(workerIndex))
                {
                    IsBackground = true,
                    Name = _name + "-" + workerIndex,
                };

                _threads[i] = thread;
                try
                {
                    thread.Start();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                    Volatile.Write(ref _running, 0);
                    throw new InvalidOperationException("工作线程启动失败。", exception);
                }
            }
        }

        /// <summary>
        /// 按普通优先级投递一个工作项。任意线程可调用，不阻塞、不分配。
        /// 工作线程自己调用时优先放进它的本地队列。
        /// </summary>
        /// <param name="item">要执行的工作项，不得为 null。投递成功后线程池持有它直到执行完。</param>
        /// <returns>被接纳返回 true；队列满或线程池未运行返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 null。</exception>
        public bool TryEnqueue(IWorkItem item)
        {
            return TryEnqueue(item, TaskPriority.Normal);
        }

        /// <summary>
        /// 按指定优先级投递一个工作项。任意线程可调用，不阻塞、不分配。
        /// 内联模式下忽略优先级，在调用方线程直接执行，异常原样抛出。
        /// 工作线程自己调用时先放进本地队列；本地队列满了再进对应的全局队列。
        /// </summary>
        /// <param name="item">要执行的工作项，不得为 null。</param>
        /// <param name="priority">全局队列优先级。本地队列不区分优先级。</param>
        /// <returns>被接纳返回 true；全局队列满或线程池未运行返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 null。</exception>
        public bool TryEnqueue(IWorkItem item, TaskPriority priority)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (!IsRunning)
            {
                return false;
            }

            if (_threads.Length == 0)
            {
                MarkScheduled(item);
                Execute(item, false);
                return true;
            }

            MarkScheduled(item);
            int workerIndex = CurrentWorkerIndex();
            if (workerIndex >= 0 && _localQueues[workerIndex].TryPush(item))
            {
                WakeOne();
                return true;
            }

            if (!QueueFor(priority).TryEnqueue(item))
            {
                Interlocked.Increment(ref _droppedCount);
                return false;
            }

            WakeOne();
            return true;
        }

        /// <summary>
        /// 停止线程池：唤醒全部工作线程、等待它们退出，并把还在排队的项清掉计入丢弃数。
        /// 有线程没在超时前退出时保留它的引用，再调用一次会继续等。那些线程退出之前
        /// <see cref="Start"/> 会抛异常。已经退出的线程，它的本地队列会在这次或下次停止、
        /// 以及再次启动前清掉。
        /// </summary>
        /// <param name="timeoutMilliseconds">等待每个线程退出的最长时间，必须大于等于 0。</param>
        /// <returns>全部线程都在超时前退出时返回 true；有线程未退出返回 false。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeoutMilliseconds"/> 为负数。</exception>
        public bool Stop(int timeoutMilliseconds = 1000)
        {
            if (timeoutMilliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds), "等待时间不能为负数。");
            }

            bool wasRunning = Interlocked.Exchange(ref _running, 0) == 1;
            if (!wasRunning && !HasLiveThread())
            {
                ReapDeadThreads();
                return true;
            }

            if (wasRunning)
            {
                for (int i = 0; i < _threads.Length; i++)
                {
                    WakeOne();
                }
            }

            bool allStopped = true;
            for (int i = 0; i < _threads.Length; i++)
            {
                Thread thread = _threads[i];
                if (thread == null)
                {
                    continue;
                }

                if (!thread.Join(timeoutMilliseconds))
                {
                    allStopped = false;
                    continue;
                }

                _threads[i] = null!;
            }

            int discarded = 0;
            if (wasRunning || allStopped)
            {
                discarded = _high.Clear() + _normal.Clear() + _low.Clear();
            }

            for (int i = 0; i < _localQueues.Length; i++)
            {
                if (_threads[i] != null)
                {
                    continue;
                }

                discarded += _localQueues[i].Clear();
            }

            if (discarded > 0)
            {
                Interlocked.Add(ref _discardedCount, discarded);
                this.Warning("工作线程池停止时丢弃了排队中的工作项。");
            }

            if (allStopped)
            {
                while (_wakeSignal.Wait(0))
                {
                }
            }

            return allStopped;
        }

        /// <summary>
        /// 工作线程主循环。先把拿得到的工作做完，再等待下一次唤醒。停止标记置上后不再取新工作。
        /// </summary>
        /// <param name="workerIndex">本线程在 <see cref="_localQueues"/> 里的下标。</param>
        private void WorkerLoop(int workerIndex)
        {
            t_pool = this;
            t_workerSlot = workerIndex + 1;
            try
            {
                while (true)
                {
                    if (Volatile.Read(ref _running) == 0)
                    {
                        return;
                    }

                    if (!TryTake(workerIndex, out IWorkItem? item))
                    {
                        _wakeSignal.Wait();
                        continue;
                    }

                    Execute(item!, true);
                }
            }
            finally
            {
                t_pool = null;
                t_workerSlot = 0;
            }
        }

        /// <summary>
        /// 按本地队列、高优先级、普通、低优先级、再窃取的顺序取一项。
        /// </summary>
        /// <param name="workerIndex">当前工作线程下标。</param>
        /// <param name="item">取到的工作项；没取到时为 null。</param>
        /// <returns>取到返回 true。</returns>
        private bool TryTake(int workerIndex, out IWorkItem? item)
        {
            if (_localQueues[workerIndex].TryPop(out item))
            {
                return true;
            }

            if (_high.TryDequeue(out item) || _normal.TryDequeue(out item) || _low.TryDequeue(out item))
            {
                return true;
            }

            int count = _localQueues.Length;
            for (int step = 1; step < count; step++)
            {
                int victim = workerIndex + step;
                if (victim >= count)
                {
                    victim -= count;
                }

                if (_localQueues[victim].TrySteal(out item))
                {
                    Interlocked.Increment(ref _stolenCount);
                    return true;
                }
            }

            item = null;
            return false;
        }

        /// <summary>按优先级选择全局队列。未识别的值进普通队列。</summary>
        /// <param name="priority">调用方给出的优先级。</param>
        /// <returns>对应的全局队列。</returns>
        private BoundedQueue<IWorkItem> QueueFor(TaskPriority priority)
        {
            if (priority == TaskPriority.High)
            {
                return _high;
            }

            if (priority == TaskPriority.Low)
            {
                return _low;
            }

            return _normal;
        }

        /// <summary>当前线程如果是本池的工作线程，返回它的下标，否则返回 -1。</summary>
        /// <returns>工作线程下标；外部线程为 -1。</returns>
        private int CurrentWorkerIndex()
        {
            if (!ReferenceEquals(t_pool, this))
            {
                return -1;
            }

            int slot = t_workerSlot;
            if (slot <= 0 || slot > _localQueues.Length)
            {
                return -1;
            }

            return slot - 1;
        }

        /// <summary>唤醒一个正在等待的工作线程。信号量已满时说明已经有线程会被唤醒，忽略即可。</summary>
        private void WakeOne()
        {
            try
            {
                _wakeSignal.Release();
            }
            catch (SemaphoreFullException)
            {
            }
        }

        /// <summary>三条全局队列和全部本地队列的长度估算之和。</summary>
        /// <returns>待执行数量估算。</returns>
        private int SumPending()
        {
            int pending = _high.ApproximateCount + _normal.ApproximateCount + _low.ApproximateCount;
            for (int i = 0; i < _localQueues.Length; i++)
            {
                pending += _localQueues[i].ApproximateCount;
            }

            return pending;
        }

        /// <summary>
        /// 执行一个工作项并统计结果。工作线程上的异常被捕获并写 Error 日志，线程继续存活；
        /// 内联模式下异常原样抛出。
        /// </summary>
        /// <param name="item">要执行的工作项，不得为 null。</param>
        /// <param name="catchExceptions">true 表示捕获并记录异常，false 表示原样抛出。</param>
        private void Execute(IWorkItem item, bool catchExceptions)
        {
            long start = Stopwatch.GetTimestamp();
            NoteWait(item, start);
            try
            {
                if (catchExceptions)
                {
                    try
                    {
                        item.Execute();
                        Interlocked.Increment(ref _executedCount);
                    }
                    catch (Exception exception)
                    {
                        Interlocked.Increment(ref _faultedCount);
                        this.Error(exception);
                    }

                    return;
                }

                item.Execute();
                Interlocked.Increment(ref _executedCount);
            }
            finally
            {
                Note(_executeBuckets, Stopwatch.GetTimestamp() - start);
            }
        }

        /// <summary>给实现了 <see cref="IScheduledWork"/> 的工作项写下就绪时刻。普通工作项跳过。</summary>
        /// <param name="item">即将入队或就地执行的工作项，不得为 null。</param>
        private static void MarkScheduled(IWorkItem item)
        {
            IScheduledWork? scheduled = item as IScheduledWork;
            if (scheduled == null)
            {
                return;
            }

            long ticks = Stopwatch.GetTimestamp();
            if (ticks == 0)
            {
                ticks = 1;
            }

            scheduled.MarkReady(ticks);
        }

        /// <summary>如果工作项带就绪时刻，把等待时间记入分桶并清掉时刻，避免节点复用时再算一次。</summary>
        /// <param name="item">即将执行的工作项。</param>
        /// <param name="start">开始执行的时刻。</param>
        private void NoteWait(IWorkItem item, long start)
        {
            IScheduledWork? scheduled = item as IScheduledWork;
            if (scheduled == null)
            {
                return;
            }

            long ready = scheduled.ReadReadyTicks();
            if (ready == 0)
            {
                return;
            }

            scheduled.MarkReady(0);
            long elapsed = start - ready;
            if (elapsed < 0)
            {
                elapsed = 0;
            }

            Note(_waitBuckets, elapsed);
        }

        /// <summary>把一段时长记入对应分桶。不分配。</summary>
        /// <param name="buckets">目标分桶，长度是 <see cref="TimingBucketCount"/>。</param>
        /// <param name="elapsedTicks">时长，单位是计时刻度。</param>
        private void Note(int[] buckets, long elapsedTicks)
        {
            int bucket = TimingBucketCount - 1;
            for (int i = 0; i < _bucketLimits.Length; i++)
            {
                if (elapsedTicks < _bucketLimits[i])
                {
                    bucket = i;
                    break;
                }
            }

            Interlocked.Increment(ref buckets[bucket]);
        }

        /// <summary>是否还有没退出的工作线程。</summary>
        /// <returns>至少有一条线程仍在运行时返回 true。</returns>
        private bool HasLiveThread()
        {
            for (int i = 0; i < _threads.Length; i++)
            {
                Thread thread = _threads[i];
                if (thread != null && thread.IsAlive)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 收回已经退出的线程槽位，并清掉它们的本地队列。没有活线程时排掉多余唤醒。
        /// 只在启动和停止路径调用。
        /// </summary>
        private void ReapDeadThreads()
        {
            int discarded = 0;
            bool anyLive = false;
            for (int i = 0; i < _threads.Length; i++)
            {
                Thread thread = _threads[i];
                if (thread == null)
                {
                    continue;
                }

                if (thread.IsAlive)
                {
                    anyLive = true;
                    continue;
                }

                discarded += _localQueues[i].Clear();
                _threads[i] = null!;
            }

            if (discarded > 0)
            {
                Interlocked.Add(ref _discardedCount, discarded);
                this.Warning("工作线程池停止时丢弃了排队中的工作项。");
            }

            if (!anyLive)
            {
                while (_wakeSignal.Wait(0))
                {
                }
            }
        }

        /// <summary>把微秒换成计时刻度。结果至少为 1，避免频率偏低时上界变成 0。</summary>
        /// <param name="microseconds">上界，单位微秒，必须大于 0。</param>
        /// <returns>对应的计时刻度。</returns>
        private static long TicksForMicroseconds(int microseconds)
        {
            long ticks = (Stopwatch.Frequency * microseconds) / 1000000L;
            return ticks <= 0 ? 1L : ticks;
        }
    }
}
