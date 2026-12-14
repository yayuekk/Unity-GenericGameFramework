using System;
using System.Threading;

namespace GameFramework.Threading
{
    /// <summary>
    /// 定容无锁队列，位于 Core。多线程可以同时入队和出队，容量在构造时确定，满了以后
    /// <see cref="TryEnqueue"/> 返回 false，不阻塞、不扩容、不分配。
    /// <para>
    /// 层：Core 的线程基础设施。给工作线程池和主线程邮筒用，不包含业务语义，
    /// 不知道任务是网络包还是加载请求。上层不应该直接用它，而是用
    /// <see cref="WorkerPool"/> 或 <see cref="MainThreadMailbox"/>。
    /// </para>
    /// <para>
    /// 算法：每个槽位带自己的序号，入队和出队各自用一次原子操作占位，因此不需要锁，
    /// 也不会让主拍卡在临界区上。代价是容量必须是 2 的幂，且「队列长度」只是估算值，
    /// 只用于诊断。
    /// </para>
    /// <para>
    /// 寿命与分配：槽位数组在构造时一次分配，属于启动期长生命；入队、出队、查询都不分配。
    /// 元素取出时槽位里的引用被置空，不会把对象留在队列里。
    /// </para>
    /// <para>
    /// 线程：任意线程可调用。这是本框架里少数允许跨线程的类型之一，用它的人负责
    /// 保证元素本身不再被别的线程改写。
    /// </para>
    /// </summary>
    /// <typeparam name="T">元素类型。限制为引用类型，避免值类型在槽位里的残留问题，
    /// 也避免把大结构体搬来搬去。</typeparam>
    public sealed class BoundedQueue<T>
        where T : class
    {
        /// <summary>槽位数组，长度是 2 的幂。构造时一次分配，之后不更换。</summary>
        private readonly Cell[] _cells;

        /// <summary>下标掩码，等于长度减一，用来把序号折成下标。</summary>
        private readonly int _mask;

        /// <summary>下一个入队位置，单调递增，不取模。只通过原子操作读写。</summary>
        private long _enqueuePosition;

        /// <summary>下一个出队位置，单调递增，不取模。只通过原子操作读写。</summary>
        private long _dequeuePosition;

        /// <summary>
        /// 创建一个定容无锁队列并初始化全部槽位序号。构造属于启动期分配。
        /// </summary>
        /// <param name="capacity">最大同时存在元素数量，必须大于 0；不是 2 的幂时会向上取整到最近的 2 的幂。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public BoundedQueue(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "队列容量必须大于 0。");
            }

            int size = 1;
            while (size < capacity)
            {
                size <<= 1;
            }

            _cells = new Cell[size];
            _mask = size - 1;
            for (int i = 0; i < size; i++)
            {
                _cells[i].Sequence = i;
            }
        }

        /// <summary>容量，构造时确定，向上取整到 2 的幂。</summary>
        public int Capacity
        {
            get { return _cells.Length; }
        }

        /// <summary>
        /// 队列长度的估算值。并发下可能瞬间偏大或偏小，只用于诊断和自检，不用于控制流程。
        /// </summary>
        public int ApproximateCount
        {
            get
            {
                long difference = Interlocked.Read(ref _enqueuePosition) - Interlocked.Read(ref _dequeuePosition);
                if (difference <= 0)
                {
                    return 0;
                }

                return difference > _cells.Length ? _cells.Length : (int)difference;
            }
        }

        /// <summary>
        /// 尝试入队，不阻塞。任意线程可调用。
        /// <para>
        /// 成功时元素立刻对出队方可见。队列满时返回 false，元素不会被接纳，
        /// 调用方自己决定是丢弃、重试还是计数。
        /// </para>
        /// </summary>
        /// <param name="item">要入队的元素，不得为 null。入队成功后队列持有引用，直到被取出。</param>
        /// <returns>入队成功返回 true；队列已满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 null。</exception>
        public bool TryEnqueue(T item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            while (true)
            {
                long position = Interlocked.Read(ref _enqueuePosition);
                ref Cell cell = ref _cells[(int)(position & _mask)];
                long sequence = Volatile.Read(ref cell.Sequence);
                long difference = sequence - position;

                if (difference == 0)
                {
                    if (Interlocked.CompareExchange(ref _enqueuePosition, position + 1, position) == position)
                    {
                        cell.Item = item;
                        Volatile.Write(ref cell.Sequence, position + 1);
                        return true;
                    }

                    continue;
                }

                if (difference < 0)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// 尝试出队，不阻塞。任意线程可调用，多线程同时出队也不会取到同一个元素。
        /// </summary>
        /// <param name="item">成功时写入取出的元素；队列为空时为 null。取出后槽位里的引用已置空，
        /// 调用方拥有该元素，队列不再持有。</param>
        /// <returns>取到元素返回 true；队列为空返回 false。</returns>
        public bool TryDequeue(out T? item)
        {
            while (true)
            {
                long position = Interlocked.Read(ref _dequeuePosition);
                ref Cell cell = ref _cells[(int)(position & _mask)];
                long sequence = Volatile.Read(ref cell.Sequence);
                long difference = sequence - (position + 1);

                if (difference == 0)
                {
                    if (Interlocked.CompareExchange(ref _dequeuePosition, position + 1, position) == position)
                    {
                        item = cell.Item;
                        cell.Item = null;
                        Volatile.Write(ref cell.Sequence, position + _cells.Length);
                        return true;
                    }

                    continue;
                }

                if (difference < 0)
                {
                    item = null;
                    return false;
                }
            }
        }

        /// <summary>
        /// 清空队列并归还其中的引用，用于关闭阶段。任意线程可调用，但应该在生产者已经停止后调用，
        /// 否则并发入队的元素可能留在队列里。
        /// </summary>
        /// <returns>实际清掉的元素数量。</returns>
        public int Clear()
        {
            int removed = 0;
            while (TryDequeue(out _))
            {
                removed++;
            }

            return removed;
        }

        /// <summary>
        /// 一个队列槽位。序号用来判断槽位当前属于哪一轮，是免锁的前提。
        /// </summary>
        private struct Cell
        {
            /// <summary>槽位序号。等于入队位置时表示空且可写，等于入队位置加一时表示已写入待取。</summary>
            public long Sequence;

            /// <summary>槽位当前保存的元素。取出后置空，避免队列把对象钉在内存里。</summary>
            public T? Item;
        }
    }
}
