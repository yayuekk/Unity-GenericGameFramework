using System;
using System.Threading;

namespace GameFramework.Threading
{
    /// <summary>
    /// 有界工作窃取队列，位于 Core。拥有它的工作线程从底端压入和弹出（后进先出），
    /// 其它工作线程从顶端窃取（先进先出）。容量在构造时确定，满了 <see cref="TryPush"/> 返回 false，
    /// 不扩容、不分配。
    /// <para>
    /// 层：只给 <see cref="WorkerPool"/> 的每条工作线程做本地队列。外部线程不要直接用。
    /// </para>
    /// <para>
    /// 寿命与分配：槽位数组在构造时一次分配，属于启动期长生命。压入、弹出、窃取都不分配。
    /// 拥有者弹出时把槽位置空。窃取方不置空，避免和拥有者回绕写入竞态。
    /// </para>
    /// <para>
    /// 线程：<see cref="TryPush"/> 和 <see cref="TryPop"/> 只由拥有者调用。<see cref="TrySteal"/> 由其它工作线程调用。
    /// 窃取成功后不把槽位置空，避免和拥有者回绕后的下一次压入互相覆盖；旧引用要等拥有者再次压入该槽位，或停止时 <see cref="Clear"/> 才放开。
    /// <see cref="Clear"/> 只在拥有者已经退出后，由停止线程调用。
    /// </para>
    /// </summary>
    /// <typeparam name="T">元素类型，必须是引用类型。</typeparam>
    public sealed class WorkStealingQueue<T>
        where T : class
    {
        /// <summary>槽位数组，长度是 2 的幂。</summary>
        private readonly T?[] _slots;

        /// <summary>下标掩码，等于长度减一。</summary>
        private readonly int _mask;

        /// <summary>拥有者的底端位置。只由拥有者写入，窃取方用 volatile 读。</summary>
        private long _bottom;

        /// <summary>窃取方的顶端位置。只通过原子操作推进。</summary>
        private long _top;

        /// <summary>
        /// 创建空队列并按容量分配槽位。构造属于启动期分配。
        /// </summary>
        /// <param name="capacity">同时存放的元素上限，必须大于 0；会向上取整到 2 的幂。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public WorkStealingQueue(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "窃取队列容量必须大于 0。");
            }

            int size = 1;
            while (size < capacity)
            {
                size <<= 1;
            }

            _slots = new T?[size];
            _mask = size - 1;
        }

        /// <summary>容量，向上取整到 2 的幂。</summary>
        public int Capacity
        {
            get { return _slots.Length; }
        }

        /// <summary>长度估算。并发下可能瞬间不准，只用于诊断。</summary>
        public int ApproximateCount
        {
            get
            {
                long count = Volatile.Read(ref _bottom) - Volatile.Read(ref _top);
                if (count <= 0)
                {
                    return 0;
                }

                return count > _slots.Length ? _slots.Length : (int)count;
            }
        }

        /// <summary>
        /// 拥有者从底端压入一项。满了返回 false，不阻塞。
        /// </summary>
        /// <param name="item">要压入的元素，不得为 null。成功后队列持有它，直到被弹出或窃取。</param>
        /// <returns>压入成功返回 true；队列已满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 null。</exception>
        public bool TryPush(T item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            long bottom = Volatile.Read(ref _bottom);
            long top = Volatile.Read(ref _top);
            if (bottom - top >= _slots.Length)
            {
                return false;
            }

            _slots[(int)(bottom & _mask)] = item;
            Volatile.Write(ref _bottom, bottom + 1);
            return true;
        }

        /// <summary>
        /// 拥有者从底端弹出一项。队列空，或最后一项刚被别人窃走时返回 false。
        /// </summary>
        /// <param name="item">成功时写入元素；失败时为 null。成功后槽位引用已置空。</param>
        /// <returns>取到元素返回 true。</returns>
        public bool TryPop(out T? item)
        {
            long bottom = Volatile.Read(ref _bottom) - 1;
            Volatile.Write(ref _bottom, bottom);
            long top = Volatile.Read(ref _top);
            if (top <= bottom)
            {
                item = _slots[(int)(bottom & _mask)];
                if (top == bottom)
                {
                    if (Interlocked.CompareExchange(ref _top, top + 1, top) != top)
                    {
                        item = null;
                    }

                    Volatile.Write(ref _bottom, top + 1);
                }

                if (item != null)
                {
                    _slots[(int)(bottom & _mask)] = null;
                    return true;
                }

                return false;
            }

            Volatile.Write(ref _bottom, top);
            item = null;
            return false;
        }

        /// <summary>
        /// 其它工作线程从顶端窃取一项。没窃到时返回 false，调用方可以再试别的队列。
        /// 成功后槽位里的旧引用先留着，由拥有者下一次压入该槽位时覆盖。
        /// </summary>
        /// <param name="item">成功时写入元素；失败时为 null。</param>
        /// <returns>窃到元素返回 true。</returns>
        public bool TrySteal(out T? item)
        {
            long top = Volatile.Read(ref _top);
            long bottom = Volatile.Read(ref _bottom);
            if (top >= bottom)
            {
                item = null;
                return false;
            }

            item = _slots[(int)(top & _mask)];
            if (Interlocked.CompareExchange(ref _top, top + 1, top) != top)
            {
                item = null;
                return false;
            }

            return item != null;
        }

        /// <summary>
        /// 清空队列。只在拥有者线程已经退出、没有并发窃取时调用。
        /// </summary>
        /// <returns>清掉的元素数量。</returns>
        public int Clear()
        {
            int removed = 0;
            while (TryPop(out _))
            {
                removed++;
            }

            return removed;
        }
    }
}
