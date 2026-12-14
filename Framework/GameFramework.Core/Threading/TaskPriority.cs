namespace GameFramework.Threading
{
    /// <summary>
    /// 工作项优先级，位于 Core。外部线程提交时写入对应的全局队列，
    /// 工作线程先取高优先级，再取普通，最后取低优先级。
    /// 工作线程自己派发出来的后续工作进本地队列，不重新排优先级。
    /// </summary>
    public enum TaskPriority : byte
    {
        /// <summary>本拍希望尽快执行的工作，例如可见物体的分片计算。</summary>
        High = 0,

        /// <summary>默认优先级。未指定时用这一档。</summary>
        Normal = 1,

        /// <summary>可以让路的后台工作，例如预计算和统计。</summary>
        Low = 2,
    }
}
