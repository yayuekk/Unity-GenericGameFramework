namespace GameFramework.Diagnostics
{
    /// <summary>
    /// 性能压力变化观察者，位于 Core.Diagnostics。由业务或 Runtime 实现，
    /// 用 <see cref="PerformanceMonitor.Subscribe"/> 注册，在任一指标等级变化时被主拍同步回调。
    /// <para>
    /// 回调里禁止做重活、加载资源或再次进入 <see cref="PerformanceMonitor.Tick"/>。
    /// 按等级变化触发，不是每帧触发；参数用 <c>in</c> 传递，不产生装箱。
    /// 回调抛出的异常由监控器捕获，不会打断 Tick，也不会自动移除观察者。
    /// </para>
    /// </summary>
    public interface IPerformancePressureObserver
    {
        /// <summary>
        /// 压力等级发生变化时在主拍调用。初始采样也会触发一次。
        /// </summary>
        /// <param name="state">最新的三项压力，只在本次回调期间有效，调用方需要保存时自己拷贝。</param>
        void OnPressureChanged(in PerformancePressureState state);
    }
}
