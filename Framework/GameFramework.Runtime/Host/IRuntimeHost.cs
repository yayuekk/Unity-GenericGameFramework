namespace GameFramework.Runtime.Host
{
    /// <summary>
    /// 宿主端口集合，位于 Runtime。把主线程、生命周期和路径三个端口打成一个注入点，
    /// 组合根构造时接收一份，避免在构造参数里再排三个可选依赖。
    /// <para>
    /// 层：Runtime 定义的宿主契约。Unity 层的 <c>UnityRuntimeHost</c> 和服务器入口各自实现；
    /// Core 不引用本类型。
    /// </para>
    /// <para>
    /// 寿命：由宿主持有，至少活到组合根关闭之后；组合根只保存引用，不释放三个端口。
    /// 实现应是一次构造后不再替换字段的普通对象。
    /// </para>
    /// <para>
    /// 线程：三个属性只读，任意线程可读取。端口成员自身的线程要求由
    /// <see cref="IMainThread"/>、<see cref="IAppLifecycle"/> 和 <see cref="IPathProvider"/> 各自约定。
    /// </para>
    /// </summary>
    public interface IRuntimeHost
    {
        /// <summary>主线程端口，用于线程判断和把结果送回主拍。不得为 null。</summary>
        IMainThread MainThread { get; }

        /// <summary>生命周期端口，用于读取暂停、焦点和退出状态。不得为 null。</summary>
        IAppLifecycle Lifecycle { get; }

        /// <summary>路径端口，用于后续文件、缓存和存档模块。不得为 null。</summary>
        IPathProvider Paths { get; }
    }
}
