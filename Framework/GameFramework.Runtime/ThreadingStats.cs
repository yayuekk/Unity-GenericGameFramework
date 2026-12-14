using GameFramework.Threading;

namespace GameFramework.Runtime
{
    /// <summary>
    /// 组合根持有的线程池和任务图的一份诊断快照，位于 Runtime。
    /// 由 <see cref="GameRuntime.CopyThreadingStats"/> 在主拍拷贝，之后不再变化。
    /// 队列长度是估算，只给宿主观察水位，不参与调度。
    /// <para>值类型，拷贝不分配。没有对应的静态门面：业务提交作业仍走 <c>AsyncService</c>。</para>
    /// </summary>
    public readonly struct ThreadingStats
    {
        /// <summary>三条全局队列加上各工作线程本地队列的待执行数量估算。</summary>
        public readonly int PendingCount;

        /// <summary>高优先级全局队列的待执行数量估算。</summary>
        public readonly int HighPending;

        /// <summary>普通优先级全局队列的待执行数量估算。</summary>
        public readonly int NormalPending;

        /// <summary>低优先级全局队列的待执行数量估算。</summary>
        public readonly int LowPending;

        /// <summary>工作线程池已经执行完成的工作项数量。</summary>
        public readonly long ExecutedCount;

        /// <summary>因全局队列已满而投递失败的次数。</summary>
        public readonly long DroppedCount;

        /// <summary>工作项执行中抛异常的次数。</summary>
        public readonly long FaultedCount;

        /// <summary>停止线程池时丢弃的排队工作项数量。</summary>
        public readonly int DiscardedCount;

        /// <summary>从其它工作线程本地队列窃取成功的次数。</summary>
        public readonly long StolenCount;

        /// <summary>任务图里尚未完成的节点数量估算。</summary>
        public readonly int GraphPending;

        /// <summary>任务图已经完成的节点数量。</summary>
        public readonly long GraphCompleted;

        /// <summary>任务图里任务体抛异常的次数。</summary>
        public readonly long GraphFaulted;

        /// <summary>任务图派发时队列已满、改为就地执行的次数。</summary>
        public readonly long GraphDropped;

        /// <summary>用线程池和任务图各自的快照拼出一份组合根快照。只由 <see cref="GameRuntime"/> 调用。</summary>
        /// <param name="pool">线程池快照。</param>
        /// <param name="graph">任务图快照。</param>
        internal ThreadingStats(WorkerPoolStats pool, TaskGraphStats graph)
        {
            PendingCount = pool.PendingCount;
            HighPending = pool.HighPending;
            NormalPending = pool.NormalPending;
            LowPending = pool.LowPending;
            ExecutedCount = pool.ExecutedCount;
            DroppedCount = pool.DroppedCount;
            FaultedCount = pool.FaultedCount;
            DiscardedCount = pool.DiscardedCount;
            StolenCount = pool.StolenCount;
            GraphPending = graph.PendingCount;
            GraphCompleted = graph.CompletedCount;
            GraphFaulted = graph.FaultedCount;
            GraphDropped = graph.DroppedCount;
        }
    }
}
