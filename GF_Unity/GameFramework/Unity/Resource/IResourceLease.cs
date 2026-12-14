namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// 一次资源加载的租约，位于 Unity 层。由 <see cref="IResourceBackend"/> 的加载方法创建，交给
    /// <see cref="ResourceModule"/> 按引用计数持有；引用计数减到 0、资源池销毁或模块关闭时调用
    /// <see cref="Release"/>，底层 Addressables 句柄随即释放。
    /// <para>
    /// 职责：把「完成通知」「进度」「失败原因」和「释放句柄」收在一个对象里，让资源模块不直接认识
    /// Addressables 类型。实现由后端创建，调用方只读，不跨帧缓存字段以外的引用。
    /// </para>
    /// <para>
    /// 寿命与分配：每次加载分配一个租约对象，属于冷路径；<see cref="ResourceModule"/> 为每个资源键保存一个租约。
    /// 租约释放后所有成员仍可读，但 <see cref="Asset"/> 恒为 null。
    /// </para>
    /// <para>
    /// 线程：只在 Unity 主线程创建、读取和释放。完成回调由 Addressables 在 LateUpdate 阶段回到主线程，
    /// 本接口不提供跨线程通知。
    /// </para>
    /// </summary>
    public interface IResourceLease
    {
        /// <summary>
        /// 加载成功后得到的资源；未完成、失败或已释放时为 null。资源由底层句柄持有，
        /// 租约释放前一直有效，调用方不得自行销毁。
        /// </summary>
        UnityEngine.Object Asset { get; }

        /// <summary>加载是否已经结束。失败也算结束，用 <see cref="Error"/> 区分结果。</summary>
        bool IsDone { get; }

        /// <summary>加载进度，0 到 1；已结束或句柄已释放时为 1。</summary>
        float Progress { get; }

        /// <summary>失败原因；成功或仍在加载时为 null。文本直接进日志，不面向玩家本地化。</summary>
        string Error { get; }

        /// <summary>
        /// 释放底层句柄。引用计数归零时由 <see cref="ResourceModule"/> 调用，重复调用是空操作。
        /// 释放后调用方不得再使用 <see cref="Asset"/>。
        /// </summary>
        void Release();
    }
}
