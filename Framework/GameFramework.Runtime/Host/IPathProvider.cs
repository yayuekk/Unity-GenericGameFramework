namespace GameFramework.Runtime.Host
{
    /// <summary>
    /// 宿主路径端口，位于 Runtime。把持久化目录、只读资源目录和临时目录交给后续的文件、缓存、存档模块，
    /// 这些模块不直接调用 <c>UnityEngine.Application</c>，也不假设进程工作目录。
    /// <para>
    /// 层：宿主端口。Unity 用 <c>Application.persistentDataPath</c> 等三个目录实现，服务器用进程工作目录下的
    /// 约定路径实现。本版组合根只保存引用，还没有模块读取它。
    /// </para>
    /// <para>
    /// 寿命：由宿主创建并持有，路径字符串在构造时一次算好，属于启动期长生命分配；组合根不释放实现。
    /// </para>
    /// <para>
    /// 线程：所有成员只读，任意线程可调用，不分配。返回的字符串不得为 null，但目录不保证已经存在，
    /// 使用方自己决定是否创建。
    /// </para>
    /// </summary>
    public interface IPathProvider
    {
        /// <summary>可写且跨启动保留的目录，用于存档、设置和下载缓存。</summary>
        string PersistentDataPath { get; }

        /// <summary>随应用发布的只读资源目录，用于配置表和内置资源。</summary>
        string StreamingAssetsPath { get; }

        /// <summary>可写但随时可能被系统清理的临时目录，用于中间文件和热更下载暂存。</summary>
        string TemporaryCachePath { get; }
    }
}
