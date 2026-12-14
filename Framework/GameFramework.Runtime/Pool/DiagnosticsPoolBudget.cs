using System;
using GameFramework.Pool;
using GameFramework.Runtime.Diagnostics;

namespace GameFramework.Runtime.Pool
{
    /// <summary>
    /// 把 Runtime 性能模块适配成 Core 对象池的预算端口，位于 Runtime。组合根创建对象池模块时注入，
    /// 让分帧预热按当前的总体压力缩放每拍数量，而 Core 不引用性能程序集。
    /// <para>
    /// 寿命：由 <see cref="PoolModule"/> 创建并持有，不释放性能服务；性能服务由组合根持有。
    /// </para>
    /// <para>线程：只在主拍调用，没有锁，不分配。</para>
    /// </summary>
    internal sealed class DiagnosticsPoolBudget : IPoolBudgetProvider
    {
        /// <summary>性能服务。由组合根提供，本适配器只读，不释放。</summary>
        private readonly IDiagnosticsService _diagnostics;

        /// <summary>
        /// 创建性能预算适配器。
        /// </summary>
        /// <param name="diagnostics">性能服务，不得为 null。调用方保留所有权，本适配器不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> 为 null。</exception>
        internal DiagnosticsPoolBudget(IDiagnosticsService diagnostics)
        {
            if (diagnostics == null)
            {
                throw new ArgumentNullException(nameof(diagnostics));
            }

            _diagnostics = diagnostics;
        }

        /// <summary>
        /// 取当前总体压力对应的预算系数，直接转发性能服务。主拍调用，零分配。
        /// </summary>
        /// <returns>0.15 到 1 之间的系数；第一个样本之前是 1。</returns>
        public float GetBudgetFactor()
        {
            return _diagnostics.GetBudgetFactor();
        }
    }
}
