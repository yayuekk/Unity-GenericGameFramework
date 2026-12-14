namespace GameFramework.Threading
{
    /// <summary>
    /// 一段可并行的整数区间工作，位于 Core。由 <see cref="TaskGraphSystem.ParallelFor(int, int, int, IParallelForBody)"/> 按批次切开，
    /// 每个批次在工作线程上调用一次 <see cref="Execute"/>。
    /// <para>
    /// 用接口而不是委托，避免每次并行都分配闭包。实现必须可重入：不同批次可能同时执行，
    /// 只允许写自己的切片，切片之间不得无同步地改同一份可变状态。
    /// </para>
    /// <para>
    /// 线程：默认在工作线程上执行，内联模式下在调用方线程顺序执行。不得访问 Unity、Lua
    /// 和只在主拍读写的集合。
    /// </para>
    /// </summary>
    public interface IParallelForBody
    {
        /// <summary>
        /// 处理半开区间 <c>[start, start + count)</c>。同一并行调用的不同批次区间不相交。
        /// </summary>
        /// <param name="start">本批次的起始下标，大于等于 0。</param>
        /// <param name="count">本批次的元素数量，大于 0。</param>
        void Execute(int start, int count);
    }
}
