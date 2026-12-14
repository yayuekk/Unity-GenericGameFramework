using System;
using System.Threading;
using GameFramework.Async;
using GameFramework.Logging;
using GameFramework.Runtime.Tick;
using GameFramework.Threading;

namespace GameFramework.Runtime.Async
{
    /// <summary>
    /// 异步模块门面，位于 Runtime。把 Core 的 <see cref="AsyncSystem"/> 包装成可注册到
    /// <see cref="TickDriver"/> 的每拍接收者，宿主每拍驱动一次 <see cref="OnTick"/>。
    /// 工作项通过 <see cref="RunOnWorker(IWorkerJob, IAsyncCallback)"/> 交给 <see cref="TaskGraphSystem"/>，完成命令回到主拍后再派发回调。
    /// <para>
    /// 层：Runtime 只做组装和转发，不复制 Core 的槽位、组和派发算法；<see cref="AsyncSystem"/>
    /// 仍然可以单独使用。
    /// </para>
    /// <para>
    /// 寿命：由 Runtime 组合根在启动期创建并持有。槽位表、作业桥和取消源都在构造时一次分配。
    /// 任务图、线程池和邮筒由组合根创建，本模块不释放它们。
    /// </para>
    /// <para>
    /// 线程：<see cref="RunOnWorker(IWorkerJob, IAsyncCallback)"/> 和其它服务成员只在主拍调用。<see cref="IWorkerJob.Execute"/>
    /// 在工作线程上调用。每拍先 <see cref="TaskGraphSystem.Drain(int)"/> 排空已经回到主拍的完成命令，
    /// 再推进延迟。主拍不等待仍在跑的作业。
    /// </para>
    /// </summary>
    public sealed class AsyncModule : IAsyncService, ITickable
    {
        /// <summary>作业正常结束，主拍应回调。</summary>
        private const int OutcomeSuccess = 1;

        /// <summary>作业启动前或执行中看见取消，主拍不回调。</summary>
        private const int OutcomeCancelled = 2;

        /// <summary>作业抛异常，主拍不回调。</summary>
        private const int OutcomeFaulted = 3;

        /// <summary>异步原语。由本模块创建并持有，不对外暴露。</summary>
        private readonly AsyncSystem _async;

        /// <summary>任务图。工作项作为图节点提交。由组合根创建，本模块不释放。</summary>
        private readonly TaskGraphSystem _graph;

        /// <summary>主线程邮筒，必须是 <see cref="_graph"/> 正在排空的那一个。完成命令投到这里。</summary>
        private readonly MainThreadMailbox _mailbox;

        /// <summary>作业桥。构造时一次分配，提交时租出，完成命令执行后归还。只在主拍租还。</summary>
        private readonly WorkerBridge[] _bridges;

        /// <summary>完成命令，与 <see cref="_bridges"/> 下标一一对应。构造时一次分配。</summary>
        private readonly CompletionCommand[] _completions;

        /// <summary>空闲桥下标栈。只在主拍读写。</summary>
        private readonly int[] _freeBridges;

        /// <summary>空闲桥数量。</summary>
        private int _freeBridgeCount;

        /// <summary>邮筒投递失败、等主拍补执行的完成命令数量。工作线程和主拍都可能改。</summary>
        private int _strandedCount;

        /// <summary>1 表示还接受新的工作项。关闭后为 0。</summary>
        private int _accepting;

        /// <summary>
        /// 创建异步模块，并按容量预分配槽位和作业桥。任务图与邮筒由调用方持有。
        /// 构造属于启动期分配。
        /// </summary>
        /// <param name="graph">任务图，不得为 null。节点容量必须大于等于 <paramref name="capacity"/>。</param>
        /// <param name="mailbox">主线程邮筒，不得为 null，且必须是 <paramref name="graph"/> 所排空的那个。</param>
        /// <param name="capacity">同时存在的操作、组和工作项的上限，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="graph"/> 或 <paramref name="mailbox"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        /// <exception cref="ArgumentException">任务图或邮筒容量小于 <paramref name="capacity"/>。</exception>
        public AsyncModule(TaskGraphSystem graph, MainThreadMailbox mailbox, int capacity = 64)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            if (mailbox == null)
            {
                throw new ArgumentNullException(nameof(mailbox));
            }

            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "异步操作容量必须大于 0。");
            }

            if (graph.Capacity < capacity)
            {
                throw new ArgumentException("任务图节点容量必须大于等于异步操作容量。", nameof(graph));
            }

            if (mailbox.Capacity < capacity)
            {
                throw new ArgumentException("主线程邮筒容量必须大于等于异步操作容量。", nameof(mailbox));
            }

            _async = new AsyncSystem(capacity);
            _graph = graph;
            _mailbox = mailbox;
            _bridges = new WorkerBridge[capacity];
            _completions = new CompletionCommand[capacity];
            _freeBridges = new int[capacity];
            for (int i = 0; i < capacity; i++)
            {
                _bridges[i] = new WorkerBridge(this, i);
                _completions[i] = new CompletionCommand(this, i);
                _freeBridges[i] = capacity - 1 - i;
            }

            _freeBridgeCount = capacity;
            _accepting = 1;
        }

        /// <summary>尚未结束的延迟、工作项与组的数量。</summary>
        public int PendingCount
        {
            get { return _async.PendingCount; }
        }

        /// <summary>同时存在的操作、组和工作项的上限，构造时确定。</summary>
        public int Capacity
        {
            get { return _async.Capacity; }
        }

        /// <summary>创建一个取消作用域，也用作组合等待点。容量满时返回 <see cref="AsyncGroup.Invalid"/>。</summary>
        /// <returns>组凭证。用完后调用 <see cref="CancelGroup"/> 归还槽位。</returns>
        public AsyncGroup CreateGroup()
        {
            return _async.CreateGroup();
        }

        /// <summary>取消组、组内全部子操作并归还组槽位。已挂的 WhenAll 回调不会执行。组内工作项的取消源会被标成已取消。</summary>
        /// <param name="group">目标组。</param>
        /// <returns>真正取消了一个存在的组时返回 true。</returns>
        public bool CancelGroup(AsyncGroup group)
        {
            return _async.CancelGroup(group);
        }

        /// <summary>创建按秒计算的延迟，到期时在主拍回调一次。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="callback">完成回调，不得为 null。本模块不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle Delay(double seconds, IAsyncCallback callback)
        {
            return _async.Delay(seconds, callback);
        }

        /// <summary>创建按秒计算的延迟并挂进组；组取消时操作一并取消。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="callback">完成回调，不得为 null。本模块不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle Delay(double seconds, IAsyncCallback callback, AsyncGroup group)
        {
            return _async.Delay(seconds, callback, group);
        }

        /// <summary>创建按秒计算的延迟，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">完成回调，不得为 null。本模块只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle Delay(double seconds, Action<AsyncHandle> handler)
        {
            return _async.Delay(seconds, handler);
        }

        /// <summary>创建按秒计算的延迟，用无参委托接收完成回调。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="action">完成回调，不得为 null。本模块只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle Delay(double seconds, Action action)
        {
            return _async.Delay(seconds, action);
        }

        /// <summary>创建按秒计算的延迟并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">完成回调，不得为 null。本模块只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle Delay(double seconds, Action<AsyncHandle> handler, AsyncGroup group)
        {
            return _async.Delay(seconds, handler, group);
        }

        /// <summary>创建按秒计算的延迟并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="action">完成回调，不得为 null。本模块只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle Delay(double seconds, Action action, AsyncGroup group)
        {
            return _async.Delay(seconds, action, group);
        }

        /// <summary>创建按拍计算的延迟，经过指定拍数后在主拍回调一次。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本模块不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle DelayFrames(int frames, IAsyncCallback callback)
        {
            return _async.DelayFrames(frames, callback);
        }

        /// <summary>创建按拍计算的延迟并挂进组；组取消时操作一并取消。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本模块不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle DelayFrames(int frames, IAsyncCallback callback, AsyncGroup group)
        {
            return _async.DelayFrames(frames, callback, group);
        }

        /// <summary>创建按拍计算的延迟，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本模块只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler)
        {
            return _async.DelayFrames(frames, handler);
        }

        /// <summary>创建按拍计算的延迟，用无参委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本模块只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle DelayFrames(int frames, Action action)
        {
            return _async.DelayFrames(frames, action);
        }

        /// <summary>创建按拍计算的延迟并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本模块只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler, AsyncGroup group)
        {
            return _async.DelayFrames(frames, handler, group);
        }

        /// <summary>创建按拍计算的延迟并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本模块只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle DelayFrames(int frames, Action action, AsyncGroup group)
        {
            return _async.DelayFrames(frames, action, group);
        }

        /// <summary>等待下一拍完成。</summary>
        /// <param name="callback">完成回调，不得为 null。本模块不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle NextFrame(IAsyncCallback callback)
        {
            return _async.NextFrame(callback);
        }

        /// <summary>等待下一拍完成并挂进组。</summary>
        /// <param name="callback">完成回调，不得为 null。本模块不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle NextFrame(IAsyncCallback callback, AsyncGroup group)
        {
            return _async.NextFrame(callback, group);
        }

        /// <summary>等待下一拍完成，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="handler">完成回调，不得为 null。本模块只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle NextFrame(Action<AsyncHandle> handler)
        {
            return _async.NextFrame(handler);
        }

        /// <summary>等待下一拍完成，用无参委托接收完成回调。</summary>
        /// <param name="action">完成回调，不得为 null。本模块只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle NextFrame(Action action)
        {
            return _async.NextFrame(action);
        }

        /// <summary>等待下一拍完成并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="handler">完成回调，不得为 null。本模块只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle NextFrame(Action<AsyncHandle> handler, AsyncGroup group)
        {
            return _async.NextFrame(handler, group);
        }

        /// <summary>等待下一拍完成并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="action">完成回调，不得为 null。本模块只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        public AsyncHandle NextFrame(Action action, AsyncGroup group)
        {
            return _async.NextFrame(action, group);
        }

        /// <summary>
        /// 把作业提交到工作线程。作业返回后，完成命令在随后的主拍 <see cref="OnTick"/> 里触发
        /// <paramref name="callback"/>。主拍调用本方法不会等待作业结束。内联线程池上作业就在本次调用里执行，
        /// 回调仍要等主拍排空。容量满或线程池不接受时返回 <see cref="AsyncHandle.Invalid"/>。
        /// </summary>
        /// <param name="job">工作线程作业，不得为 null。执行期间本模块不改它的字段。</param>
        /// <param name="callback">主拍完成回调，不得为 null。取消和作业异常都不会调用它。</param>
        /// <returns>操作凭证。取消后凭证立即失效，工作线程可能还要再跑一小段才看见令牌。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        public AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback)
        {
            return RunOnWorker(job, callback, default, false, TaskPriority.Normal);
        }

        /// <summary>
        /// 把作业提交到工作线程并挂进组。组取消时作业的取消源被标成已取消，主拍不回调。
        /// </summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。取消和作业异常都不会调用它。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组已结束或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        public AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, AsyncGroup group)
        {
            return RunOnWorker(job, callback, group, true, TaskPriority.Normal);
        }

        /// <summary>
        /// 把作业按指定优先级提交到工作线程。主拍调用本方法不会等待作业结束。
        /// </summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。取消和作业异常都不会调用它。</param>
        /// <param name="priority">全局队列优先级。</param>
        /// <returns>操作凭证。取消后凭证立即失效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        public AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, TaskPriority priority)
        {
            return RunOnWorker(job, callback, default, false, priority);
        }

        /// <summary>把作业按指定优先级提交到工作线程并挂进组。</summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <param name="priority">全局队列优先级。</param>
        /// <returns>操作凭证；组已结束或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        public AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, AsyncGroup group, TaskPriority priority)
        {
            return RunOnWorker(job, callback, group, true, priority);
        }

        /// <summary>给组挂上「全部子操作进入终态」回调。只有第一次调用生效。</summary>
        /// <param name="group">目标组。</param>
        /// <param name="callback">完成回调，不得为 null。组被取消时不会回调。</param>
        /// <returns>回调挂上时返回 true。</returns>
        public bool WhenAll(AsyncGroup group, IAsyncCallback callback)
        {
            return _async.WhenAll(group, callback);
        }

        /// <summary>取消操作并立即归还槽位；取消的操作不会回调。工作项会同时标成已取消。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>真正取消了一个等待中的操作时返回 true。</returns>
        public bool Cancel(AsyncHandle handle)
        {
            return _async.Cancel(handle);
        }

        /// <summary>查询操作是否仍在等待。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>仍在等待时返回 true。</returns>
        public bool IsPending(AsyncHandle handle)
        {
            return _async.IsPending(handle);
        }

        /// <summary>取消全部操作与组，并请求仍在跑的工作项自行退出。正在 Tick 中调用返回 false。</summary>
        /// <returns>清空成功时返回 true。</returns>
        public bool Clear()
        {
            return _async.Clear();
        }

        /// <summary>
        /// 停止接受新的工作项。只由组合根在关闭时调用，业务不调用。
        /// 已提交的作业仍可能跑完并投递完成命令。
        /// </summary>
        public void Close()
        {
            Volatile.Write(ref _accepting, 0);
        }

        /// <summary>
        /// 工作线程已经停止、邮筒已经清空之后，把全部作业桥收回空闲栈。
        /// 只由组合根在 <see cref="Close"/> 之后调用。在此之后不能再 <see cref="RunOnWorker(IWorkerJob, IAsyncCallback)"/>。
        /// </summary>
        public void ReclaimBridges()
        {
            for (int i = 0; i < _bridges.Length; i++)
            {
                _freeBridges[i] = i;
                _completions[i].Abandon();
            }

            _freeBridgeCount = _bridges.Length;
            Volatile.Write(ref _strandedCount, 0);
        }

        /// <summary>
        /// 推进一拍：先排空已经回到主拍的完成命令，再扫描到期延迟并回调。
        /// 热路径，没有滞留完成命令时零分配。不等待仍在工作线程上的作业。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量，单位为秒。宿主暂停时传 0，按帧延迟仍然推进。</param>
        public void OnTick(double deltaSeconds)
        {
            _graph.Drain(int.MaxValue);
            RecoverStranded();
            _async.Tick(deltaSeconds);
        }

        /// <summary>
        /// 提交工作项的公共路径。先租桥再占槽位，任一步失败都把已经拿走的资源还回去。
        /// </summary>
        /// <param name="job">作业，调用方已确认非 null。</param>
        /// <param name="callback">回调，调用方已确认非 null。</param>
        /// <param name="group">目标组。</param>
        /// <param name="hasGroup">true 表示调用方传入了组参数。</param>
        /// <param name="priority">交给任务图的工作队列优先级。</param>
        /// <returns>操作凭证；无法提交时为无效凭证。</returns>
        private AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, AsyncGroup group, bool hasGroup, TaskPriority priority)
        {
            if (job == null)
            {
                throw new ArgumentNullException(nameof(job));
            }

            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (Volatile.Read(ref _accepting) == 0)
            {
                return AsyncHandle.Invalid;
            }

            int bridgeIndex = RentBridge();
            if (bridgeIndex < 0)
            {
                this.Warning("工作项桥已满，新的作业被忽略。");
                return AsyncHandle.Invalid;
            }

            WorkerBridge bridge = _bridges[bridgeIndex];
            bridge.Prepare(job);
            AsyncHandle handle = _async.BeginWorker(callback, group, hasGroup, bridge.Source);
            if (!handle.IsValid)
            {
                ReturnBridge(bridgeIndex);
                return AsyncHandle.Invalid;
            }

            bridge.Arm(handle);
            _completions[bridgeIndex].Arm();
            TaskHandle submitted = _graph.Submit(bridge, TaskThread.AnyWorker, priority);
            if (!submitted.IsValid)
            {
                this.Warning("任务图无法接纳工作项，本次提交被忽略。");
                _async.Cancel(handle);
                ReturnBridge(bridgeIndex);
                return AsyncHandle.Invalid;
            }

            return handle;
        }

        /// <summary>从空闲栈取一个桥。没有空闲桥时返回 -1。只在主拍调用。</summary>
        /// <returns>桥下标；栈空时为 -1。</returns>
        private int RentBridge()
        {
            if (_freeBridgeCount == 0)
            {
                return -1;
            }

            return _freeBridges[--_freeBridgeCount];
        }

        /// <summary>把桥还回空闲栈。只在主拍调用，而且每个租出的桥只还一次。</summary>
        /// <param name="index">桥下标。</param>
        private void ReturnBridge(int index)
        {
            _freeBridges[_freeBridgeCount++] = index;
        }

        /// <summary>
        /// 工作线程把完成命令投进邮筒失败时调用。主拍下一次 <see cref="OnTick"/> 会补执行。
        /// </summary>
        private void NoteStranded()
        {
            Interlocked.Increment(ref _strandedCount);
        }

        /// <summary>
        /// 把没能进邮筒的完成命令在主拍补执行。没有滞留项时只读一次计数就返回。
        /// </summary>
        private void RecoverStranded()
        {
            if (Volatile.Read(ref _strandedCount) == 0)
            {
                return;
            }

            for (int i = 0; i < _completions.Length; i++)
            {
                if (!_completions[i].TryConsumeStranded())
                {
                    continue;
                }

                Interlocked.Decrement(ref _strandedCount);
                _completions[i].Execute();
            }
        }

        /// <summary>
        /// 按完成命令记录的结果结束异步槽位。成功才进派发队列；取消或异常只把仍在等待的槽位取消掉，
        /// 这样组的 WhenAll 不会被一个已经失败的作业堵住。只在主拍调用。
        /// </summary>
        /// <param name="index">桥下标。</param>
        private void ApplyOutcome(int index)
        {
            WorkerBridge bridge = _bridges[index];
            int outcome = bridge.Outcome;
            AsyncHandle handle = bridge.Handle;
            if (outcome == OutcomeSuccess)
            {
                _async.TryCompleteWorker(handle);
                return;
            }

            if (_async.IsPending(handle))
            {
                _async.Cancel(handle);
            }
        }

        /// <summary>
        /// 一个可复用的作业桥。启动期按容量创建，租出后填入作业和令牌，作为图任务在工作线程上执行。
        /// 执行完把完成命令投进邮筒，自己不归还；归还发生在完成命令里。
        /// </summary>
        private sealed class WorkerBridge : IGraphTask
        {
            /// <summary>所属模块。</summary>
            private readonly AsyncModule _module;

            /// <summary>在模块数组里的下标。</summary>
            private readonly int _index;

            /// <summary>本桥固定的取消源。每次租出时重置世代。</summary>
            private readonly CancellationSource _source;

            /// <summary>本次作业。归还后置空，避免桥钉住调用方对象。</summary>
            private IWorkerJob? _job;

            /// <summary>本次签发的令牌。</summary>
            private GameFramework.Threading.CancellationToken _token;

            /// <summary>对应的异步凭证。槽位取消后凭证失效，完成命令用它判断还要不要回调。</summary>
            private AsyncHandle _handle;

            /// <summary>执行结果。<see cref="OutcomeSuccess"/>、<see cref="OutcomeCancelled"/> 或 <see cref="OutcomeFaulted"/>。</summary>
            private int _outcome;

            /// <summary>创建桥和它的取消源。只在模块构造时调用。</summary>
            /// <param name="module">所属模块，不得为 null。</param>
            /// <param name="index">数组下标。</param>
            internal WorkerBridge(AsyncModule module, int index)
            {
                _module = module;
                _index = index;
                _source = new CancellationSource();
            }

            /// <summary>本桥的取消源。异步槽位取消时由 <see cref="AsyncSystem"/> 调用它的 Cancel。</summary>
            internal CancellationSource Source
            {
                get { return _source; }
            }

            /// <summary>本次异步凭证。</summary>
            internal AsyncHandle Handle
            {
                get { return _handle; }
            }

            /// <summary>工作线程写下的结果。主拍在完成命令里读取。</summary>
            internal int Outcome
            {
                get { return Volatile.Read(ref _outcome); }
            }

            /// <summary>
            /// 租出时重置取消源并记下作业。令牌在重置之后签发，上一轮的旧令牌保持已取消。
            /// 只在主拍调用。
            /// </summary>
            /// <param name="job">本次作业，不得为 null。</param>
            /// <returns>本次令牌，会传给作业。</returns>
            internal GameFramework.Threading.CancellationToken Prepare(IWorkerJob job)
            {
                _source.Reset();
                _token = _source.Token;
                _job = job;
                _handle = default;
                Volatile.Write(ref _outcome, 0);
                return _token;
            }

            /// <summary>槽位分配成功后记下凭证。只在主拍、提交之前调用。</summary>
            /// <param name="handle">异步凭证。</param>
            internal void Arm(AsyncHandle handle)
            {
                _handle = handle;
            }

            /// <summary>
            /// 在工作线程上执行作业，然后把完成命令投进邮筒。作业抛出的异常在这里记下并写 Error 日志，
            /// 不再向外抛，避免内联模式把异常直接抛给提交方、导致图节点无法完成。
            /// </summary>
            public void Execute()
            {
                int outcome = OutcomeCancelled;
                IWorkerJob? job = _job;
                _job = null;
                if (job != null && !_token.IsCancellationRequested)
                {
                    try
                    {
                        job.Execute(_token);
                        outcome = OutcomeSuccess;
                    }
                    catch (Exception exception)
                    {
                        outcome = OutcomeFaulted;
                        this.Error(exception);
                    }
                }

                Volatile.Write(ref _outcome, outcome);
                CompletionCommand completion = _module._completions[_index];
                if (!_module._mailbox.Post(completion))
                {
                    completion.MarkStranded();
                    _module.NoteStranded();
                }
            }
        }

        /// <summary>
        /// 主拍完成命令。工作线程投进邮筒，<see cref="AsyncModule.OnTick"/> 排空时执行。
        /// 每个桥一张，重复投递由 <see cref="_entered"/> 挡住。
        /// </summary>
        private sealed class CompletionCommand : IMainThreadCommand
        {
            /// <summary>所属模块。</summary>
            private readonly AsyncModule _module;

            /// <summary>对应的桥下标。</summary>
            private readonly int _index;

            /// <summary>1 表示这张命令已经执行或被关闭丢弃。下次 <see cref="Arm"/> 清零。</summary>
            private int _entered;

            /// <summary>1 表示邮筒没接住，等主拍扫描。消费后清零。</summary>
            private int _stranded;

            /// <summary>创建完成命令。只在模块构造时调用。</summary>
            /// <param name="module">所属模块，不得为 null。</param>
            /// <param name="index">桥下标。</param>
            internal CompletionCommand(AsyncModule module, int index)
            {
                _module = module;
                _index = index;
            }

            /// <summary>提交前清掉上一轮的执行标记。只在主拍调用。</summary>
            internal void Arm()
            {
                Volatile.Write(ref _entered, 0);
                Volatile.Write(ref _stranded, 0);
            }

            /// <summary>关闭时作废命令，避免清空邮筒之后又执行一次并重复归还桥。</summary>
            internal void Abandon()
            {
                Volatile.Write(ref _entered, 1);
                Volatile.Write(ref _stranded, 0);
            }

            /// <summary>邮筒拒绝时由工作线程调用。</summary>
            internal void MarkStranded()
            {
                Volatile.Write(ref _stranded, 1);
            }

            /// <summary>主拍取走滞留标记。没滞留时返回 false。</summary>
            /// <returns>本次取到滞留标记时返回 true。</returns>
            internal bool TryConsumeStranded()
            {
                return Interlocked.Exchange(ref _stranded, 0) == 1;
            }

            /// <summary>
            /// 在主拍应用作业结果并归还桥。重复执行是空操作。
            /// </summary>
            public void Execute()
            {
                if (Interlocked.Exchange(ref _entered, 1) != 0)
                {
                    return;
                }

                _module.ApplyOutcome(_index);
                _module.ReturnBridge(_index);
            }
        }
    }
}
