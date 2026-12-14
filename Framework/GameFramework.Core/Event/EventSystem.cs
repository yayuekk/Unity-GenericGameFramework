using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Tag;

namespace GameFramework.Event
{
    /// <summary>
    /// 主拍事件系统，位于 Core。组合根创建后由 Runtime 的 <c>EventModule</c> 每拍调用
    /// <see cref="Tick(double, int)"/>，自己不创建线程、不读时钟。
    /// <para>
    /// 职责：管理主题订阅、瞬发派发、权重队列、延迟事件、条件事件，并在派发前和每拍扫描时
    /// 自动移除已失效的 owner。事件循环由两层保护拦下：同步派发维护当前主题路径，发现重复主题
    /// 直接拒绝；异步事件传播因果深度，超过上限拒绝入队或派发。
    /// </para>
    /// <para>
    /// 主题：使用 <see cref="TagId"/>，与玩法标签共用组合根的 <see cref="TagRegistry"/>，事件主题
    /// 统一放在 <c>Event.</c> 前缀下。订阅和派发都是精确匹配，不做父标签订阅展开。
    /// </para>
    /// <para>
    /// 分配：槽位数组、主题字典、权重堆、延迟堆、条件扫描表都在构造函数里一次分配，
    /// 属于启动期长生命；运行期派发、入队、条件判断、失效扫描都不分配。
    /// 参数通过 <see cref="EventData"/> 按值传入，不装箱。订阅凭证和事件凭证是值类型，可安全保存。
    /// </para>
    /// <para>
    /// 线程：所有公开成员只在主拍调用。容量耗尽、事件环、owner 失效都返回 false 或
    /// <see cref="EventHandle.Invalid"/>，不抛异常；只有参数为 null 或容量配置非法时抛参数异常。
    /// 监听器抛出的异常被捕获并写 Error，不影响同主题后续监听器。
    /// </para>
    /// </summary>
    public sealed class EventSystem
    {
        /// <summary>槽位初始版本号。槽位每次释放后自增，用来识别过期凭证。</summary>
        private const int InitialVersion = 1;

        /// <summary>订阅槽位。构造时一次分配，运行期只改字段，不扩容。</summary>
        private readonly SubscriptionSlot[] _subscriptions;

        /// <summary>空闲订阅槽位索引栈。栈顶是下一个可用槽位。</summary>
        private readonly int[] _freeSubscriptions;

        /// <summary>派发期间被取消的订阅索引，派发根返回后统一释放。</summary>
        private readonly int[] _deferredFree;

        /// <summary>主题到订阅链表的映射。第一次遇到新主题时创建链，Clear 时清空。</summary>
        private readonly Dictionary<TagId, TopicChain> _chains;

        /// <summary>当前同步派发路径上的主题，用于检测 A-&gt;A 和 A-&gt;B-&gt;A。</summary>
        private readonly TagId[] _pathTopics;

        /// <summary>派发链深度上限，构造时从配置复制。</summary>
        private readonly int _maxDispatchDepth;

        /// <summary>每拍扫描订阅 owner 的数量上限。</summary>
        private readonly int _livenessScanBudget;

        /// <summary>宿主注入的 owner 校验器，可为 null；事件系统不释放它。</summary>
        private readonly IEventOwnerValidator? _ownerValidator;

        /// <summary>
        /// 主题句柄所属的标签注册表，可为 null。非 null 时入口会拒绝超出注册表范围的句柄，日志会打印主题名；
        /// 注册表由组合根创建并持有，事件系统不释放它。
        /// </summary>
        private readonly TagRegistry? _topicRegistry;

        /// <summary>权重队列，二叉最大堆。按权重降序、同权重按序号升序。</summary>
        private readonly QueueEntry[] _queue;

        /// <summary>每拍从权重队列派发的默认上限；Tick 的重载可以覆盖。</summary>
        private readonly int _maxDispatchesPerTick;

        /// <summary>延迟事件槽位。构造时一次分配，Clear 时重置。</summary>
        private readonly DelayedSlot[] _delayed;

        /// <summary>空闲延迟槽位索引栈。</summary>
        private readonly int[] _freeDelayed;

        /// <summary>延迟事件最小堆，按到期时间升序。</summary>
        private readonly int[] _delayedHeap;

        /// <summary>条件事件槽位。构造时一次分配，Clear 时重置。</summary>
        private readonly ConditionalSlot[] _conditional;

        /// <summary>空闲条件槽位索引栈。</summary>
        private readonly int[] _freeConditional;

        /// <summary>活跃条件事件索引表，每拍从中选取一部分求值。</summary>
        private readonly int[] _conditionalScan;

        /// <summary>条件扫描快照索引。求值前复制，避免条件回调修改扫描表导致跳过。</summary>
        private readonly int[] _conditionalSnapshotIndices;

        /// <summary>条件扫描快照版本号，和索引一一对应。</summary>
        private readonly int[] _conditionalSnapshotVersions;

        /// <summary>空闲订阅槽位数量。</summary>
        private int _freeSubscriptionCount;

        /// <summary>派发期间延迟释放的订阅数量。</summary>
        private int _deferredFreeCount;

        /// <summary>当前活跃订阅数量，用于快速判断是否需要扫描。</summary>
        private int _activeSubscriptionCount;

        /// <summary>逐槽位失效扫描的游标，每拍推进固定预算。</summary>
        private int _livenessCursor;

        /// <summary>当前同步派发调用深度，也是 <see cref="_pathTopics"/> 的写入位置。</summary>
        private int _callDepth;

        /// <summary>当前派发链的因果深度，瞬发事件在父事件基础上加一。</summary>
        private int _lineageDepth;

        /// <summary>权重队列中的事件数量。</summary>
        private int _queueCount;

        /// <summary>队列序号，同权重时保证先进先出。</summary>
        private long _queueSequence;

        /// <summary>空闲延迟槽位数量。</summary>
        private int _freeDelayedCount;

        /// <summary>当前延迟事件数量，包含已在堆中的事件。</summary>
        private int _delayedCount;

        /// <summary>延迟堆中的事件数量。</summary>
        private int _delayedHeapCount;

        /// <summary>空闲条件槽位数量。</summary>
        private int _freeConditionalCount;

        /// <summary>活跃条件事件数量。</summary>
        private int _conditionalScanCount;

        /// <summary>累计事件时间，单位秒。Tick 只累加正数增量。</summary>
        private double _totalSeconds;

        /// <summary>Tick 重入标记。为 true 时忽略嵌套 Tick。</summary>
        private bool _isTicking;

        /// <summary>累计派发事件数，诊断用。</summary>
        private long _totalDispatched;

        /// <summary>累计被事件环保护拒绝的次数，诊断用。</summary>
        private long _loopRejectCount;

        /// <summary>累计因 owner 失效被移除的订阅和事件数量，诊断用。</summary>
        private long _deadOwnerRemovalCount;

        /// <summary>
        /// 创建事件系统并一次分配全部槽位。位于 Core，由组合根在启动期调用。
        /// 容量来自 <paramref name="options"/>；不传时使用 <see cref="EventOptions.Default"/>。
        /// 主题使用 <see cref="TagId"/>；传入 <paramref name="topicRegistry"/> 时，入口会拒绝超出该注册表范围的句柄，
        /// 日志也能打印主题名，不传则只按句柄比较。
        /// 构造后不再扩容；容量非法时抛参数异常，不会留下半创建状态。
        /// </summary>
        /// <param name="options">启动期配置，可为 null。事件系统只读取，不释放它。</param>
        /// <param name="topicRegistry">主题句柄所属的标签注册表，可为 null。事件系统只保存引用，不释放它。</param>
        /// <exception cref="ArgumentOutOfRangeException">配置里的容量或上限小于等于 0。</exception>
        public EventSystem(EventOptions? options = null, TagRegistry? topicRegistry = null)
        {
            EventOptions settings = options ?? EventOptions.Default;
            _topicRegistry = topicRegistry;

            int subscriptionCapacity = settings.SubscriptionCapacity;
            _subscriptions = new SubscriptionSlot[subscriptionCapacity];
            _freeSubscriptions = new int[subscriptionCapacity];
            _deferredFree = new int[subscriptionCapacity];
            for (int i = 0; i < subscriptionCapacity; i++)
            {
                _subscriptions[i].Next = -1;
                _subscriptions[i].Prev = -1;
                _subscriptions[i].Version = InitialVersion;
                _freeSubscriptions[i] = subscriptionCapacity - 1 - i;
            }

            _freeSubscriptionCount = subscriptionCapacity;
            _chains = new Dictionary<TagId, TopicChain>(settings.TopicCapacity);

            _maxDispatchDepth = settings.MaxDispatchDepth;
            _pathTopics = new TagId[_maxDispatchDepth];
            _livenessScanBudget = settings.LivenessScanBudget;
            _ownerValidator = settings.OwnerValidator;

            _queue = new QueueEntry[settings.QueueCapacity];
            _maxDispatchesPerTick = settings.MaxDispatchesPerTick;

            int delayedCapacity = settings.DelayedCapacity;
            _delayed = new DelayedSlot[delayedCapacity];
            _freeDelayed = new int[delayedCapacity];
            _delayedHeap = new int[delayedCapacity];
            for (int i = 0; i < delayedCapacity; i++)
            {
                _delayed[i].HeapIndex = -1;
                _delayed[i].Version = InitialVersion;
                _freeDelayed[i] = delayedCapacity - 1 - i;
            }

            _freeDelayedCount = delayedCapacity;

            int conditionalCapacity = settings.ConditionalCapacity;
            _conditional = new ConditionalSlot[conditionalCapacity];
            _freeConditional = new int[conditionalCapacity];
            _conditionalScan = new int[conditionalCapacity];
            _conditionalSnapshotIndices = new int[conditionalCapacity];
            _conditionalSnapshotVersions = new int[conditionalCapacity];
            for (int i = 0; i < conditionalCapacity; i++)
            {
                _conditional[i].ScanIndex = -1;
                _conditional[i].Version = InitialVersion;
                _freeConditional[i] = conditionalCapacity - 1 - i;
            }

            _freeConditionalCount = conditionalCapacity;
        }

        /// <summary>当前活跃订阅数量。</summary>
        public int SubscriptionCount
        {
            get { return _activeSubscriptionCount; }
        }

        /// <summary>权重队列里尚未派发的事件数量，不含延迟事件和条件事件。</summary>
        public int QueuedEventCount
        {
            get { return _queueCount; }
        }

        /// <summary>尚未到期的延迟事件数量。</summary>
        public int DelayedEventCount
        {
            get { return _delayedCount; }
        }

        /// <summary>仍在等待条件的条件事件数量。</summary>
        public int ConditionalEventCount
        {
            get { return _conditionalScanCount; }
        }

        /// <summary>累计派发事件数，包含瞬发、队列、延迟和条件事件。诊断用。</summary>
        public long TotalDispatched
        {
            get { return _totalDispatched; }
        }

        /// <summary>累计被事件环保护拒绝的次数。诊断用。</summary>
        public long LoopRejectCount
        {
            get { return _loopRejectCount; }
        }

        /// <summary>累计因 owner 失效被移除的订阅、延迟和条件事件数量。诊断用。</summary>
        public long DeadOwnerRemovalCount
        {
            get { return _deadOwnerRemovalCount; }
        }

        /// <summary>
        /// 订阅主题。监听器同时作为 owner；它实现 <see cref="IEventListenerLiveness"/> 时按自己的
        /// <c>IsAlive</c> 自动移除，Unity 对象由宿主注入的校验器判断。
        /// 容量耗尽时返回默认凭证并写 Warning，不抛异常。
        /// </summary>
        /// <param name="topic">事件主题标签，应由组合根的标签注册表登记。</param>
        /// <param name="listener">回调，不得为 null。事件系统不持有它的所有权，只保存引用。</param>
        /// <returns>订阅凭证。取消或 owner 失效后凭证失效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        public EventSubscription Subscribe(TagId topic, IEventListener listener)
        {
            return Subscribe(topic, listener, listener);
        }

        /// <summary>
        /// 订阅主题并显式指定 owner。owner 用于自动失效检测，不会传给监听器。
        /// 容量耗尽时返回默认凭证并写 Warning，不抛异常。
        /// </summary>
        /// <param name="topic">事件主题标签，应由组合根的标签注册表登记。</param>
        /// <param name="listener">回调，不得为 null。事件系统只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件系统只保存引用，不释放它。</param>
        /// <returns>订阅凭证。取消或 owner 失效后凭证失效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 或 <paramref name="owner"/> 为 null。</exception>
        public EventSubscription Subscribe(TagId topic, IEventListener listener, object owner)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener), "监听器不得为 null。");
            }

            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner), "订阅 owner 不得为 null。");
            }

            if (!IsTopicAvailable(topic))
            {
                this.Warning("事件主题未登记，订阅被拒绝：{0}", DescribeTopic(topic));
                return default;
            }

            if (_freeSubscriptionCount == 0)
            {
                this.Warning("事件订阅容量已满，订阅被拒绝。");
                return default;
            }

            int index = _freeSubscriptions[--_freeSubscriptionCount];
            ref SubscriptionSlot slot = ref _subscriptions[index];
            slot.Listener = listener;
            slot.Owner = owner;
            slot.Topic = topic;
            slot.Active = true;
            slot.DeferredFree = false;

            TopicChain chain = GetOrCreateChain(topic);
            slot.Prev = chain.Tail;
            if (chain.Tail >= 0)
            {
                _subscriptions[chain.Tail].Next = index;
            }
            else
            {
                chain.Head = index;
            }

            chain.Tail = index;
            _activeSubscriptionCount++;
            return new EventSubscription(this, index, slot.Version, topic);
        }

        /// <summary>取消订阅。派发期间取消的订阅立即停止收到后续事件，槽位在派发根返回后释放。</summary>
        /// <param name="subscription">订阅凭证。默认凭证或来自其它事件系统的凭证会被忽略。</param>
        /// <returns>本次调用真正取消了一个活跃订阅时返回 true；已取消或凭证无效返回 false。</returns>
        public bool Cancel(EventSubscription subscription)
        {
            if (!TryGetSubscription(subscription, out int index))
            {
                return false;
            }

            CancelSubscriptionInternal(index);
            return true;
        }

        /// <summary>查询订阅是否仍然有效。owner 失效后返回 false。</summary>
        /// <param name="subscription">订阅凭证。</param>
        /// <returns>凭证指向活跃订阅时返回 true。</returns>
        public bool IsSubscriptionActive(EventSubscription subscription)
        {
            return TryGetSubscription(subscription, out _);
        }

        /// <summary>
        /// 瞬发事件。主拍同步派发，派发完成后返回。事件环保护在进入时检查当前主题路径：
        /// 同一主题已在链上或因果深度超限时拒绝派发并返回 false，不抛异常。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <returns>成功进入派发时返回 true；被事件环保护拒绝返回 false。</returns>
        public bool Publish(TagId topic)
        {
            return Publish(topic, EventData.Empty);
        }

        /// <summary>
        /// 瞬发事件，带参数。参数按值传入，不分配。派发期间取消的订阅立即不再收到事件。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="data">事件参数，最多 15 个。调用方保留所有权，事件系统不保存引用。</param>
        /// <returns>成功进入派发时返回 true；被事件环保护拒绝返回 false。</returns>
        public bool Publish(TagId topic, in EventData data)
        {
            if (!IsTopicAvailable(topic))
            {
                this.Warning("事件主题未登记，瞬发事件被拒绝：{0}", DescribeTopic(topic));
                return false;
            }

            int depth = _lineageDepth + 1;
            if (depth > _maxDispatchDepth)
            {
                _loopRejectCount++;
                this.Warning("事件派发链深度超过上限，瞬发事件被拒绝。");
                return false;
            }

            if (!TryEnterPath(topic))
            {
                return false;
            }

            int previousLineage = _lineageDepth;
            int pathIndex = _callDepth;
            _pathTopics[pathIndex] = topic;
            _callDepth++;
            _lineageDepth = depth;
            try
            {
                DispatchToSubscribers(topic, in data);
            }
            finally
            {
                _callDepth--;
                _lineageDepth = previousLineage;
                if (_callDepth == 0)
                {
                    FlushDeferredFree();
                }
            }

            _totalDispatched++;
            return true;
        }

        /// <summary>
        /// 把事件放入权重队列。权重越大越先派发，同权重按入队顺序先进先出；每拍通过
        /// <see cref="Tick(double, int)"/> 的预算限制派发数量，避免同一帧压力尖峰。
        /// 队列满、owner 已失效或因果深度超限时丢弃并返回 false。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，任意 int；越大越优先。</param>
        /// <returns>成功入队返回 true；被拒绝返回 false。</returns>
        public bool Enqueue(TagId topic, int weight)
        {
            return EnqueueCore(topic, weight, null, EventData.Empty);
        }

        /// <summary>
        /// 把带参数的事件放入权重队列。参数按值复制，入队后调用方可以立即复用原值。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>成功入队返回 true；被拒绝返回 false。</returns>
        public bool Enqueue(TagId topic, int weight, in EventData data)
        {
            return EnqueueCore(topic, weight, null, data);
        }

        /// <summary>
        /// 把事件放入权重队列并绑定 owner。owner 在入队和派发前都会检查，失效后事件被丢弃。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件系统只保存引用。</param>
        /// <returns>成功入队返回 true；owner 已失效或队列满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        public bool Enqueue(TagId topic, int weight, object owner)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner), "事件 owner 不得为 null。");
            }

            return EnqueueCore(topic, weight, owner, EventData.Empty);
        }

        /// <summary>
        /// 把带参数的事件放入权重队列并绑定 owner。参数按值复制，调用方保留原值所有权。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件系统只保存引用。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>成功入队返回 true；owner 已失效或队列满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        public bool Enqueue(TagId topic, int weight, object owner, in EventData data)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner), "事件 owner 不得为 null。");
            }

            return EnqueueCore(topic, weight, owner, data);
        }

        /// <summary>
        /// 安排延迟事件。延迟按 <see cref="Tick(double, int)"/> 累加的事件时间计算，到期后进入权重队列，
        /// 遵循同一套每拍预算。延迟为 0 时在下一次 Tick 立即入队，不在当前调用栈派发。
        /// 容量耗尽、owner 已失效或深度超限时返回 <see cref="EventHandle.Invalid"/>。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重，越大越优先。</param>
        /// <returns>延迟事件凭证。取消或触发后失效。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight)
        {
            return ScheduleCore(topic, delaySeconds, weight, null, EventData.Empty);
        }

        /// <summary>
        /// 安排带参数的延迟事件。参数按值复制，调用方保留原值所有权。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>延迟事件凭证。取消或触发后失效。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight, in EventData data)
        {
            return ScheduleCore(topic, delaySeconds, weight, null, data);
        }

        /// <summary>
        /// 安排延迟事件并绑定 owner。owner 失效时，事件到期前就被自动移除。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件系统只保存引用。</param>
        /// <returns>延迟事件凭证。取消、触发或 owner 失效后失效。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner), "延迟事件 owner 不得为 null。");
            }

            return ScheduleCore(topic, delaySeconds, weight, owner, EventData.Empty);
        }

        /// <summary>
        /// 安排带参数的延迟事件并绑定 owner。参数按值复制，调用方保留原值所有权。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件系统只保存引用。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>延迟事件凭证。取消、触发或 owner 失效后失效。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner, in EventData data)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner), "延迟事件 owner 不得为 null。");
            }

            return ScheduleCore(topic, delaySeconds, weight, owner, data);
        }

        /// <summary>
        /// 注册条件事件。条件在每拍扫描时求值，返回 true 时自动进入权重队列并移除自己（一次性）。
        /// 条件对象同时作为 owner：实现 <see cref="IEventListenerLiveness"/> 或由宿主校验器判定失效时，
        /// 事件在求值前被自动移除。条件抛异常时移除事件并写 Error。
        /// 容量耗尽、owner 已失效或深度超限时返回 <see cref="EventHandle.Invalid"/>。
        /// </summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件系统只保存引用，不释放它。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>条件事件凭证。取消、触发或 owner 失效后失效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 为 null。</exception>
        public EventHandle When(TagId topic, IEventCondition condition, int weight)
        {
            if (condition == null)
            {
                throw new ArgumentNullException(nameof(condition), "条件事件的条件不得为 null。");
            }

            return WhenCore(topic, condition, condition, weight, EventData.Empty);
        }

        /// <summary>
        /// 注册带参数的条件事件。条件满足后把参数原样放入权重队列。
        /// </summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件系统只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">条件满足时派发的参数，最多 15 个。按值复制。</param>
        /// <returns>条件事件凭证。取消、触发或 owner 失效后失效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 为 null。</exception>
        public EventHandle When(TagId topic, IEventCondition condition, int weight, in EventData data)
        {
            if (condition == null)
            {
                throw new ArgumentNullException(nameof(condition), "条件事件的条件不得为 null。");
            }

            return WhenCore(topic, condition, condition, weight, data);
        }

        /// <summary>
        /// 注册条件事件并显式指定 owner。条件本身不必实现失效接口，owner 失效时事件被自动移除。
        /// </summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件系统只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件系统只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>条件事件凭证。取消、触发或 owner 失效后失效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 或 <paramref name="owner"/> 为 null。</exception>
        public EventHandle When(TagId topic, IEventCondition condition, object owner, int weight)
        {
            if (condition == null)
            {
                throw new ArgumentNullException(nameof(condition), "条件事件的条件不得为 null。");
            }

            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner), "条件事件 owner 不得为 null。");
            }

            return WhenCore(topic, condition, owner, weight, EventData.Empty);
        }

        /// <summary>
        /// 注册带参数的条件事件并显式指定 owner。参数按值复制，调用方保留原值所有权。
        /// </summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件系统只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件系统只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">条件满足时派发的参数，最多 15 个。</param>
        /// <returns>条件事件凭证。取消、触发或 owner 失效后失效。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 或 <paramref name="owner"/> 为 null。</exception>
        public EventHandle When(TagId topic, IEventCondition condition, object owner, int weight, in EventData data)
        {
            if (condition == null)
            {
                throw new ArgumentNullException(nameof(condition), "条件事件的条件不得为 null。");
            }

            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner), "条件事件 owner 不得为 null。");
            }

            return WhenCore(topic, condition, owner, weight, data);
        }

        /// <summary>
        /// 取消延迟或条件事件并立即释放槽位。已触发的事件不会被取消；取消是幂等的。
        /// </summary>
        /// <param name="handle">延迟或条件事件凭证。默认凭证或来自其它事件系统的凭证会被忽略。</param>
        /// <returns>本次调用真正取消了一个等待中的事件时返回 true；已触发、已取消或凭证无效返回 false。</returns>
        public bool Cancel(EventHandle handle)
        {
            if (!TryGetHandle(handle, out int index, out EventHandleKind kind))
            {
                return false;
            }

            if (kind == EventHandleKind.Delayed)
            {
                RemoveDelayedFromHeap(index);
                FreeDelayed(index);
            }
            else
            {
                RemoveConditionalFromScan(index);
                FreeConditional(index);
            }

            return true;
        }

        /// <summary>查询延迟或条件事件是否仍在等待。已触发、已取消或 owner 失效后返回 false。</summary>
        /// <param name="handle">延迟或条件事件凭证。</param>
        /// <returns>事件仍在等待时返回 true。</returns>
        public bool IsPending(EventHandle handle)
        {
            return TryGetHandle(handle, out _, out _);
        }

        /// <summary>
        /// 主拍推进。使用配置里的每拍派发上限。执行顺序：累加时间、扫描失效 owner、求值条件事件、
        /// 把到期延迟事件转入队列、按权重和预算派发队列。重入调用被忽略。
        /// </summary>
        /// <param name="deltaSeconds">本拍经过的秒数，负数、NaN 和无穷大被忽略。</param>
        public void Tick(double deltaSeconds)
        {
            Tick(deltaSeconds, _maxDispatchesPerTick);
        }

        /// <summary>
        /// 主拍推进，并指定本拍最多从权重队列派发多少个事件。条件事件和到期延迟事件只在本拍内转入
        /// 队列，超出预算的部分留到后续拍。监听器异常被捕获并写 Error，不中断 Tick。
        /// 重入调用被忽略，不会递归派发。
        /// </summary>
        /// <param name="deltaSeconds">本拍经过的秒数，负数、NaN 和无穷大被忽略。</param>
        /// <param name="maxDispatches">本拍队列派发上限，小于 0 时按 0 处理。</param>
        public void Tick(double deltaSeconds, int maxDispatches)
        {
            if (_isTicking)
            {
                return;
            }

            _isTicking = true;
            try
            {
                if (deltaSeconds > 0d && !double.IsInfinity(deltaSeconds) && !double.IsNaN(deltaSeconds))
                {
                    _totalSeconds += deltaSeconds;
                }

                SweepSubscriptions();
                EvaluateConditionals();
                PromoteDelayed();

                int budget = maxDispatches < 0 ? 0 : maxDispatches;
                int dispatched = 0;
                while (dispatched < budget && TryPopQueue(out QueueEntry entry))
                {
                    DispatchQueued(in entry);
                    dispatched++;
                }
            }
            finally
            {
                _isTicking = false;
                if (_callDepth == 0)
                {
                    FlushDeferredFree();
                }
            }
        }

        /// <summary>
        /// 清空全部订阅、队列事件、延迟事件和条件事件，并让所有旧凭证失效。累计诊断计数和事件时间保留。
        /// Tick 中或事件回调中调用返回 false，避免在派发中途破坏链表和堆。
        /// </summary>
        /// <returns>清空成功返回 true；正在 Tick 或派发中返回 false。</returns>
        public bool Clear()
        {
            if (_isTicking || _callDepth > 0)
            {
                return false;
            }

            int subscriptionCapacity = _subscriptions.Length;
            for (int i = 0; i < subscriptionCapacity; i++)
            {
                ref SubscriptionSlot slot = ref _subscriptions[i];
                slot.Listener = null;
                slot.Owner = null;
                slot.Topic = TagId.Invalid;
                slot.Next = -1;
                slot.Prev = -1;
                slot.Active = false;
                slot.DeferredFree = false;
                slot.Version++;
                _freeSubscriptions[i] = subscriptionCapacity - 1 - i;
            }

            _freeSubscriptionCount = subscriptionCapacity;
            _deferredFreeCount = 0;
            _activeSubscriptionCount = 0;
            _livenessCursor = 0;
            _chains.Clear();

            for (int i = 0; i < _queueCount; i++)
            {
                _queue[i] = default;
            }

            _queueCount = 0;
            _queueSequence = 0;

            int delayedCapacity = _delayed.Length;
            for (int i = 0; i < delayedCapacity; i++)
            {
                ref DelayedSlot slot = ref _delayed[i];
                slot.Topic = TagId.Invalid;
                slot.Weight = 0;
                slot.Depth = 0;
                slot.Owner = null;
                slot.Data = default;
                slot.DueSeconds = 0d;
                slot.HeapIndex = -1;
                slot.Active = false;
                slot.Version++;
                _freeDelayed[i] = delayedCapacity - 1 - i;
            }

            _freeDelayedCount = delayedCapacity;
            _delayedCount = 0;
            _delayedHeapCount = 0;
            Array.Clear(_delayedHeap, 0, _delayedHeap.Length);

            int conditionalCapacity = _conditional.Length;
            for (int i = 0; i < conditionalCapacity; i++)
            {
                ref ConditionalSlot slot = ref _conditional[i];
                slot.Topic = TagId.Invalid;
                slot.Weight = 0;
                slot.Depth = 0;
                slot.Owner = null;
                slot.Data = default;
                slot.Condition = null;
                slot.ScanIndex = -1;
                slot.Active = false;
                slot.Version++;
                _freeConditional[i] = conditionalCapacity - 1 - i;
            }

            _freeConditionalCount = conditionalCapacity;
            _conditionalScanCount = 0;
            Array.Clear(_conditionalScan, 0, _conditionalScan.Length);

            _callDepth = 0;
            _lineageDepth = 0;
            return true;
        }

        /// <summary>把事件加入权重队列，深度取当前派发链的下一个深度。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，可为 null。</param>
        /// <param name="data">事件参数。</param>
        /// <returns>成功入队返回 true。</returns>
        private bool EnqueueCore(TagId topic, int weight, object? owner, in EventData data)
        {
            if (!IsTopicAvailable(topic))
            {
                this.Warning("事件主题未登记，队列事件被拒绝：{0}", DescribeTopic(topic));
                return false;
            }

            int depth = _lineageDepth + 1;
            return EnqueueWithDepth(topic, weight, owner, in data, depth);
        }

        /// <summary>按指定因果深度把事件加入权重队列，并检查 owner 和容量。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，可为 null。</param>
        /// <param name="data">事件参数。</param>
        /// <param name="depth">因果深度，必须在 1 到上限之间。</param>
        /// <returns>成功入队返回 true；深度超限、owner 失效或队列满返回 false。</returns>
        private bool EnqueueWithDepth(TagId topic, int weight, object? owner, in EventData data, int depth)
        {
            if (depth <= 0 || depth > _maxDispatchDepth)
            {
                _loopRejectCount++;
                this.Warning("事件因果深度超过上限，队列事件被拒绝。");
                return false;
            }

            if (owner != null && !IsOwnerAlive(owner))
            {
                _deadOwnerRemovalCount++;
                return false;
            }

            if (_queueCount == _queue.Length)
            {
                this.Warning("事件队列已满，事件被丢弃。");
                return false;
            }

            QueueEntry entry = new QueueEntry(topic, weight, ++_queueSequence, depth, owner, data);
            PushQueue(in entry);
            return true;
        }

        /// <summary>创建延迟事件槽位并放入最小堆。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，调用前已校验。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="owner">失效检测对象，可为 null。</param>
        /// <param name="data">事件参数。</param>
        /// <returns>事件凭证；深度超限、owner 失效或容量耗尽时返回默认凭证。</returns>
        private EventHandle ScheduleCore(TagId topic, double delaySeconds, int weight, object? owner, in EventData data)
        {
            if (!IsTopicAvailable(topic))
            {
                this.Warning("事件主题未登记，延迟事件被拒绝：{0}", DescribeTopic(topic));
                return EventHandle.Invalid;
            }

            if (double.IsNaN(delaySeconds) || double.IsInfinity(delaySeconds) || delaySeconds < 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(delaySeconds), "延迟秒数必须是大于等于 0 的有限数。");
            }

            double dueSeconds = _totalSeconds + delaySeconds;
            if (double.IsInfinity(dueSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(delaySeconds), "延迟秒数过大，到期时间溢出。");
            }

            int depth = _lineageDepth + 1;
            if (depth > _maxDispatchDepth)
            {
                _loopRejectCount++;
                this.Warning("事件因果深度超过上限，延迟事件被拒绝。");
                return EventHandle.Invalid;
            }

            if (owner != null && !IsOwnerAlive(owner))
            {
                _deadOwnerRemovalCount++;
                return EventHandle.Invalid;
            }

            if (_freeDelayedCount == 0)
            {
                this.Warning("延迟事件容量已满，事件被拒绝。");
                return EventHandle.Invalid;
            }

            int index = _freeDelayed[--_freeDelayedCount];
            ref DelayedSlot slot = ref _delayed[index];
            slot.Topic = topic;
            slot.Weight = weight;
            slot.Depth = depth;
            slot.Owner = owner;
            slot.Data = data;
            slot.DueSeconds = dueSeconds;
            slot.Active = true;
            slot.HeapIndex = -1;
            PushDelayed(index);
            _delayedCount++;
            return new EventHandle(this, index, slot.Version, EventHandleKind.Delayed, topic);
        }

        /// <summary>创建条件事件槽位并加入条件扫描表。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，调用前已校验非 null。</param>
        /// <param name="owner">失效检测对象，可为 null。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">条件满足时派发的参数。</param>
        /// <returns>事件凭证；深度超限、owner 失效或容量耗尽时返回默认凭证。</returns>
        private EventHandle WhenCore(TagId topic, IEventCondition condition, object? owner, int weight, in EventData data)
        {
            if (!IsTopicAvailable(topic))
            {
                this.Warning("事件主题未登记，条件事件被拒绝：{0}", DescribeTopic(topic));
                return EventHandle.Invalid;
            }

            int depth = _lineageDepth + 1;
            if (depth > _maxDispatchDepth)
            {
                _loopRejectCount++;
                this.Warning("事件因果深度超过上限，条件事件被拒绝。");
                return EventHandle.Invalid;
            }

            if (owner != null && !IsOwnerAlive(owner))
            {
                _deadOwnerRemovalCount++;
                return EventHandle.Invalid;
            }

            if (_freeConditionalCount == 0)
            {
                this.Warning("条件事件容量已满，事件被拒绝。");
                return EventHandle.Invalid;
            }

            int index = _freeConditional[--_freeConditionalCount];
            ref ConditionalSlot slot = ref _conditional[index];
            slot.Topic = topic;
            slot.Weight = weight;
            slot.Depth = depth;
            slot.Owner = owner;
            slot.Data = data;
            slot.Condition = condition;
            slot.Active = true;
            slot.ScanIndex = -1;
            AddConditionalToScan(index);
            return new EventHandle(this, index, slot.Version, EventHandleKind.Conditional, topic);
        }

        /// <summary>把订阅槽位从主题链表摘下。不释放槽位，由调用方决定立即释放还是延迟释放。</summary>
        /// <param name="index">订阅槽位索引。</param>
        private void UnlinkSubscription(int index)
        {
            ref SubscriptionSlot slot = ref _subscriptions[index];
            TopicChain chain = GetOrCreateChain(slot.Topic);
            if (slot.Prev >= 0)
            {
                _subscriptions[slot.Prev].Next = slot.Next;
            }
            else
            {
                chain.Head = slot.Next;
            }

            if (slot.Next >= 0)
            {
                _subscriptions[slot.Next].Prev = slot.Prev;
            }
            else
            {
                chain.Tail = slot.Prev;
            }
        }

        /// <summary>取消订阅并更新计数。派发期间只标记，根返回后释放。</summary>
        /// <param name="index">订阅槽位索引。</param>
        private void CancelSubscriptionInternal(int index)
        {
            ref SubscriptionSlot slot = ref _subscriptions[index];
            if (!slot.Active)
            {
                return;
            }

            slot.Active = false;
            UnlinkSubscription(index);
            _activeSubscriptionCount--;
            if (_callDepth == 0)
            {
                FreeSubscription(index);
            }
            else
            {
                slot.DeferredFree = true;
                _deferredFree[_deferredFreeCount] = index;
                _deferredFreeCount++;
            }
        }

        /// <summary>释放订阅槽位并把版本号加一，使旧凭证失效。</summary>
        /// <param name="index">订阅槽位索引。</param>
        private void FreeSubscription(int index)
        {
            ref SubscriptionSlot slot = ref _subscriptions[index];
            slot.Listener = null;
            slot.Owner = null;
                slot.Topic = TagId.Invalid;
            slot.Next = -1;
            slot.Prev = -1;
            slot.Active = false;
            slot.DeferredFree = false;
            slot.Version++;
            _freeSubscriptions[_freeSubscriptionCount] = index;
            _freeSubscriptionCount++;
        }

        /// <summary>派发根返回后统一释放派发期间取消的订阅。</summary>
        private void FlushDeferredFree()
        {
            while (_deferredFreeCount > 0)
            {
                _deferredFreeCount--;
                FreeSubscription(_deferredFree[_deferredFreeCount]);
            }
        }

        /// <summary>按快照顺序调用主题上的监听器。期间取消的监听器跳过，新订阅留到下一次派发。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="data">事件参数。</param>
        private void DispatchToSubscribers(TagId topic, in EventData data)
        {
            if (!_chains.TryGetValue(topic, out TopicChain? chain) || chain == null)
            {
                return;
            }

            int current = chain.Head;
            int last = chain.Tail;
            while (current >= 0)
            {
                ref SubscriptionSlot slot = ref _subscriptions[current];
                int next = slot.Next;
                if (slot.Active)
                {
                    object? owner = slot.Owner;
                    if (owner != null && !IsOwnerAlive(owner))
                    {
                        CancelSubscriptionInternal(current);
                        _deadOwnerRemovalCount++;
                    }
                    else
                    {
                        IEventListener? listener = slot.Listener;
                        if (listener != null)
                        {
                            try
                            {
                                listener.OnEvent(topic, in data);
                            }
                            catch (Exception exception)
                            {
                                this.Error(exception);
                            }
                        }
                    }
                }

                if (current == last)
                {
                    break;
                }

                current = next;
            }
        }

        /// <summary>检查当前派发路径是否已包含该主题，并防止路径数组越界。</summary>
        /// <param name="topic">准备派发的事件主题标签。</param>
        /// <returns>可以进入派发返回 true；检测到事件环或深度超限返回 false。</returns>
        private bool TryEnterPath(TagId topic)
        {
            if (_callDepth >= _maxDispatchDepth)
            {
                _loopRejectCount++;
                this.Warning("事件派发栈已满，事件被拒绝。");
                return false;
            }

            for (int i = 0; i < _callDepth; i++)
            {
                if (_pathTopics[i] == topic)
                {
                    _loopRejectCount++;
                    this.Warning("检测到事件环，重复主题 {0} 的派发被拒绝。", DescribeTopic(topic));
                    return false;
                }
            }

            return true;
        }

        /// <summary>逐槽位扫描并移除 owner 已失效的订阅。每拍最多推进固定预算，订阅多时分摊到多拍。</summary>
        private void SweepSubscriptions()
        {
            int capacity = _subscriptions.Length;
            if (_activeSubscriptionCount == 0)
            {
                return;
            }

            int budget = _livenessScanBudget < capacity ? _livenessScanBudget : capacity;
            for (int i = 0; i < budget; i++)
            {
                if (_livenessCursor >= capacity)
                {
                    _livenessCursor = 0;
                }

                int index = _livenessCursor;
                _livenessCursor++;
                ref SubscriptionSlot slot = ref _subscriptions[index];
                if (!slot.Active)
                {
                    continue;
                }

                object? owner = slot.Owner;
                if (owner != null && !IsOwnerAlive(owner))
                {
                    CancelSubscriptionInternal(index);
                    _deadOwnerRemovalCount++;
                }
            }
        }

        /// <summary>求值全部活跃条件事件。满足条件的转入权重队列并移除自己，失效或抛异常的也移除。</summary>
        private void EvaluateConditionals()
        {
            int count = _conditionalScanCount;
            if (count == 0)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                int snapshotIndex = _conditionalScan[i];
                _conditionalSnapshotIndices[i] = snapshotIndex;
                _conditionalSnapshotVersions[i] = _conditional[snapshotIndex].Version;
            }

            for (int i = 0; i < count; i++)
            {
                int index = _conditionalSnapshotIndices[i];
                int version = _conditionalSnapshotVersions[i];
                ref ConditionalSlot slot = ref _conditional[index];
                if (!slot.Active || slot.Version != version)
                {
                    continue;
                }

                object? owner = slot.Owner;
                if (owner != null && !IsOwnerAlive(owner))
                {
                    RemoveConditionalFromScan(index);
                    FreeConditional(index);
                    _deadOwnerRemovalCount++;
                    continue;
                }

                IEventCondition? condition = slot.Condition;
                if (condition == null)
                {
                    RemoveConditionalFromScan(index);
                    FreeConditional(index);
                    continue;
                }

                bool satisfied;
                try
                {
                    satisfied = condition.IsSatisfied(slot.Topic, in slot.Data);
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                    RemoveConditionalFromScan(index);
                    FreeConditional(index);
                    continue;
                }

                if (!satisfied)
                {
                    continue;
                }

                ref ConditionalSlot current = ref _conditional[index];
                if (!current.Active || current.Version != version)
                {
                    continue;
                }

                TagId topic = current.Topic;
                int weight = current.Weight;
                int depth = current.Depth;
                object? currentOwner = current.Owner;
                EventData data = current.Data;
                EnqueueWithDepth(topic, weight, currentOwner, in data, depth);
                RemoveConditionalFromScan(index);
                FreeConditional(index);
            }
        }

        /// <summary>把堆顶所有到期的延迟事件转入权重队列。owner 失效或深度超限的到期事件直接丢弃。</summary>
        private void PromoteDelayed()
        {
            while (_delayedHeapCount > 0)
            {
                int index = _delayedHeap[0];
                ref DelayedSlot slot = ref _delayed[index];
                if (!slot.Active)
                {
                    PopDelayed();
                    continue;
                }

                if (slot.DueSeconds > _totalSeconds)
                {
                    break;
                }

                TagId topic = slot.Topic;
                int weight = slot.Weight;
                int depth = slot.Depth;
                object? owner = slot.Owner;
                EventData data = slot.Data;
                PopDelayed();
                if (owner != null && !IsOwnerAlive(owner))
                {
                    _deadOwnerRemovalCount++;
                    FreeDelayed(index);
                    continue;
                }

                EnqueueWithDepth(topic, weight, owner, in data, depth);
                FreeDelayed(index);
            }
        }

        /// <summary>从权重队列派发一个事件，并应用同步路径事件环检查。</summary>
        /// <param name="entry">已从堆中取出的队列项。</param>
        private void DispatchQueued(in QueueEntry entry)
        {
            if (entry.Owner != null && !IsOwnerAlive(entry.Owner))
            {
                _deadOwnerRemovalCount++;
                return;
            }

            if (entry.Depth <= 0 || entry.Depth > _maxDispatchDepth)
            {
                _loopRejectCount++;
                this.Warning("队列事件因果深度非法，事件被丢弃。");
                return;
            }

            if (!TryEnterPath(entry.Topic))
            {
                return;
            }

            int previousLineage = _lineageDepth;
            int pathIndex = _callDepth;
            _pathTopics[pathIndex] = entry.Topic;
            _callDepth++;
            _lineageDepth = entry.Depth;
            try
            {
                DispatchToSubscribers(entry.Topic, in entry.Data);
            }
            finally
            {
                _callDepth--;
                _lineageDepth = previousLineage;
                if (_callDepth == 0)
                {
                    FlushDeferredFree();
                }
            }

            _totalDispatched++;
        }

        /// <summary>判断凭证是否指向当前活跃订阅，并校验版本号。</summary>
        /// <param name="subscription">订阅凭证。</param>
        /// <param name="index">有效时输出槽位索引。</param>
        /// <returns>凭证有效返回 true。</returns>
        private bool TryGetSubscription(EventSubscription subscription, out int index)
        {
            index = -1;
            if (!ReferenceEquals(subscription.Owner, this))
            {
                return false;
            }

            int candidate = subscription.Index;
            if ((uint)candidate >= (uint)_subscriptions.Length)
            {
                return false;
            }

            ref SubscriptionSlot slot = ref _subscriptions[candidate];
            if (!slot.Active || slot.Version != subscription.Version)
            {
                return false;
            }

            index = candidate;
            return true;
        }

        /// <summary>判断凭证是否指向当前等待中的延迟或条件事件，并校验版本号。</summary>
        /// <param name="handle">事件凭证。</param>
        /// <param name="index">有效时输出槽位索引。</param>
        /// <param name="kind">有效时输出槽位类型。</param>
        /// <returns>凭证有效返回 true。</returns>
        private bool TryGetHandle(EventHandle handle, out int index, out EventHandleKind kind)
        {
            index = -1;
            kind = EventHandleKind.None;
            if (!ReferenceEquals(handle.Owner, this))
            {
                return false;
            }

            int candidate = handle.Index;
            if (handle.Kind == EventHandleKind.Delayed)
            {
                if ((uint)candidate >= (uint)_delayed.Length)
                {
                    return false;
                }

                ref DelayedSlot slot = ref _delayed[candidate];
                if (!slot.Active || slot.Version != handle.Version)
                {
                    return false;
                }

                index = candidate;
                kind = EventHandleKind.Delayed;
                return true;
            }

            if (handle.Kind == EventHandleKind.Conditional)
            {
                if ((uint)candidate >= (uint)_conditional.Length)
                {
                    return false;
                }

                ref ConditionalSlot slot = ref _conditional[candidate];
                if (!slot.Active || slot.Version != handle.Version)
                {
                    return false;
                }

                index = candidate;
                kind = EventHandleKind.Conditional;
                return true;
            }

            return false;
        }

        /// <summary>判断 owner 是否仍然有效。先问 owner 自己，再问宿主校验器；校验器异常按失效处理并写 Error。</summary>
        /// <param name="owner">owner 引用，可为 null。</param>
        /// <returns>owner 为 null 或仍有效返回 true；已失效返回 false。</returns>
        private bool IsOwnerAlive(object? owner)
        {
            if (owner == null)
            {
                return true;
            }

            try
            {
                if (owner is IEventListenerLiveness liveness && !liveness.IsAlive)
                {
                    return false;
                }

                IEventOwnerValidator? validator = _ownerValidator;
                if (validator != null && !validator.IsAlive(owner))
                {
                    return false;
                }
            }
            catch (Exception exception)
            {
                this.Error(exception);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 判断主题句柄是否可以进入事件系统。主拍调用，不分配。
        /// 未装注册表时只要求句柄非默认值；装了注册表时还要求句柄的槽位落在该注册表范围内。
        /// </summary>
        /// <param name="topic">待检查的事件主题标签。</param>
        /// <returns>可以订阅或派发时返回 true。</returns>
        private bool IsTopicAvailable(TagId topic)
        {
            if (!topic.IsValid)
            {
                return false;
            }

            TagRegistry? registry = _topicRegistry;
            return registry == null || registry.Contains(topic);
        }

        /// <summary>
        /// 取主题名字用于日志。只用于拒绝和异常路径，未装注册表或句柄无效时返回诊断文本，
        /// 可能分配字符串；正常派发路径不调用。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <returns>注册表里的完整名字，或 <see cref="TagId.ToString"/> 的诊断文本。</returns>
        private string DescribeTopic(TagId topic)
        {
            TagRegistry? registry = _topicRegistry;
            if (registry != null)
            {
                string name = registry.GetName(topic);
                if (name.Length > 0)
                {
                    return name;
                }
            }

            return topic.ToString();
        }

        /// <summary>获取主题链，不存在时创建一条空链。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <returns>主题链实例。由事件系统持有到 Clear。</returns>
        private TopicChain GetOrCreateChain(TagId topic)
        {
            if (_chains.TryGetValue(topic, out TopicChain? chain) && chain != null)
            {
                return chain;
            }

            chain = new TopicChain();
            _chains.Add(topic, chain);
            return chain;
        }

        /// <summary>把条件槽位加入扫描表并记录它在扫描表中的位置。</summary>
        /// <param name="index">条件槽位索引。</param>
        private void AddConditionalToScan(int index)
        {
            ref ConditionalSlot slot = ref _conditional[index];
            slot.ScanIndex = _conditionalScanCount;
            _conditionalScan[_conditionalScanCount] = index;
            _conditionalScanCount++;
        }

        /// <summary>把条件槽位从扫描表摘下，用尾部元素填补空位。</summary>
        /// <param name="index">条件槽位索引。</param>
        private void RemoveConditionalFromScan(int index)
        {
            ref ConditionalSlot slot = ref _conditional[index];
            int scanIndex = slot.ScanIndex;
            if (scanIndex < 0)
            {
                return;
            }

            int lastIndex = _conditionalScanCount - 1;
            if (scanIndex != lastIndex)
            {
                int moved = _conditionalScan[lastIndex];
                _conditionalScan[scanIndex] = moved;
                _conditional[moved].ScanIndex = scanIndex;
            }

            _conditionalScanCount = lastIndex;
            slot.ScanIndex = -1;
        }

        /// <summary>释放条件槽位并把版本号加一，使旧凭证失效。</summary>
        /// <param name="index">条件槽位索引。</param>
        private void FreeConditional(int index)
        {
            ref ConditionalSlot slot = ref _conditional[index];
                slot.Topic = TagId.Invalid;
            slot.Weight = 0;
            slot.Depth = 0;
            slot.Owner = null;
            slot.Data = default;
            slot.Condition = null;
            slot.ScanIndex = -1;
            slot.Active = false;
            slot.Version++;
            _freeConditional[_freeConditionalCount] = index;
            _freeConditionalCount++;
        }

        /// <summary>释放延迟槽位并把版本号加一，使旧凭证失效。槽位必须已从堆中移除。</summary>
        /// <param name="index">延迟槽位索引。</param>
        private void FreeDelayed(int index)
        {
            ref DelayedSlot slot = ref _delayed[index];
                slot.Topic = TagId.Invalid;
            slot.Weight = 0;
            slot.Depth = 0;
            slot.Owner = null;
            slot.Data = default;
            slot.DueSeconds = 0d;
            slot.HeapIndex = -1;
            slot.Active = false;
            slot.Version++;
            _freeDelayed[_freeDelayedCount] = index;
            _freeDelayedCount++;
            _delayedCount--;
        }

        /// <summary>把延迟槽位放入最小堆。</summary>
        /// <param name="index">延迟槽位索引。</param>
        private void PushDelayed(int index)
        {
            int heapIndex = _delayedHeapCount;
            _delayedHeap[heapIndex] = index;
            _delayed[index].HeapIndex = heapIndex;
            _delayedHeapCount++;
            SiftDelayedUp(heapIndex);
        }

        /// <summary>从最小堆取出到期时间最早的槽位，不释放槽位。</summary>
        /// <returns>堆顶槽位索引。</returns>
        private int PopDelayed()
        {
            int root = _delayedHeap[0];
            int lastIndex = _delayedHeapCount - 1;
            _delayedHeapCount = lastIndex;
            if (lastIndex > 0)
            {
                int moved = _delayedHeap[lastIndex];
                _delayedHeap[0] = moved;
                _delayed[moved].HeapIndex = 0;
                SiftDelayedDown(0);
            }

            _delayedHeap[lastIndex] = 0;
            _delayed[root].HeapIndex = -1;
            return root;
        }

        /// <summary>把延迟槽位从最小堆任意位置移除，并恢复堆顺序。</summary>
        /// <param name="index">延迟槽位索引。</param>
        private void RemoveDelayedFromHeap(int index)
        {
            ref DelayedSlot slot = ref _delayed[index];
            int heapIndex = slot.HeapIndex;
            if (heapIndex < 0)
            {
                return;
            }

            int lastIndex = _delayedHeapCount - 1;
            _delayedHeapCount = lastIndex;
            if (heapIndex < lastIndex)
            {
                int moved = _delayedHeap[lastIndex];
                _delayedHeap[heapIndex] = moved;
                _delayed[moved].HeapIndex = heapIndex;
                SiftDelayedUp(heapIndex);
                SiftDelayedDown(heapIndex);
            }

            _delayedHeap[lastIndex] = 0;
            slot.HeapIndex = -1;
        }

        /// <summary>延迟堆上浮，按到期时间排序，相同时间按槽位索引排序。</summary>
        /// <param name="index">起始堆位置。</param>
        private void SiftDelayedUp(int index)
        {
            while (index > 0)
            {
                int parent = (index - 1) >> 1;
                if (!IsDelayedBefore(_delayedHeap[index], _delayedHeap[parent]))
                {
                    break;
                }

                int swap = _delayedHeap[index];
                _delayedHeap[index] = _delayedHeap[parent];
                _delayedHeap[parent] = swap;
                _delayed[swap].HeapIndex = parent;
                _delayed[_delayedHeap[index]].HeapIndex = index;
                index = parent;
            }
        }

        /// <summary>延迟堆下沉，按到期时间排序，相同时间按槽位索引排序。</summary>
        /// <param name="index">起始堆位置。</param>
        private void SiftDelayedDown(int index)
        {
            while (true)
            {
                int left = index * 2 + 1;
                if (left >= _delayedHeapCount)
                {
                    break;
                }

                int right = left + 1;
                int best = left;
                if (right < _delayedHeapCount && IsDelayedBefore(_delayedHeap[right], _delayedHeap[left]))
                {
                    best = right;
                }

                if (!IsDelayedBefore(_delayedHeap[best], _delayedHeap[index]))
                {
                    break;
                }

                int swap = _delayedHeap[index];
                _delayedHeap[index] = _delayedHeap[best];
                _delayedHeap[best] = swap;
                _delayed[swap].HeapIndex = best;
                _delayed[_delayedHeap[index]].HeapIndex = index;
                index = best;
            }
        }

        /// <summary>比较两个延迟槽位谁先到期。</summary>
        /// <param name="left">左槽位索引。</param>
        /// <param name="right">右槽位索引。</param>
        /// <returns>左槽位先到期返回 true；时间相同时索引小的先到期。</returns>
        private bool IsDelayedBefore(int left, int right)
        {
            double leftDue = _delayed[left].DueSeconds;
            double rightDue = _delayed[right].DueSeconds;
            if (leftDue != rightDue)
            {
                return leftDue < rightDue;
            }

            return left < right;
        }

        /// <summary>把队列项放入最大堆。</summary>
        /// <param name="entry">队列项，按值复制。</param>
        private void PushQueue(in QueueEntry entry)
        {
            int index = _queueCount;
            _queue[index] = entry;
            _queueCount++;
            SiftQueueUp(index);
        }

        /// <summary>从最大堆取出权重最高的事件。同权重按序号先进先出。</summary>
        /// <param name="entry">有效时输出队列项。</param>
        /// <returns>队列非空返回 true。</returns>
        private bool TryPopQueue(out QueueEntry entry)
        {
            if (_queueCount == 0)
            {
                entry = default;
                return false;
            }

            entry = _queue[0];
            int lastIndex = _queueCount - 1;
            _queueCount = lastIndex;
            if (lastIndex > 0)
            {
                _queue[0] = _queue[lastIndex];
                SiftQueueDown(0);
            }

            _queue[lastIndex] = default;
            return true;
        }

        /// <summary>队列堆上浮，权重大的在上，同权重序号小的在上。</summary>
        /// <param name="index">起始堆位置。</param>
        private void SiftQueueUp(int index)
        {
            while (index > 0)
            {
                int parent = (index - 1) >> 1;
                if (!IsHigherPriority(in _queue[index], in _queue[parent]))
                {
                    break;
                }

                QueueEntry swap = _queue[index];
                _queue[index] = _queue[parent];
                _queue[parent] = swap;
                index = parent;
            }
        }

        /// <summary>队列堆下沉，权重大的在上，同权重序号小的在上。</summary>
        /// <param name="index">起始堆位置。</param>
        private void SiftQueueDown(int index)
        {
            while (true)
            {
                int left = index * 2 + 1;
                if (left >= _queueCount)
                {
                    break;
                }

                int right = left + 1;
                int best = left;
                if (right < _queueCount && IsHigherPriority(in _queue[right], in _queue[left]))
                {
                    best = right;
                }

                if (!IsHigherPriority(in _queue[best], in _queue[index]))
                {
                    break;
                }

                QueueEntry swap = _queue[index];
                _queue[index] = _queue[best];
                _queue[best] = swap;
                index = best;
            }
        }

        /// <summary>比较两个队列项的派发优先级。</summary>
        /// <param name="left">左队列项。</param>
        /// <param name="right">右队列项。</param>
        /// <returns>左项权重更大，或权重相同但序号更小时返回 true。</returns>
        private static bool IsHigherPriority(in QueueEntry left, in QueueEntry right)
        {
            if (left.Weight != right.Weight)
            {
                return left.Weight > right.Weight;
            }

            return left.Sequence < right.Sequence;
        }

        /// <summary>订阅槽位。由事件系统独占，不跨线程访问。</summary>
        private struct SubscriptionSlot
        {
            /// <summary>监听器引用。释放时清空。</summary>
            public IEventListener? Listener;

            /// <summary>失效检测对象。释放时清空。</summary>
            public object? Owner;

            /// <summary>订阅主题标签。释放时置为 <see cref="TagId.Invalid"/>。</summary>
            public TagId Topic;

            /// <summary>同主题链表中的下一个槽位，-1 表示没有。</summary>
            public int Next;

            /// <summary>同主题链表中的上一个槽位，-1 表示没有。</summary>
            public int Prev;

            /// <summary>槽位版本号，每次释放后自增。</summary>
            public int Version;

            /// <summary>是否仍在接收事件。</summary>
            public bool Active;

            /// <summary>是否已排队等待派发根结束后释放。</summary>
            public bool DeferredFree;
        }

        /// <summary>主题订阅链。头尾索引都指向订阅槽位数组。</summary>
        private sealed class TopicChain
        {
            /// <summary>链表头槽位索引，-1 表示空链。</summary>
            public int Head = -1;

            /// <summary>链表尾槽位索引，-1 表示空链。</summary>
            public int Tail = -1;
        }

        /// <summary>权重队列项。按值存入堆数组，不产生堆分配。</summary>
        private struct QueueEntry
        {
            /// <summary>事件主题标签。</summary>
            public TagId Topic;

            /// <summary>派发权重，越大越优先。</summary>
            public int Weight;

            /// <summary>入队序号，同权重时保证先进先出。</summary>
            public long Sequence;

            /// <summary>入队时的因果深度。</summary>
            public int Depth;

            /// <summary>失效检测对象，可为 null。</summary>
            public object? Owner;

            /// <summary>事件参数副本。</summary>
            public EventData Data;

            /// <summary>创建一个队列项。</summary>
            /// <param name="topic">事件主题标签。</param>
            /// <param name="weight">派发权重。</param>
            /// <param name="sequence">入队序号。</param>
            /// <param name="depth">因果深度。</param>
            /// <param name="owner">失效检测对象，可为 null。</param>
            /// <param name="data">事件参数副本。</param>
            public QueueEntry(TagId topic, int weight, long sequence, int depth, object? owner, in EventData data)
            {
                Topic = topic;
                Weight = weight;
                Sequence = sequence;
                Depth = depth;
                Owner = owner;
                Data = data;
            }
        }

        /// <summary>延迟事件槽位。由事件系统独占，不跨线程访问。</summary>
        private struct DelayedSlot
        {
            /// <summary>事件主题标签。</summary>
            public TagId Topic;

            /// <summary>进入队列后的权重。</summary>
            public int Weight;

            /// <summary>创建时的因果深度。</summary>
            public int Depth;

            /// <summary>失效检测对象，可为 null。</summary>
            public object? Owner;

            /// <summary>事件参数副本。</summary>
            public EventData Data;

            /// <summary>绝对到期时间，单位秒，基于事件系统累计时间。</summary>
            public double DueSeconds;

            /// <summary>在延迟堆中的位置，-1 表示不在堆中。</summary>
            public int HeapIndex;

            /// <summary>是否仍在等待到期。</summary>
            public bool Active;

            /// <summary>槽位版本号，每次释放后自增。</summary>
            public int Version;
        }

        /// <summary>条件事件槽位。由事件系统独占，不跨线程访问。</summary>
        private struct ConditionalSlot
        {
            /// <summary>条件满足后派发的事件主题标签。</summary>
            public TagId Topic;

            /// <summary>进入队列后的权重。</summary>
            public int Weight;

            /// <summary>创建时的因果深度。</summary>
            public int Depth;

            /// <summary>失效检测对象，可为 null。</summary>
            public object? Owner;

            /// <summary>条件满足时派发的参数副本。</summary>
            public EventData Data;

            /// <summary>条件对象，释放时清空。</summary>
            public IEventCondition? Condition;

            /// <summary>在条件扫描表中的位置，-1 表示不在表中。</summary>
            public int ScanIndex;

            /// <summary>是否仍在等待条件。</summary>
            public bool Active;

            /// <summary>槽位版本号，每次释放后自增。</summary>
            public int Version;
        }
    }
}
