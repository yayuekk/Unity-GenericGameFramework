namespace GameFramework.Pool
{
    /// <summary>
    /// 对象池条目的可选生命周期接口，位于 Core。类型实现本接口后，由 <see cref="PoolItemLifecycle{T}.Default"/>
    /// 生成的默认生命周期自动调用，不需要再单独注册委托。没有实现本接口的类型照常进出池，只是没有额外回调。
    /// <para>
    /// 驱动：只在主拍由 <see cref="ObjectPool{T}"/> 调用。实现方不持有池，也不得在回调里对同一个池做会改变
    /// 当前遍历结构的操作，例如把正在销毁的对象归还给同一个池。
    /// </para>
    /// <para>分配：回调本身不分配；实现方在回调里自行创建的临时对象按调用方的热路径规则处理。</para>
    /// </summary>
    public interface IPoolable
    {
        /// <summary>
        /// 对象从池中取出、即将交给调用方时调用。用于恢复启用状态、重置计时或绑定外部引用。
        /// 抛出的异常由对象池捕获并写 Error 日志，本次取出的对象会被销毁，调用方收到原异常。
        /// </summary>
        void OnRent();

        /// <summary>
        /// 对象归还到池之前调用。用于清空引用字段、停止计时或释放外部绑定。
        /// 抛出的异常由对象池捕获并写 Error 日志，本次归还的对象会被销毁，不进入缓存。
        /// </summary>
        void OnReturn();

        /// <summary>
        /// 对象不再被池保留时调用，发生在超出最大缓存数、空闲自动清空和销毁池的时候。
        /// 用于释放非托管资源或通知托管方。抛出的异常由对象池捕获并写 Error 日志，销毁流程继续。
        /// </summary>
        void OnDestroy();
    }
}
