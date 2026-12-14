namespace GameFramework.Threading
{
    /// <summary>
    /// 任务图的一份诊断快照，位于 Core。由 <see cref="TaskGraphSystem.CopyStats"/> 在调用当下拷贝，
    /// 之后不再变化。待处理数量在并发下是估算，只用于观察水位。
    /// <para>值类型，拷贝不分配。</para>
    /// </summary>
    public readonly struct TaskGraphStats
    {
        /// <summary>尚未完成的节点数量估算。</summary>
        public readonly int PendingCount;

        /// <summary>已经完成的节点数量。</summary>
        public readonly long CompletedCount;

        /// <summary>任务体抛异常的次数。异常不会阻止后继派发。</summary>
        public readonly long FaultedCount;

        /// <summary>派发时队列已满、改为就地执行的次数。</summary>
        public readonly long DroppedCount;

        /// <summary>创建一份快照。只由 <see cref="TaskGraphSystem"/> 调用。</summary>
        /// <param name="pendingCount">待处理估算。</param>
        /// <param name="completedCount">已完成数量。</param>
        /// <param name="faultedCount">异常次数。</param>
        /// <param name="droppedCount">就地执行次数。</param>
        internal TaskGraphStats(int pendingCount, long completedCount, long faultedCount, long droppedCount)
        {
            PendingCount = pendingCount;
            CompletedCount = completedCount;
            FaultedCount = faultedCount;
            DroppedCount = droppedCount;
        }
    }
}
