using GameFramework.Threading;

namespace GameFramework.Runtime.Host
{
    /// <summary>
    /// 宿主主线程端口，位于 Runtime。由 Unity 层、服务器入口或自检程序实现，组合根只在启动期注入一次。
    /// Runtime 自己不创建线程、不猜哪个线程是主拍，需要判断线程或把结果送回主拍时只依赖本接口。
    /// <para>
    /// 层：宿主端口。Unity 用 PlayerLoop 的上游队列实现，服务器用逻辑 tick 线程实现；
    /// Core 和 Runtime 都不出现 <c>UnityEngine</c>。
    /// </para>
    /// <para>
    /// 寿命：由宿主在创建组合根之前创建并持有，一直活到组合根关闭之后；组合根不释放实现。
    /// </para>
    /// <para>
    /// 线程：两个成员都必须可以从任意线程调用，实现自己保证线程安全。<see cref="IsMainThread"/> 是只读查询，
    /// <see cref="TryPost"/> 是不阻塞的有界入队，不允许在调用方执行命令。
    /// </para>
    /// </summary>
    public interface IMainThread
    {
        /// <summary>
        /// 当前线程是否就是宿主主拍线程。只读查询，任意线程可调用，不分配。
        /// </summary>
        bool IsMainThread { get; }

        /// <summary>
        /// 把一条命令排进主拍队列，由宿主在自己的每一拍排空执行。任意线程可调用，不阻塞、不分配。
        /// 队列满时返回 false 并计数，不执行命令，也不丢弃已有命令。
        /// </summary>
        /// <param name="command">要执行的命令，不得为 null。入队后归宿主队列持有，执行完由生产者约定归还。</param>
        /// <returns>被接纳返回 true；队列已满返回 false。</returns>
        bool TryPost(IMainThreadCommand command);
    }
}
