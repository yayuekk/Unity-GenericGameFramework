using GameFramework.Runtime.Pool;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的对象池入口，位于 XLua 层。Lua 不能直接调用泛型 <c>Rent&lt;T&gt;</c>，所以这里只开放
    /// 池数量、预算系数和整体清空这些与类型无关的操作；具体对象的取还由 C# 侧完成。
    /// <para>
    /// 职责：读池模块诊断和销毁全部池。不创建池，也不持有任何池对象。
    /// 寿命与分配：只读属性一次字段读取，<see cref="DestroyAll"/> 属于冷路径。
    /// 线程：只允许 Unity 主线程调用，没有锁。
    /// </para>
    /// </summary>
    public static class LuaPool
    {
        /// <summary>当前存在的池数量，包含自动创建的池。</summary>
        public static int PoolCount
        {
            get { return PoolService.PoolCount; }
        }

        /// <summary>最近一次空池清理的累计秒数。</summary>
        public static double TotalSeconds
        {
            get { return PoolService.TotalSeconds; }
        }

        /// <summary>对象池使用的压力预算系数，0 到 1。</summary>
        public static float BudgetFactor
        {
            get { return PoolService.BudgetFactor; }
        }

        /// <summary>仍在排队等待分帧预热的池数量。</summary>
        public static int PrewarmQueueCount
        {
            get { return PoolService.PrewarmQueueCount; }
        }

        /// <summary>上一拍完成的预热对象数量。</summary>
        public static int LastPrewarmCount
        {
            get { return PoolService.LastPrewarmCount; }
        }

        /// <summary>累计预热创建的对象数量。</summary>
        public static long TotalPrewarmCreated
        {
            get { return PoolService.TotalPrewarmCreated; }
        }

        /// <summary>因预算不足未能执行的预热次数。</summary>
        public static int BudgetFailureCount
        {
            get { return PoolService.BudgetFailureCount; }
        }

        /// <summary>销毁全部缓存对象和池，正在借出的对象不受影响。属于冷路径，返回销毁数量。</summary>
        /// <returns>实际销毁的对象数量。</returns>
        public static int DestroyAll()
        {
            return PoolService.DestroyAll();
        }
    }
}
