using System;
using GameFramework.Event;
using GameFramework.Runtime.Diagnostics;
using GameFramework.Runtime.Tick;
using GameFramework.Tag;

namespace GameFramework.Runtime.Event
{
    /// <summary>
    /// 事件模块门面，位于 Runtime。持有一个 Core 的 <see cref="EventSystem"/>，把订阅、瞬发、权重队列、
    /// 延迟、条件和 owner 失效检测接到统一 tick 上，对上层只暴露 <see cref="IEventService"/>。
    /// <para>
    /// 层：Runtime 只做组装和每拍预算适配，不复制 Core 的派发、堆和事件环算法。每拍派发预算按
    /// <see cref="IDiagnosticsService.GetBudgetFactor"/> 缩放，压力越高每拍处理的事件越少，避免压力尖峰。
    /// </para>
    /// <para>
    /// 主题：使用 <see cref="TagId"/>，与标签模块共享同一份 <see cref="TagRegistry"/>；事件主题统一登记在
    /// <c>Event.</c> 前缀下，订阅和派发都是精确匹配。
    /// </para>
    /// <para>
    /// 寿命：由 Runtime 组合根 <see cref="GameRuntime"/> 在启动期创建并持有。Core 事件系统的槽位、
    /// 堆和字典都在构造时一次分配，属于启动期长生命；之后派发、入队和 Tick 正常路径零分配。
    /// </para>
    /// <para>
    /// 线程：只允许主拍调用，没有锁。实现 <see cref="ITickable"/>，由组合根注册到
    /// <see cref="TickDriver"/>；宿主不需要单独驱动事件系统。
    /// </para>
    /// </summary>
    public sealed class EventModule : IEventService, ITickable
    {
        /// <summary>Core 事件系统。由本模块创建并持有，不对外暴露；主题句柄共享标签注册表。</summary>
        private readonly EventSystem _events;

        /// <summary>性能服务，可为 null；null 时按无压力满预算派发。本模块不释放它。</summary>
        private readonly IDiagnosticsService? _diagnostics;

        /// <summary>每拍派发的基准上限，构造时从配置复制，运行期不改变。</summary>
        private readonly int _baseDispatchBudget;

        /// <summary>最近一拍使用的派发预算，诊断用。</summary>
        private int _lastDispatchBudget;

        /// <summary>最近一拍使用的预算系数，0 到 1 之间，诊断用。</summary>
        private float _budgetFactor;

        /// <summary>
        /// 创建事件模块并按配置一次分配 Core 事件系统的全部槽位。构造属于启动期分配。
        /// </summary>
        /// <param name="options">事件系统配置，可为 null；null 时使用 <see cref="EventOptions.Default"/>。本模块只读取。</param>
        /// <param name="diagnostics">性能服务，可为 null；null 时每拍使用满预算。本模块不释放它。</param>
        /// <param name="topicRegistry">
        /// 事件主题句柄所属的标签注册表，可为 null。组合根传入与标签模块共享的同一份注册表，
        /// 让事件主题和玩法标签使用同一套 <c>Event.</c> 前缀命名；本模块只保存引用，不释放它。
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> 里的容量或上限不合法。</exception>
        public EventModule(
            EventOptions? options = null,
            IDiagnosticsService? diagnostics = null,
            TagRegistry? topicRegistry = null)
        {
            EventOptions settings = options ?? EventOptions.Default;
            _events = new EventSystem(settings, topicRegistry);
            _diagnostics = diagnostics;
            _baseDispatchBudget = settings.MaxDispatchesPerTick;
            _budgetFactor = 1f;
            _lastDispatchBudget = _baseDispatchBudget;
        }

        /// <inheritdoc />
        public int SubscriptionCount
        {
            get { return _events.SubscriptionCount; }
        }

        /// <inheritdoc />
        public int QueuedEventCount
        {
            get { return _events.QueuedEventCount; }
        }

        /// <inheritdoc />
        public int DelayedEventCount
        {
            get { return _events.DelayedEventCount; }
        }

        /// <inheritdoc />
        public int ConditionalEventCount
        {
            get { return _events.ConditionalEventCount; }
        }

        /// <inheritdoc />
        public long TotalDispatched
        {
            get { return _events.TotalDispatched; }
        }

        /// <inheritdoc />
        public long LoopRejectCount
        {
            get { return _events.LoopRejectCount; }
        }

        /// <inheritdoc />
        public long DeadOwnerRemovalCount
        {
            get { return _events.DeadOwnerRemovalCount; }
        }

        /// <summary>最近一拍使用的权重队列派发预算，诊断用。</summary>
        public int LastDispatchBudget
        {
            get { return _lastDispatchBudget; }
        }

        /// <summary>最近一拍使用的预算系数，0 到 1 之间；没有性能服务时固定为 1，诊断用。</summary>
        public float BudgetFactor
        {
            get { return _budgetFactor; }
        }

        /// <inheritdoc />
        public EventSubscription Subscribe(TagId topic, IEventListener listener)
        {
            return _events.Subscribe(topic, listener);
        }

        /// <inheritdoc />
        public EventSubscription Subscribe(TagId topic, IEventListener listener, object owner)
        {
            return _events.Subscribe(topic, listener, owner);
        }

        /// <inheritdoc />
        public bool Cancel(EventSubscription subscription)
        {
            return _events.Cancel(subscription);
        }

        /// <inheritdoc />
        public bool IsSubscriptionActive(EventSubscription subscription)
        {
            return _events.IsSubscriptionActive(subscription);
        }

        /// <inheritdoc />
        public bool Publish(TagId topic)
        {
            return _events.Publish(topic);
        }

        /// <inheritdoc />
        public bool Publish(TagId topic, in EventData data)
        {
            return _events.Publish(topic, data);
        }

        /// <inheritdoc />
        public bool Enqueue(TagId topic, int weight)
        {
            return _events.Enqueue(topic, weight);
        }

        /// <inheritdoc />
        public bool Enqueue(TagId topic, int weight, in EventData data)
        {
            return _events.Enqueue(topic, weight, data);
        }

        /// <inheritdoc />
        public bool Enqueue(TagId topic, int weight, object owner)
        {
            return _events.Enqueue(topic, weight, owner);
        }

        /// <inheritdoc />
        public bool Enqueue(TagId topic, int weight, object owner, in EventData data)
        {
            return _events.Enqueue(topic, weight, owner, data);
        }

        /// <inheritdoc />
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight)
        {
            return _events.Schedule(topic, delaySeconds, weight);
        }

        /// <inheritdoc />
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight, in EventData data)
        {
            return _events.Schedule(topic, delaySeconds, weight, data);
        }

        /// <inheritdoc />
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner)
        {
            return _events.Schedule(topic, delaySeconds, weight, owner);
        }

        /// <inheritdoc />
        public EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner, in EventData data)
        {
            return _events.Schedule(topic, delaySeconds, weight, owner, data);
        }

        /// <inheritdoc />
        public EventHandle When(TagId topic, IEventCondition condition, int weight)
        {
            return _events.When(topic, condition, weight);
        }

        /// <inheritdoc />
        public EventHandle When(TagId topic, IEventCondition condition, int weight, in EventData data)
        {
            return _events.When(topic, condition, weight, data);
        }

        /// <inheritdoc />
        public EventHandle When(TagId topic, IEventCondition condition, object owner, int weight)
        {
            return _events.When(topic, condition, owner, weight);
        }

        /// <inheritdoc />
        public EventHandle When(TagId topic, IEventCondition condition, object owner, int weight, in EventData data)
        {
            return _events.When(topic, condition, owner, weight, data);
        }

        /// <inheritdoc />
        public bool Cancel(EventHandle handle)
        {
            return _events.Cancel(handle);
        }

        /// <inheritdoc />
        public bool IsPending(EventHandle handle)
        {
            return _events.IsPending(handle);
        }

        /// <inheritdoc />
        public bool Clear()
        {
            return _events.Clear();
        }

        /// <summary>
        /// 每拍推进事件系统。先按性能压力计算本拍派发预算，再让 Core 扫描失效 owner、求值条件、
        /// 促进到期延迟事件并按权重派发队列。热路径，正常路径零分配；重入 Tick 由 Core 忽略。
        /// </summary>
        /// <param name="deltaSeconds">本拍有效增量，单位秒；非法值已经由 tick 驱动器夹成 0。</param>
        public void OnTick(double deltaSeconds)
        {
            float factor = _diagnostics == null ? 1f : _diagnostics.GetBudgetFactor();
            if (factor < 0f)
            {
                factor = 0f;
            }
            else if (factor > 1f)
            {
                factor = 1f;
            }

            int budget = (int)(_baseDispatchBudget * factor);
            if (budget < 1)
            {
                budget = 1;
            }

            _budgetFactor = factor;
            _lastDispatchBudget = budget;
            _events.Tick(deltaSeconds, budget);
        }
    }
}
