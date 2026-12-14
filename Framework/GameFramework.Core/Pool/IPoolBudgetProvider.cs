namespace GameFramework.Pool
{
    /// <summary>
    /// 分帧预热的预算端口，位于 Core。管理器每拍只向这个端口问一次「现在能做多少事」，
    /// 不直接依赖性能程序集；Runtime 用 <c>DiagnosticsService.GetBudgetFactor()</c> 适配，
    /// 服务器和自检可以注入固定值或自己的压力实现。这是依赖倒置：Core 定义端口，宿主提供数据。
    /// <para>
    /// 线程：只在主拍调用，实现不得分配、不得加锁、不得阻塞。返回非有限值时管理器按 1 处理。
    /// </para>
    /// </summary>
    public interface IPoolBudgetProvider
    {
        /// <summary>
        /// 取当前可用于预热的预算系数。1 表示没有压力，0 表示本拍暂停预热，中间值按比例缩放每拍数量。
        /// 抛出异常时管理器捕获并写 Error 日志，本拍按 1 处理并让失败计数加一。
        /// </summary>
        /// <returns>0 到 1 之间的系数，超出范围由管理器夹紧。</returns>
        float GetBudgetFactor();
    }
}
