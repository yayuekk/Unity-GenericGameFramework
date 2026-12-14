using System;
using System.Threading;
using GameFramework.Logging;

namespace GameFramework.Threading
{
    /// <summary>
    /// 任务图调度原语，位于 Core。对应 UE 的 <c>FTaskGraphInterface</c>：节点带前驱计数，
    /// 计数归零才进入派发队列；完成时无锁地解锁全部后继。主拍不阻塞等待工作线程，
    /// 每拍用 <see cref="Drain"/> 执行已经回到主拍的节点，等价于不卡住游戏线程的
    /// <c>FFrameEndSync</c>。
    /// <para>
    /// 层：建立在 <see cref="WorkerPool"/> 和 <see cref="MainThreadMailbox"/> 之上，
    /// 不认识延迟、组和 Unity。工作线程与主拍之间只通过队列相连。
    /// </para>
    /// <para>
    /// 寿命与分配：节点表、后继边表、并行分片对象都在构造时一次分配，属于启动期长生命。
    /// 提交、完成、派发、排空都不分配。节点和边用带邮戳的无锁栈复用。
    /// </para>
    /// <para>
    /// 线程：<see cref="Submit(IGraphTask, TaskThread)"/>、<see cref="Join"/>、<see cref="ParallelFor(int, int, int, IParallelForBody)"/>、
    /// <see cref="CreatePipe"/> 任意线程可调用；<see cref="Drain"/> 只在主拍调用。
    /// 主拍上不出现锁。
    /// </para>
    /// </summary>
    public sealed class TaskGraphSystem
    {
        /// <summary>后继链表为空。</summary>
        private const int SuccessorEmpty = 0;

        /// <summary>节点已完成，新的后继不再挂上，调用方把该前驱视为已满足。</summary>
        private const int SuccessorCompleted = -1;

        /// <summary>槽位首次创建时的版本号。0 留给默认凭证。</summary>
        private const int InitialVersion = 1;

        /// <summary>每个节点允许挂上的后继边上限倍数。提交最多 4 个前驱，管道再加 1，8 倍足够。</summary>
        private const int EdgesPerNode = 8;

        /// <summary>工作线程池。AnyWorker 节点投到这里。由调用方创建并 Start，本类型不释放。</summary>
        private readonly WorkerPool _workers;

        /// <summary>主线程邮筒。MainThread 节点投到这里。由调用方创建，本类型不释放。</summary>
        private readonly MainThreadMailbox _mailbox;

        /// <summary>节点表。构造时按容量一次 new 每个节点，之后只复用。</summary>
        private readonly GraphNode[] _nodes;

        /// <summary>后继边表。构造时一次分配，用无锁栈复用。</summary>
        private readonly SuccessorEdge[] _edges;

        /// <summary>并行分片对象表。构造时一次 new，之后只复用。</summary>
        private readonly ParallelForChunk[] _chunks;

        /// <summary>节点空闲栈顶。高 32 位邮戳，低 32 位索引；索引 -1 表示空。</summary>
        private long _freeNodeHead;

        /// <summary>后继边空闲栈顶。高 32 位邮戳，低 32 位索引；索引 -1 表示空。</summary>
        private long _freeEdgeHead;

        /// <summary>并行分片空闲栈顶。高 32 位邮戳，低 32 位索引；索引 -1 表示空。</summary>
        private long _freeChunkHead;

        /// <summary>尚未完成的节点数量，跨线程加减。</summary>
        private int _pendingCount;

        /// <summary>已经完成的节点数量，跨线程累加。</summary>
        private long _completedCount;

        /// <summary>任务 Execute 抛异常的次数，跨线程累加。</summary>
        private long _faultedCount;

        /// <summary>派发时队列已满、改为就地执行的次数，跨线程累加。</summary>
        private long _droppedCount;

        /// <summary>当前线程正在派发的深度。大于 0 时新的派发进延迟链表，避免深递归。</summary>
        [ThreadStatic]
        private static int t_dispatchDepth;

        /// <summary>当前线程上被推迟的节点链表头。只在派发深度大于 0 时使用。</summary>
        [ThreadStatic]
        private static GraphNode? t_deferredHead;

        /// <summary>
        /// 创建任务图并按容量预分配节点、后继边和并行分片。构造属于启动期分配。
        /// 工作线程池和邮筒由调用方持有并释放，本类型只使用它们。
        /// </summary>
        /// <param name="workers">工作线程池，不得为 null。队列容量必须大于等于 <paramref name="nodeCapacity"/>。</param>
        /// <param name="mailbox">主线程邮筒，不得为 null。容量必须大于等于 <paramref name="nodeCapacity"/>。</param>
        /// <param name="nodeCapacity">同时存在的图节点上限，必须大于 0。创建后不扩容。</param>
        /// <exception cref="ArgumentNullException"><paramref name="workers"/> 或 <paramref name="mailbox"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="nodeCapacity"/> 小于等于 0。</exception>
        /// <exception cref="ArgumentException">工作队列或邮筒容量小于节点容量。</exception>
        public TaskGraphSystem(WorkerPool workers, MainThreadMailbox mailbox, int nodeCapacity)
        {
            if (workers == null)
            {
                throw new ArgumentNullException(nameof(workers));
            }

            if (mailbox == null)
            {
                throw new ArgumentNullException(nameof(mailbox));
            }

            if (nodeCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(nodeCapacity), "任务图节点容量必须大于 0。");
            }

            if (workers.QueueCapacity < nodeCapacity)
            {
                throw new ArgumentException("工作队列容量必须大于等于任务图节点容量。", nameof(workers));
            }

            if (mailbox.Capacity < nodeCapacity)
            {
                throw new ArgumentException("主线程邮筒容量必须大于等于任务图节点容量。", nameof(mailbox));
            }

            _workers = workers;
            _mailbox = mailbox;
            _nodes = new GraphNode[nodeCapacity];
            _edges = new SuccessorEdge[nodeCapacity * EdgesPerNode];
            _chunks = new ParallelForChunk[nodeCapacity];

            for (int i = 0; i < nodeCapacity; i++)
            {
                GraphNode node = new GraphNode(this, i);
                node.Version = InitialVersion;
                node.NextFree = i + 1;
                _nodes[i] = node;
                _chunks[i] = new ParallelForChunk(this, i)
                {
                    NextFree = i + 1,
                };
            }

            _nodes[nodeCapacity - 1].NextFree = -1;
            _chunks[nodeCapacity - 1].NextFree = -1;
            _freeNodeHead = 0;
            _freeChunkHead = 0;

            int edgeCount = _edges.Length;
            for (int i = 0; i < edgeCount; i++)
            {
                _edges[i].NextFree = i + 1;
            }

            _edges[edgeCount - 1].NextFree = -1;
            _freeEdgeHead = 0;
        }

        /// <summary>同时存在的图节点上限，构造时确定。</summary>
        public int Capacity
        {
            get { return _nodes.Length; }
        }

        /// <summary>尚未完成的节点数量。完成后减少。</summary>
        public int PendingCount
        {
            get { return Volatile.Read(ref _pendingCount); }
        }

        /// <summary>已经完成的节点数量。</summary>
        public long CompletedCount
        {
            get { return Interlocked.Read(ref _completedCount); }
        }

        /// <summary>任务 Execute 抛异常的次数。异常不会阻止后继派发。</summary>
        public long FaultedCount
        {
            get { return Interlocked.Read(ref _faultedCount); }
        }

        /// <summary>派发时队列已满、改为就地执行的次数。</summary>
        public long DroppedCount
        {
            get { return Interlocked.Read(ref _droppedCount); }
        }

        /// <summary>
        /// 拷贝一份任务图诊断快照。任意线程可调用，不分配。待处理数量在并发下是估算。
        /// </summary>
        /// <returns>调用当下的计数。</returns>
        public TaskGraphStats CopyStats()
        {
            return new TaskGraphStats(PendingCount, CompletedCount, FaultedCount, DroppedCount);
        }

        /// <summary>
        /// 提交一个没有前驱的任务，使用普通优先级。任意线程可调用，不分配。容量满时返回
        /// <see cref="TaskHandle.Invalid"/> 并写 Warning。
        /// </summary>
        /// <param name="task">要执行的任务，不得为 null。执行完后图不再持有该对象。</param>
        /// <param name="thread">执行线程。</param>
        /// <returns>节点凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="task"/> 为 null。</exception>
        public TaskHandle Submit(IGraphTask task, TaskThread thread)
        {
            return Submit(task, thread, TaskPriority.Normal);
        }

        /// <summary>
        /// 提交一个没有前驱的任务，并指定工作队列优先级。主拍节点忽略优先级。
        /// 任意线程可调用，不分配。容量满时返回 <see cref="TaskHandle.Invalid"/> 并写 Warning。
        /// </summary>
        /// <param name="task">要执行的任务，不得为 null。执行完后图不再持有该对象。</param>
        /// <param name="thread">执行线程。</param>
        /// <param name="priority">工作线程全局队列的优先级。由工作线程自己解锁的后继会进本地队列，不再按这个值插队。</param>
        /// <returns>节点凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="task"/> 为 null。</exception>
        public TaskHandle Submit(IGraphTask task, TaskThread thread, TaskPriority priority)
        {
            if (task == null)
            {
                throw new ArgumentNullException(nameof(task));
            }

            return SubmitCore(task, TaskHandleArray.Empty, thread, priority);
        }

        /// <summary>
        /// 提交一个带前驱的任务，使用普通优先级。任意线程可调用，不分配。前驱全部完成、计数归零后才派发。
        /// 无效或已完成的前驱视为已满足。容量满时返回 <see cref="TaskHandle.Invalid"/> 并写 Warning。
        /// </summary>
        /// <param name="task">要执行的任务，不得为 null。执行完后图不再持有该对象。</param>
        /// <param name="prerequisites">前驱集合，最多四个。需要更多时先 <see cref="Join"/>。</param>
        /// <param name="thread">执行线程。</param>
        /// <returns>节点凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="task"/> 为 null。</exception>
        public TaskHandle Submit(IGraphTask task, TaskHandleArray prerequisites, TaskThread thread)
        {
            return Submit(task, prerequisites, thread, TaskPriority.Normal);
        }

        /// <summary>
        /// 提交一个带前驱的任务，并指定工作队列优先级。任意线程可调用，不分配。
        /// 前驱全部完成、计数归零后才派发。无效或已完成的前驱视为已满足。
        /// 容量满时返回 <see cref="TaskHandle.Invalid"/> 并写 Warning。
        /// </summary>
        /// <param name="task">要执行的任务，不得为 null。执行完后图不再持有该对象。</param>
        /// <param name="prerequisites">前驱集合，最多四个。需要更多时先 <see cref="Join"/>。</param>
        /// <param name="thread">执行线程。</param>
        /// <param name="priority">工作线程全局队列的优先级。</param>
        /// <returns>节点凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="task"/> 为 null。</exception>
        public TaskHandle Submit(IGraphTask task, TaskHandleArray prerequisites, TaskThread thread, TaskPriority priority)
        {
            if (task == null)
            {
                throw new ArgumentNullException(nameof(task));
            }

            return SubmitCore(task, prerequisites, thread, priority);
        }

        /// <summary>
        /// 创建一个空的汇合节点，在前驱全部完成时完成。对应 UE 里没有任务体的 <c>FGraphEvent</c>。
        /// 没有前驱时会立刻完成。任意线程可调用，不分配。
        /// </summary>
        /// <param name="prerequisites">要等待的前驱。无效或已完成的凭证视为已满足。</param>
        /// <returns>汇合凭证。容量满时为无效凭证。</returns>
        public TaskHandle Join(TaskHandleArray prerequisites)
        {
            return SubmitCore(null, prerequisites, TaskThread.AnyWorker, TaskPriority.Normal);
        }

        /// <summary>
        /// 把整数区间按批次切开，提交到工作线程并行执行，返回全部批次完成时的汇合凭证。
        /// 任意线程可调用。批次对象从启动期池取出，热路径不分配。
        /// <para>
        /// 区间长度为 0、单批次、或线程池处于内联模式时，在调用方线程顺序执行，仍返回一个已完成的汇合凭证。
        /// 主拍调用本方法不会等待工作线程；用返回的凭证作为后继前驱，或在后续 <see cref="Drain"/> 观察完成。
        /// </para>
        /// </summary>
        /// <param name="count">元素数量，必须大于等于 0。从 0 开始。</param>
        /// <param name="batchSize">每批次最多处理多少元素，必须大于 0。</param>
        /// <param name="body">区间工作，不得为 null。不同批次可能同时执行。</param>
        /// <returns>全部批次完成时的汇合凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> 为负数，或 <paramref name="batchSize"/> 小于等于 0。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="body"/> 为 null。</exception>
        public TaskHandle ParallelFor(int count, int batchSize, IParallelForBody body)
        {
            return ParallelFor(0, count, batchSize, body);
        }

        /// <summary>
        /// 把整数区间按批次切开，提交到工作线程并行执行，返回全部批次完成时的汇合凭证。
        /// 任意线程可调用。批次对象从启动期池取出，热路径不分配。
        /// </summary>
        /// <param name="start">起始下标，必须大于等于 0。</param>
        /// <param name="count">元素数量，必须大于等于 0。</param>
        /// <param name="batchSize">每批次最多处理多少元素，必须大于 0。</param>
        /// <param name="body">区间工作，不得为 null。不同批次可能同时执行。</param>
        /// <returns>全部批次完成时的汇合凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> 为负数，<paramref name="count"/> 为负数，或 <paramref name="batchSize"/> 小于等于 0。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="body"/> 为 null。</exception>
        public TaskHandle ParallelFor(int start, int count, int batchSize, IParallelForBody body)
        {
            if (start < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(start), "并行起始下标不能为负数。");
            }

            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count), "并行元素数量不能为负数。");
            }

            if (batchSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(batchSize), "并行批次大小必须大于 0。");
            }

            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            if (count == 0)
            {
                return Join(TaskHandleArray.Empty);
            }

            if (count <= batchSize || _workers.IsInline)
            {
                body.Execute(start, count);
                return Join(TaskHandleArray.Empty);
            }

            int batchCount = count / batchSize;
            if (count % batchSize != 0)
            {
                batchCount++;
            }

            int maxBatches = _chunks.Length - 1;
            if (batchCount > maxBatches)
            {
                batchSize = count / maxBatches;
                if (count % maxBatches != 0)
                {
                    batchSize++;
                }

                batchCount = count / batchSize;
                if (count % batchSize != 0)
                {
                    batchCount++;
                }
            }

            GraphNode? join = AllocateNode(null, batchCount + 1, TaskThread.AnyWorker);
            if (join == null)
            {
                return TaskHandle.Invalid;
            }

            TaskHandle joinHandle = new TaskHandle(this, join.Index, join.Version);
            int remaining = count;
            int cursor = start;
            for (int i = 0; i < batchCount; i++)
            {
                int slice = remaining < batchSize ? remaining : batchSize;
                remaining -= slice;
                ParallelForChunk? chunk = TryRentChunk(body, cursor, slice);
                cursor += slice;
                if (chunk == null)
                {
                    body.Execute(cursor - slice, slice);
                    DecrementAndMaybeDispatch(join);
                    continue;
                }

                TaskHandle chunkHandle = SubmitCore(chunk, TaskHandleArray.Empty, TaskThread.AnyWorker, TaskPriority.Normal);
                if (!chunkHandle.IsValid)
                {
                    chunk.Reset();
                    ReturnChunk(chunk);
                    body.Execute(cursor - slice, slice);
                    DecrementAndMaybeDispatch(join);
                    continue;
                }

                if (!TryAddSuccessor(chunkHandle, join))
                {
                    DecrementAndMaybeDispatch(join);
                }
            }

            DecrementAndMaybeDispatch(join);
            return joinHandle;
        }

        /// <summary>
        /// 创建一条 FIFO 管道。冷路径，分配一个管道对象，之后 <see cref="TaskPipe.Launch"/> 不分配。
        /// </summary>
        /// <param name="thread">管道上任务的执行线程。</param>
        /// <returns>空管道。由调用方持有，图不释放它。</returns>
        public TaskPipe CreatePipe(TaskThread thread)
        {
            return new TaskPipe(this, thread);
        }

        /// <summary>
        /// 在主拍排空已经投到邮筒的图节点，按投递顺序执行。不等待仍在工作线程上的节点。
        /// 属于热路径，正常情况零分配。对应不阻塞的帧末汇合点。
        /// </summary>
        /// <param name="maxCommands">本次最多执行多少条主拍节点，必须大于 0。</param>
        /// <returns>本次实际执行的主拍节点数量。</returns>
        public int Drain(int maxCommands = int.MaxValue)
        {
            return _mailbox.Drain(maxCommands);
        }

        /// <summary>节点是否仍在等待或执行。凭证无效、已完成、槽位复用都返回 false。</summary>
        /// <param name="handle">要查询的凭证。</param>
        /// <returns>仍属于本次提交且尚未完成时返回 true。</returns>
        public bool IsPending(TaskHandle handle)
        {
            GraphNode? node = TryGetLiveNode(handle);
            if (node == null)
            {
                return false;
            }

            long packed = Volatile.Read(ref node.SuccessorPacked);
            return SuccessorHead(packed) != SuccessorCompleted;
        }

        /// <summary>节点是否已经完成。无效凭证返回 false；槽位复用视为原节点已完成。</summary>
        /// <param name="handle">要查询的凭证。</param>
        /// <returns>节点已完成或槽位已复用时返回 true。</returns>
        public bool IsComplete(TaskHandle handle)
        {
            if (handle.Owner != this || handle.Version <= 0)
            {
                return false;
            }

            if ((uint)handle.Index >= (uint)_nodes.Length)
            {
                return false;
            }

            GraphNode node = _nodes[handle.Index];
            if (Volatile.Read(ref node.Version) != handle.Version)
            {
                return true;
            }

            long packed = Volatile.Read(ref node.SuccessorPacked);
            return SuccessorHead(packed) == SuccessorCompleted;
        }

        /// <summary>
        /// 向管道追加一个任务：分配节点、原子交换尾凭证、把旧尾挂成前驱、解开构造锁。
        /// 只由 <see cref="TaskPipe.Launch"/> 调用。
        /// </summary>
        /// <param name="task">要执行的任务，不得为 null。</param>
        /// <param name="thread">管道选定的执行线程。</param>
        /// <param name="tailPacked">管道尾的打包凭证，本方法会原子替换。</param>
        /// <returns>新节点凭证。容量满时为无效凭证。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="task"/> 为 null。</exception>
        internal TaskHandle LaunchInPipe(IGraphTask task, TaskThread thread, ref long tailPacked)
        {
            if (task == null)
            {
                throw new ArgumentNullException(nameof(task));
            }

            GraphNode? node = AllocateNode(task, 2, thread);
            if (node == null)
            {
                return TaskHandle.Invalid;
            }

            TaskHandle handle = new TaskHandle(this, node.Index, node.Version);
            long newTail = ((long)handle.Version << 32) | (uint)handle.Index;
            long oldPacked = Interlocked.Exchange(ref tailPacked, newTail);
            int oldIndex = (int)oldPacked;
            int oldVersion = (int)(oldPacked >> 32);
            if (oldIndex >= 0)
            {
                TaskHandle previous = new TaskHandle(this, oldIndex, oldVersion);
                if (!TryAddSuccessor(previous, node))
                {
                    DecrementAndMaybeDispatch(node);
                }
            }
            else
            {
                DecrementAndMaybeDispatch(node);
            }

            DecrementAndMaybeDispatch(node);
            return handle;
        }

        /// <summary>
        /// 从空闲栈取出一个节点并填入任务、前驱计数和执行线程。容量满时写 Warning 并返回 null。
        /// 任意线程可调用，不分配。
        /// </summary>
        /// <param name="task">可执行体，汇合节点为 null。</param>
        /// <param name="prerequisiteCount">前驱计数，含构造锁，必须大于 0。</param>
        /// <param name="thread">执行线程。</param>
        /// <param name="priority">工作队列优先级。主拍节点派发时不读取。</param>
        /// <returns>已占用的节点；容量满时为 null。</returns>
        internal GraphNode? AllocateNode(IGraphTask? task, int prerequisiteCount, TaskThread thread, TaskPriority priority = TaskPriority.Normal)
        {
            int index = TryPopIndex(ref _freeNodeHead, _nodes);
            if (index < 0)
            {
                this.Warning("任务图节点已满，新的任务被忽略。");
                return null;
            }

            GraphNode node = _nodes[index];
            node.Task = task;
            node.Thread = thread;
            node.Priority = priority;
            node.NextDeferred = null;
            Volatile.Write(ref node.PrerequisiteCount, prerequisiteCount);
            Volatile.Write(ref node.SuccessorPacked, PackSuccessor(node.Version, SuccessorEmpty));
            Interlocked.Increment(ref _pendingCount);
            return node;
        }

        /// <summary>
        /// 尝试把 <paramref name="successor"/> 挂到前驱的后继链表。前驱已完成、凭证过期或边表满时返回 false，
        /// 调用方应把该前驱视为已满足并递减后继计数。任意线程可调用，不分配。
        /// </summary>
        /// <param name="predecessor">前驱凭证。</param>
        /// <param name="successor">等待该前驱的节点，不得为 null。</param>
        /// <returns>成功挂上返回 true；前驱已完成或无法挂上返回 false。</returns>
        internal bool TryAddSuccessor(TaskHandle predecessor, GraphNode successor)
        {
            if (predecessor.Owner != this || predecessor.Version <= 0)
            {
                return false;
            }

            if ((uint)predecessor.Index >= (uint)_nodes.Length)
            {
                return false;
            }

            GraphNode pred = _nodes[predecessor.Index];
            int edgeIndex = TryPopEdge();
            if (edgeIndex < 0)
            {
                this.Warning("任务图后继边已满，把该前驱视为已完成。");
                return false;
            }

            ref SuccessorEdge edge = ref _edges[edgeIndex];
            edge.TargetIndex = successor.Index;
            edge.TargetVersion = successor.Version;

            while (true)
            {
                long packed = Volatile.Read(ref pred.SuccessorPacked);
                int packedVersion = SuccessorVersion(packed);
                int head = SuccessorHead(packed);
                if (packedVersion != predecessor.Version || head == SuccessorCompleted)
                {
                    PushEdge(edgeIndex);
                    return false;
                }

                edge.Next = head;
                long newPacked = PackSuccessor(packedVersion, edgeIndex + 1);
                if (Interlocked.CompareExchange(ref pred.SuccessorPacked, newPacked, packed) == packed)
                {
                    return true;
                }
            }
        }

        /// <summary>
        /// 前驱计数减一，归零时派发。任意线程可调用。构造阶段用额外的 +1 保证循环挂前驱时不会提前派发。
        /// </summary>
        /// <param name="node">要递减的节点，不得为 null。</param>
        internal void DecrementAndMaybeDispatch(GraphNode node)
        {
            int remaining = Interlocked.Decrement(ref node.PrerequisiteCount);
            if (remaining == 0)
            {
                Dispatch(node);
                return;
            }

            if (remaining < 0)
            {
                this.Error("任务图节点的前驱计数被多减了一次。");
            }
        }

        /// <summary>
        /// 执行节点上的任务体（如果有），然后完成并解锁后继。由工作项和主拍命令入口调用。
        /// 任务体抛出的异常被捕获并计数，节点仍然完成。
        /// </summary>
        /// <param name="node">要执行的节点，不得为 null。</param>
        internal void ExecuteNode(GraphNode node)
        {
            IGraphTask? task = node.Task;
            node.Task = null;
            if (task != null)
            {
                try
                {
                    task.Execute();
                }
                catch (Exception exception)
                {
                    Interlocked.Increment(ref _faultedCount);
                    this.Error(exception);
                }
            }

            CompleteAndUnlock(node);
        }

        /// <summary>提交的公共路径：分配节点、挂前驱、解开构造锁。</summary>
        /// <param name="task">可执行体，汇合节点为 null。</param>
        /// <param name="prerequisites">前驱集合。</param>
        /// <param name="thread">执行线程。</param>
        /// <param name="priority">工作队列优先级。</param>
        /// <returns>节点凭证。容量满时为无效凭证。</returns>
        private TaskHandle SubmitCore(IGraphTask? task, TaskHandleArray prerequisites, TaskThread thread, TaskPriority priority)
        {
            GraphNode? node = AllocateNode(task, prerequisites.Count + 1, thread, priority);
            if (node == null)
            {
                return TaskHandle.Invalid;
            }

            TaskHandle handle = new TaskHandle(this, node.Index, node.Version);
            int count = prerequisites.Count;
            for (int i = 0; i < count; i++)
            {
                if (!TryAddSuccessor(prerequisites[i], node))
                {
                    DecrementAndMaybeDispatch(node);
                }
            }

            DecrementAndMaybeDispatch(node);
            return handle;
        }

        /// <summary>
        /// 把节点送进对应队列。当前线程已在派发中时先挂到延迟链表，避免深递归撑爆栈。
        /// </summary>
        /// <param name="node">计数已归零、可以执行的节点，不得为 null。</param>
        private void Dispatch(GraphNode node)
        {
            if (t_dispatchDepth > 0)
            {
                node.NextDeferred = t_deferredHead;
                t_deferredHead = node;
                return;
            }

            t_dispatchDepth = 1;
            try
            {
                DispatchCore(node);
                while (true)
                {
                    GraphNode? next = t_deferredHead;
                    if (next == null)
                    {
                        break;
                    }

                    t_deferredHead = next.NextDeferred;
                    next.NextDeferred = null;
                    next.Owner.DispatchCore(next);
                }
            }
            finally
            {
                t_dispatchDepth = 0;
            }
        }

        /// <summary>
        /// 空节点就地完成；主拍节点投邮筒；工作线程节点投线程池。队列满时就地执行并计数。
        /// </summary>
        /// <param name="node">计数已归零的节点，不得为 null。</param>
        private void DispatchCore(GraphNode node)
        {
            if (node.Task == null)
            {
                CompleteAndUnlock(node);
                return;
            }

            if (node.Thread == TaskThread.MainThread)
            {
                if (_mailbox.Post(node))
                {
                    return;
                }

                Interlocked.Increment(ref _droppedCount);
                this.Warning("主线程邮筒已满，任务图节点改为就地执行。");
                ExecuteNode(node);
                return;
            }

            if (_workers.TryEnqueue(node, node.Priority))
            {
                return;
            }

            if (_workers.IsRunning)
            {
                Interlocked.Increment(ref _droppedCount);
                this.Warning("工作队列已满，任务图节点改为就地执行。");
            }

            ExecuteNode(node);
        }

        /// <summary>
        /// 把后继链表原子地换成「已完成」哨兵，按链表解锁后继，然后归还节点。
        /// 与 <see cref="TryAddSuccessor"/> 的竞态由哨兵保证：完成之后新挂上的请求会失败并自行递减。
        /// </summary>
        /// <param name="node">刚执行完或没有任务体的节点，不得为 null。</param>
        private void CompleteAndUnlock(GraphNode node)
        {
            int version = Volatile.Read(ref node.Version);
            long packed;
            while (true)
            {
                packed = Volatile.Read(ref node.SuccessorPacked);
                int packedVersion = SuccessorVersion(packed);
                int head = SuccessorHead(packed);
                if (packedVersion != version || head == SuccessorCompleted)
                {
                    return;
                }

                long completed = PackSuccessor(version, SuccessorCompleted);
                if (Interlocked.CompareExchange(ref node.SuccessorPacked, completed, packed) == packed)
                {
                    break;
                }
            }

            int cursor = SuccessorHead(packed);
            while (cursor > 0)
            {
                int edgeIndex = cursor - 1;
                ref SuccessorEdge edge = ref _edges[edgeIndex];
                int next = edge.Next;
                int targetIndex = edge.TargetIndex;
                int targetVersion = edge.TargetVersion;
                PushEdge(edgeIndex);
                if ((uint)targetIndex < (uint)_nodes.Length)
                {
                    GraphNode target = _nodes[targetIndex];
                    if (Volatile.Read(ref target.Version) == targetVersion)
                    {
                        DecrementAndMaybeDispatch(target);
                    }
                }

                cursor = next;
            }

            Recycle(node);
        }

        /// <summary>完成节点：清引用、版本自增、归还空闲栈、更新计数。</summary>
        /// <param name="node">已解锁后继的节点，不得为 null。</param>
        private void Recycle(GraphNode node)
        {
            node.Task = null;
            node.NextDeferred = null;
            Volatile.Write(ref node.PrerequisiteCount, 0);
            BumpVersion(node);
            Interlocked.Decrement(ref _pendingCount);
            Interlocked.Increment(ref _completedCount);
            PushIndex(ref _freeNodeHead, node, node.Index);
        }

        /// <summary>槽位版本加一，溢出时回到 1，避免版本 0 与无效凭证混淆。</summary>
        /// <param name="node">要更新版本的节点，不得为 null。</param>
        private static void BumpVersion(GraphNode node)
        {
            int current;
            int next;
            do
            {
                current = Volatile.Read(ref node.Version);
                next = current == int.MaxValue ? InitialVersion : current + 1;
            }
            while (Interlocked.CompareExchange(ref node.Version, next, current) != current);
        }

        /// <summary>凭证是否仍指向当前占用该槽位的节点。过期或越界返回 null。</summary>
        /// <param name="handle">要解析的凭证。</param>
        /// <returns>仍有效的节点；否则 null。</returns>
        private GraphNode? TryGetLiveNode(TaskHandle handle)
        {
            if (handle.Owner != this || handle.Version <= 0)
            {
                return null;
            }

            if ((uint)handle.Index >= (uint)_nodes.Length)
            {
                return null;
            }

            GraphNode node = _nodes[handle.Index];
            if (Volatile.Read(ref node.Version) != handle.Version)
            {
                return null;
            }

            return node;
        }

        /// <summary>从并行分片池取出一个对象并填入区间。池空时返回 null，调用方改为就地执行该批次。</summary>
        /// <param name="body">区间工作，不得为 null。</param>
        /// <param name="start">本批次起始下标。</param>
        /// <param name="count">本批次元素数量。</param>
        /// <returns>已填好的分片；池空时为 null。</returns>
        private ParallelForChunk? TryRentChunk(IParallelForBody body, int start, int count)
        {
            int index = TryPopIndex(ref _freeChunkHead, _chunks);
            if (index < 0)
            {
                return null;
            }

            ParallelForChunk chunk = _chunks[index];
            chunk.Body = body;
            chunk.Start = start;
            chunk.Count = count;
            return chunk;
        }

        /// <summary>归还并行分片。只由分片自己的 Execute 在 finally 里调用。</summary>
        /// <param name="chunk">要归还的分片，不得为 null。</param>
        private void ReturnChunk(ParallelForChunk chunk)
        {
            chunk.Reset();
            PushIndex(ref _freeChunkHead, chunk, chunk.Index);
        }

        /// <summary>从后继边空闲栈弹出一个下标。空时返回 -1。</summary>
        /// <returns>边下标；没有空闲边时为 -1。</returns>
        private int TryPopEdge()
        {
            while (true)
            {
                long packed = Volatile.Read(ref _freeEdgeHead);
                int index = (int)packed;
                if (index < 0)
                {
                    return -1;
                }

                int next = _edges[index].NextFree;
                int stamp = (int)(packed >> 32);
                long replacement = ((long)(stamp + 1) << 32) | (uint)next;
                if (Interlocked.CompareExchange(ref _freeEdgeHead, replacement, packed) == packed)
                {
                    return index;
                }
            }
        }

        /// <summary>把一条后继边还回空闲栈。</summary>
        /// <param name="index">边下标。</param>
        private void PushEdge(int index)
        {
            _edges[index].TargetIndex = 0;
            _edges[index].TargetVersion = 0;
            while (true)
            {
                long packed = Volatile.Read(ref _freeEdgeHead);
                int head = (int)packed;
                _edges[index].NextFree = head;
                int stamp = (int)(packed >> 32);
                long replacement = ((long)(stamp + 1) << 32) | (uint)index;
                if (Interlocked.CompareExchange(ref _freeEdgeHead, replacement, packed) == packed)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// 从带邮戳的无锁栈弹出一个下标。数组元素必须能提供 <c>NextFree</c>。
        /// 节点和分片对象都走这条路径。
        /// </summary>
        /// <typeparam name="T">带 NextFree 的池化对象。</typeparam>
        /// <param name="head">栈顶打包值。</param>
        /// <param name="items">对象表。</param>
        /// <returns>弹出的下标；栈空时为 -1。</returns>
        private static int TryPopIndex<T>(ref long head, T[] items)
            where T : class, IFreeListNode
        {
            while (true)
            {
                long packed = Volatile.Read(ref head);
                int index = (int)packed;
                if (index < 0)
                {
                    return -1;
                }

                int next = items[index].NextFree;
                int stamp = (int)(packed >> 32);
                long replacement = ((long)(stamp + 1) << 32) | (uint)next;
                if (Interlocked.CompareExchange(ref head, replacement, packed) == packed)
                {
                    return index;
                }
            }
        }

        /// <summary>把一个下标压回带邮戳的无锁栈。</summary>
        /// <typeparam name="T">带 NextFree 的池化对象。</typeparam>
        /// <param name="head">栈顶打包值。</param>
        /// <param name="item">被归还的对象，用来写 NextFree。</param>
        /// <param name="index">对象下标。</param>
        private static void PushIndex<T>(ref long head, T item, int index)
            where T : class, IFreeListNode
        {
            while (true)
            {
                long packed = Volatile.Read(ref head);
                int current = (int)packed;
                item.NextFree = current;
                int stamp = (int)(packed >> 32);
                long replacement = ((long)(stamp + 1) << 32) | (uint)index;
                if (Interlocked.CompareExchange(ref head, replacement, packed) == packed)
                {
                    return;
                }
            }
        }

        /// <summary>把节点版本和后继链表头打成一个 64 位值，供 CAS 使用。</summary>
        /// <param name="version">节点当前版本。</param>
        /// <param name="head">0 表示空，-1 表示已完成，大于 0 表示边下标加一。</param>
        /// <returns>高 32 位版本、低 32 位链表头。</returns>
        private static long PackSuccessor(int version, int head)
        {
            return ((long)version << 32) | (uint)head;
        }

        /// <summary>从打包值取出节点版本。</summary>
        /// <param name="packed">SuccessorPacked。</param>
        /// <returns>打包时的版本。</returns>
        private static int SuccessorVersion(long packed)
        {
            return (int)(packed >> 32);
        }

        /// <summary>从打包值取出后继链表头。</summary>
        /// <param name="packed">SuccessorPacked。</param>
        /// <returns>0 空，-1 已完成，大于 0 为边下标加一。</returns>
        private static int SuccessorHead(long packed)
        {
            return (int)packed;
        }

        /// <summary>
        /// 后继边。从已完成的前驱指向等待中的后继。表在构造时一次分配，用无锁栈复用。
        /// </summary>
        private struct SuccessorEdge
        {
            /// <summary>后继链表中的下一条边编码：0 表示结束，大于 0 为边下标加一。</summary>
            public int Next;

            /// <summary>空闲栈中的下一条边下标。-1 表示栈底。</summary>
            public int NextFree;

            /// <summary>后继节点在表中的下标。</summary>
            public int TargetIndex;

            /// <summary>挂边时后继的版本。后继已被复用时解锁会跳过。</summary>
            public int TargetVersion;
        }

        /// <summary>空闲栈节点。节点和并行分片都实现它，好共用无锁栈。</summary>
        internal interface IFreeListNode
        {
            /// <summary>空闲栈中的下一个下标。-1 表示栈底。</summary>
            int NextFree { get; set; }
        }

        /// <summary>
        /// 任务图节点。启动期按容量 new 一次，之后只复用。同时实现工作项和主拍命令，
        /// 派发时按 <see cref="Thread"/> 投进对应队列，执行入口都转到
        /// <see cref="TaskGraphSystem.ExecuteNode"/>。
        /// </summary>
        internal sealed class GraphNode : IWorkItem, IMainThreadCommand, IFreeListNode, IScheduledWork
        {
            /// <summary>所属任务图。创建后不更换。</summary>
            internal readonly TaskGraphSystem Owner;

            /// <summary>本节点在表中的下标。创建后不更换。</summary>
            internal readonly int Index;

            /// <summary>槽位版本。归还时自增，与凭证比对。</summary>
            internal int Version;

            /// <summary>剩余前驱数量，含构造锁。归零后派发。只通过原子操作读写。</summary>
            internal int PrerequisiteCount;

            /// <summary>高 32 位版本、低 32 位后继链表头。完成时 CAS 成已完成哨兵。</summary>
            internal long SuccessorPacked;

            /// <summary>执行线程。派发时读取，归还后不再使用。</summary>
            internal TaskThread Thread;

            /// <summary>工作队列优先级。派发到工作线程时读取，主拍节点不使用。</summary>
            internal TaskPriority Priority;

            /// <summary>进入队列时的计时刻度。0 表示还没写下或执行前已清掉。只通过 volatile 读写。</summary>
            private long _readyTicks;

            /// <summary>可执行体。汇合节点为 null。执行前取出并置空，图不再持有。</summary>
            internal IGraphTask? Task;

            /// <summary>空闲栈中的下一个下标。</summary>
            public int NextFree { get; set; }

            /// <summary>当前线程派发延迟链表的下一个节点。只在派发线程上读写。</summary>
            internal GraphNode? NextDeferred;

            /// <summary>创建节点并记下所属图和下标。只在任务图构造时调用。</summary>
            /// <param name="owner">所属任务图，不得为 null。</param>
            /// <param name="index">表中的下标。</param>
            internal GraphNode(TaskGraphSystem owner, int index)
            {
                Owner = owner;
                Index = index;
            }

            /// <inheritdoc />
            void IWorkItem.Execute()
            {
                Owner.ExecuteNode(this);
            }

            /// <inheritdoc />
            void IMainThreadCommand.Execute()
            {
                Owner.ExecuteNode(this);
            }

            /// <summary>写下进入队列的时刻。0 表示清除。工作线程可能马上读取。</summary>
            /// <param name="ticks">计时刻度。0 表示没有时刻。</param>
            void IScheduledWork.MarkReady(long ticks)
            {
                Volatile.Write(ref _readyTicks, ticks);
            }

            /// <summary>读取进入队列的时刻。</summary>
            /// <returns>就绪时刻；没有时刻时为 0。</returns>
            long IScheduledWork.ReadReadyTicks()
            {
                return Volatile.Read(ref _readyTicks);
            }
        }

        /// <summary>
        /// 并行分片。启动期按容量 new 一次，提交 ParallelFor 时取出填入区间，执行完归还。
        /// </summary>
        private sealed class ParallelForChunk : IGraphTask, IFreeListNode
        {
            /// <summary>所属任务图。创建后不更换。</summary>
            internal readonly TaskGraphSystem Owner;

            /// <summary>本分片在表中的下标。创建后不更换。</summary>
            internal readonly int Index;

            /// <summary>本批次要调用的工作体。归还前置空。</summary>
            internal IParallelForBody? Body;

            /// <summary>本批次起始下标。</summary>
            internal int Start;

            /// <summary>本批次元素数量。</summary>
            internal int Count;

            /// <summary>空闲栈中的下一个下标。</summary>
            public int NextFree { get; set; }

            /// <summary>创建分片。只在任务图构造时调用。</summary>
            /// <param name="owner">所属任务图，不得为 null。</param>
            /// <param name="index">表中的下标。</param>
            internal ParallelForChunk(TaskGraphSystem owner, int index)
            {
                Owner = owner;
                Index = index;
            }

            /// <summary>清掉工作体引用，避免池里的分片钉住调用方对象。</summary>
            internal void Reset()
            {
                Body = null;
                Start = 0;
                Count = 0;
            }

            /// <inheritdoc />
            public void Execute()
            {
                IParallelForBody? body = Body;
                int start = Start;
                int count = Count;
                try
                {
                    if (body != null && count > 0)
                    {
                        body.Execute(start, count);
                    }
                }
                finally
                {
                    Owner.ReturnChunk(this);
                }
            }
        }
    }
}
