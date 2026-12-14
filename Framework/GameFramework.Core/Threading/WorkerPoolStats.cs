namespace GameFramework.Threading
{
    /// <summary>
    /// 工作线程池的一份诊断快照，位于 Core。由 <see cref="WorkerPool.CopyStats"/> 在调用当下拷贝，
    /// 之后不再变化。计数在并发下是估算，只用于观察水位，不用于控制流程。
    /// <para>值类型，拷贝不分配。</para>
    /// </summary>
    public readonly struct WorkerPoolStats
    {
        /// <summary>三条全局队列加上各线程本地队列的待执行数量估算。</summary>
        public readonly int PendingCount;

        /// <summary>高优先级全局队列的待执行数量估算。</summary>
        public readonly int HighPending;

        /// <summary>普通优先级全局队列的待执行数量估算。</summary>
        public readonly int NormalPending;

        /// <summary>低优先级全局队列的待执行数量估算。</summary>
        public readonly int LowPending;

        /// <summary>已经执行完成的工作项数量。</summary>
        public readonly long ExecutedCount;

        /// <summary>因全局队列已满而投递失败的次数。</summary>
        public readonly long DroppedCount;

        /// <summary>执行中抛异常的次数。</summary>
        public readonly long FaultedCount;

        /// <summary>停止时丢弃的排队工作项数量。</summary>
        public readonly int DiscardedCount;

        /// <summary>从其它工作线程本地队列窃取成功的次数。</summary>
        public readonly long StolenCount;

        /// <summary>创建一份快照。只由 <see cref="WorkerPool"/> 调用。</summary>
        /// <param name="pendingCount">待执行估算。</param>
        /// <param name="highPending">高优先级待执行估算。</param>
        /// <param name="normalPending">普通优先级待执行估算。</param>
        /// <param name="lowPending">低优先级待执行估算。</param>
        /// <param name="executedCount">已执行数量。</param>
        /// <param name="droppedCount">投递失败次数。</param>
        /// <param name="faultedCount">异常次数。</param>
        /// <param name="discardedCount">停止时丢弃数量。</param>
        /// <param name="stolenCount">窃取成功次数。</param>
        internal WorkerPoolStats(
            int pendingCount,
            int highPending,
            int normalPending,
            int lowPending,
            long executedCount,
            long droppedCount,
            long faultedCount,
            int discardedCount,
            long stolenCount)
        {
            PendingCount = pendingCount;
            HighPending = highPending;
            NormalPending = normalPending;
            LowPending = lowPending;
            ExecutedCount = executedCount;
            DroppedCount = droppedCount;
            FaultedCount = faultedCount;
            DiscardedCount = discardedCount;
            StolenCount = stolenCount;
        }
    }
}
