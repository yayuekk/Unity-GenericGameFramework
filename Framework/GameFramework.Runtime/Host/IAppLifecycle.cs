namespace GameFramework.Runtime.Host
{
    /// <summary>
    /// 宿主生命周期端口，位于 Runtime。由 Unity 层或服务器入口实现，告诉 Runtime 暂停、焦点和退出状态；
    /// Runtime 不认识 <c>Application</c> 或进程信号，只读取这里暴露的查询结果。
    /// <para>
    /// 层：宿主端口。Unity 由隐藏的驱动对象接收 <c>OnApplicationPause</c> 和 <c>OnApplicationFocus</c>，
    /// 服务器由信号处理或主循环状态写入；Core 和 Runtime 都不出现条件编译或平台 API。
    /// </para>
    /// <para>
    /// 寿命：由宿主在创建组合根之前创建并持有，组合根只读不释放。状态字段由宿主自己维护。
    /// </para>
    /// <para>
    /// 线程：属性可能被任意工作线程读取，实现必须保证写入可见；读写都不分配。本端口不负责暂停游戏逻辑，
    /// 只报告状态，是否把增量按 0 处理由宿主或 Runtime 的驱动入口决定。
    /// </para>
    /// </summary>
    public interface IAppLifecycle
    {
        /// <summary>应用是否处于暂停状态。移动端切到后台、主机挂起时为 true。</summary>
        bool IsPaused { get; }

        /// <summary>应用是否拥有焦点。窗口切到后台时为 false，但通常不等于暂停。</summary>
        bool IsFocused { get; }

        /// <summary>应用是否正在退出。为 true 后宿主不再开始新的长任务。</summary>
        bool IsQuitting { get; }
    }
}
