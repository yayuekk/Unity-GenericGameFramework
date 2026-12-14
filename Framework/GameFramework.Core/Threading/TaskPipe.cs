using System;
using System.Threading;

namespace GameFramework.Threading
{
    /// <summary>
    /// 同管道串行发射器，位于 Core。对应 UE 的 <c>FPipe</c>：向同一条管道
    /// <see cref="Launch"/> 的任务按 FIFO 顺序执行，任意时刻最多一个在跑，即使工作线程有多条。
    /// <para>
    /// 实现是把「管道上一个任务」当作新任务的前驱，不另建队列。管道本身不持有任务对象，
    /// 只原子地保存最后一个节点凭证。
    /// </para>
    /// <para>
    /// 寿命与分配：由 <see cref="TaskGraphSystem.CreatePipe"/> 在冷路径创建，属于长生命；
    /// <see cref="Launch"/> 不分配。管道不需要显式关闭，图停止后不再 Launch 即可。
    /// </para>
    /// <para>
    /// 线程：<see cref="Launch"/> 任意线程可调用，多线程同时 Launch 仍保持 FIFO。
    /// 任务实际跑在创建管道时选定的 <see cref="TaskThread"/> 上。
    /// </para>
    /// </summary>
    public sealed class TaskPipe
    {
        /// <summary>本管道所属的任务图。创建后不更换。</summary>
        private readonly TaskGraphSystem _graph;

        /// <summary>本管道上的任务执行线程。创建后不更换。</summary>
        private readonly TaskThread _thread;

        /// <summary>
        /// 管道尾节点。高 32 位是版本，低 32 位是槽位索引；索引为 -1 表示还没有任务。
        /// 只通过原子操作读写。
        /// </summary>
        private long _tailPacked;

        /// <summary>创建一条空管道。只由 <see cref="TaskGraphSystem.CreatePipe"/> 调用。</summary>
        /// <param name="graph">所属任务图，不得为 null。</param>
        /// <param name="thread">本管道上任务的执行线程。</param>
        internal TaskPipe(TaskGraphSystem graph, TaskThread thread)
        {
            _graph = graph;
            _thread = thread;
            _tailPacked = PackEmptyTail();
        }

        /// <summary>本管道上的任务执行线程。</summary>
        public TaskThread Thread
        {
            get { return _thread; }
        }

        /// <summary>
        /// 向管道末尾追加一个任务。任意线程可调用，不分配。
        /// 新任务会等待管道上一个任务完成；第一个任务没有前驱，构造锁解开后立刻派发。
        /// 容量满时返回 <see cref="TaskHandle.Invalid"/>，不会破坏管道已有顺序。
        /// </summary>
        /// <param name="task">要执行的任务，不得为 null。执行完后图不再持有该对象。</param>
        /// <returns>新节点凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="task"/> 为 null。</exception>
        public TaskHandle Launch(IGraphTask task)
        {
            return _graph.LaunchInPipe(task, _thread, ref _tailPacked);
        }

        /// <summary>空管道尾的打包值：索引 -1，版本 0。</summary>
        /// <returns>可供 <see cref="Interlocked.Exchange(ref long, long)"/> 使用的初始尾。</returns>
        private static long PackEmptyTail()
        {
            return 0xFFFFFFFFL;
        }
    }
}
