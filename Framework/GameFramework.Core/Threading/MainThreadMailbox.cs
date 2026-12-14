using System;
using System.Threading;
using GameFramework.Logging;

namespace GameFramework.Threading
{
    /// <summary>
    /// 主线程邮筒，位于 Core。任意线程投递 <see cref="IMainThreadCommand"/>，主拍在每个 Tick 的
    /// 固定阶段排空并执行，是跨线程结果回到主拍的唯一通道。
    /// <para>
    /// 层：Core 的线程基础设施，对应 UE 里投给 <c>GameThread</c> 的那条队列。它不认业务，
    /// 只负责「按投递顺序、在主拍、执行一次」。
    /// </para>
    /// <para>
    /// 寿命与分配：底层队列在构造时一次分配，属于启动期长生命。<see cref="Post"/> 是无锁入队，
    /// 不阻塞主拍、不分配；<see cref="Drain"/> 在主拍执行命令，命令对象本身通常来自池。
    /// </para>
    /// <para>
    /// 线程：<see cref="Post"/> 任意线程可调用；<see cref="Drain"/>、<see cref="Clear"/> 只在主拍调用。
    /// 邮筒不保证跨线程的可见性之外的东西：命令里的引用字段由生产者写完后不得再改。
    /// </para>
    /// </summary>
    public sealed class MainThreadMailbox
    {
        /// <summary>命令队列。无锁、定容。</summary>
        private readonly BoundedQueue<IMainThreadCommand> _queue;

        /// <summary>投递成功次数，跨线程累加。</summary>
        private long _postedCount;

        /// <summary>因队列已满而丢弃的次数，跨线程累加。丢弃说明主拍排空不够快。</summary>
        private long _droppedCount;

        /// <summary>已执行命令数量，只在主拍累加。</summary>
        private long _executedCount;

        /// <summary>执行中抛异常的次数，只在主拍累加。</summary>
        private long _faultedCount;

        /// <summary>
        /// 创建邮筒并按容量预分配队列。构造属于启动期分配。
        /// </summary>
        /// <param name="capacity">同时排队的命令上限，必须大于 0；实际容量向上取整到 2 的幂。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public MainThreadMailbox(int capacity = 256)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "邮筒容量必须大于 0。");
            }

            _queue = new BoundedQueue<IMainThreadCommand>(capacity);
        }

        /// <summary>排队上限，构造时确定。</summary>
        public int Capacity
        {
            get { return _queue.Capacity; }
        }

        /// <summary>队列长度的估算值，只用于诊断和压力判断。</summary>
        public int PendingCount
        {
            get { return _queue.ApproximateCount; }
        }

        /// <summary>投递成功次数。</summary>
        public long PostedCount
        {
            get { return Interlocked.Read(ref _postedCount); }
        }

        /// <summary>因队列已满而丢弃的次数。持续增长说明主拍排空跟不上生产速度。</summary>
        public long DroppedCount
        {
            get { return Interlocked.Read(ref _droppedCount); }
        }

        /// <summary>已执行命令数量。</summary>
        public long ExecutedCount
        {
            get { return Interlocked.Read(ref _executedCount); }
        }

        /// <summary>执行中抛异常的次数。</summary>
        public long FaultedCount
        {
            get { return Interlocked.Read(ref _faultedCount); }
        }

        /// <summary>
        /// 投递一条命令。任意线程可调用，不阻塞、不分配。
        /// 队列满时返回 false 并计数，不阻塞生产者，也不丢弃已有命令。
        /// </summary>
        /// <param name="command">要执行的命令，不得为 null。投递成功后邮筒持有它直到执行完。</param>
        /// <returns>被接纳返回 true；队列已满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="command"/> 为 null。</exception>
        public bool Post(IMainThreadCommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (!_queue.TryEnqueue(command))
            {
                Interlocked.Increment(ref _droppedCount);
                return false;
            }

            Interlocked.Increment(ref _postedCount);
            return true;
        }

        /// <summary>
        /// 在主拍排空邮筒，按投递顺序执行命令。每条命令单独捕获异常并写 Error 日志，
        /// 一条失败不影响后面的命令。
        /// <para>
        /// 排空期间新投递的命令不会被本次执行（它们在队列尾部，超出本次上限就留到下一拍），
        /// 因此这一段的开销有界。属于热路径，正常情况零分配。
        /// </para>
        /// </summary>
        /// <param name="maxCommands">本次最多执行多少条，必须大于 0；用于限制单拍开销。</param>
        /// <returns>本次实际执行的命令数量。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCommands"/> 小于等于 0。</exception>
        public int Drain(int maxCommands = int.MaxValue)
        {
            if (maxCommands <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCommands), "单拍排空上限必须大于 0。");
            }

            int executed = 0;
            while (executed < maxCommands && _queue.TryDequeue(out IMainThreadCommand? command))
            {
                executed++;
                try
                {
                    command!.Execute();
                }
                catch (Exception exception)
                {
                    Interlocked.Increment(ref _faultedCount);
                    this.Error(exception);
                }
            }

            if (executed > 0)
            {
                Interlocked.Add(ref _executedCount, executed);
            }

            return executed;
        }

        /// <summary>
        /// 丢弃全部排队命令，用于关闭阶段。只在主拍调用，且应该在生产线程已经停止之后调用，
        /// 否则并发投递的命令可能留在队列里。
        /// </summary>
        /// <returns>实际丢弃的命令数量。这些命令不会执行，命令对象的归还由生产者约定负责。</returns>
        public int Clear()
        {
            return _queue.Clear();
        }
    }
}
