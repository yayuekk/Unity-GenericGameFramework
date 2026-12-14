using System;
using GameFramework.Event;
using GameFramework.Tag;

namespace GameFramework.Runtime.Event
{
    /// <summary>
    /// 事件模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器都通过本类型订阅、瞬发、入队、
    /// 延迟和注册条件事件，不持有 <see cref="EventModule"/>，也不自己创建 <see cref="EventSystem"/>。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入；
    /// 每拍由组合根注册到 tick 驱动器，本类型不驱动事件，也不暴露 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，
    /// 不释放模块。所有成员只做一次转发，热路径零分配。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class EventService
    {
        /// <summary>已装入的事件服务。为 null 表示组合根还没初始化。</summary>
        private static IEventService? _service;

        /// <summary>是否已装入事件服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>当前活跃订阅数量。</summary>
        public static int SubscriptionCount
        {
            get { return CurrentOrThrow.SubscriptionCount; }
        }

        /// <summary>权重队列里尚未派发的事件数量。</summary>
        public static int QueuedEventCount
        {
            get { return CurrentOrThrow.QueuedEventCount; }
        }

        /// <summary>尚未到期的延迟事件数量。</summary>
        public static int DelayedEventCount
        {
            get { return CurrentOrThrow.DelayedEventCount; }
        }

        /// <summary>仍在等待条件的条件事件数量。</summary>
        public static int ConditionalEventCount
        {
            get { return CurrentOrThrow.ConditionalEventCount; }
        }

        /// <summary>累计派发事件数。</summary>
        public static long TotalDispatched
        {
            get { return CurrentOrThrow.TotalDispatched; }
        }

        /// <summary>累计被事件环保护拒绝的次数。</summary>
        public static long LoopRejectCount
        {
            get { return CurrentOrThrow.LoopRejectCount; }
        }

        /// <summary>累计因 owner 失效被移除的事件数量。</summary>
        public static long DeadOwnerRemovalCount
        {
            get { return CurrentOrThrow.DeadOwnerRemovalCount; }
        }

        /// <summary>
        /// 订阅主题，监听器同时作为 owner。监听器实现 <see cref="IEventListenerLiveness"/> 或 Unity 对象
        /// 被销毁时自动移除。冷路径，不分配。
        /// </summary>
        /// <param name="topic">事件主题标签，由组合根的标签注册表登记。</param>
        /// <param name="listener">回调，不得为 null。本类型不持有它的所有权。</param>
        /// <returns>订阅凭证；容量满时返回默认凭证并写 Warning。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventSubscription Subscribe(TagId topic, IEventListener listener)
        {
            return CurrentOrThrow.Subscribe(topic, listener);
        }

        /// <summary>订阅主题并显式指定 owner，owner 失效时自动移除。</summary>
        /// <param name="topic">事件主题标签，由组合根的标签注册表登记。</param>
        /// <param name="listener">回调，不得为 null。本类型不持有它的所有权。</param>
        /// <param name="owner">失效检测对象，不得为 null。本类型只保存引用。</param>
        /// <returns>订阅凭证；容量满时返回默认凭证并写 Warning。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 或 <paramref name="owner"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventSubscription Subscribe(TagId topic, IEventListener listener, object owner)
        {
            return CurrentOrThrow.Subscribe(topic, listener, owner);
        }

        /// <summary>取消订阅。取消是幂等的。</summary>
        /// <param name="subscription">订阅凭证。</param>
        /// <returns>真正取消了一个活跃订阅时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Cancel(EventSubscription subscription)
        {
            return CurrentOrThrow.Cancel(subscription);
        }

        /// <summary>查询订阅是否仍然有效。</summary>
        /// <param name="subscription">订阅凭证。</param>
        /// <returns>凭证指向活跃订阅时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsSubscriptionActive(EventSubscription subscription)
        {
            return CurrentOrThrow.IsSubscriptionActive(subscription);
        }

        /// <summary>瞬发事件。主拍同步派发；检测到事件环时拒绝并返回 false。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <returns>成功进入派发返回 true；被事件环保护拒绝返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Publish(TagId topic)
        {
            return CurrentOrThrow.Publish(topic);
        }

        /// <summary>带参数的瞬发事件。参数按值传入，不分配。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="data">事件参数，最多 15 个。调用方保留所有权。</param>
        /// <returns>成功进入派发返回 true；被事件环保护拒绝返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Publish(TagId topic, in EventData data)
        {
            return CurrentOrThrow.Publish(topic, data);
        }

        /// <summary>把事件放入权重队列。权重越大越先派发，同权重先进先出。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <returns>成功入队返回 true；队列满或深度超限返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Enqueue(TagId topic, int weight)
        {
            return CurrentOrThrow.Enqueue(topic, weight);
        }

        /// <summary>把带参数的事件放入权重队列。参数按值复制。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>成功入队返回 true；队列满或深度超限返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Enqueue(TagId topic, int weight, in EventData data)
        {
            return CurrentOrThrow.Enqueue(topic, weight, data);
        }

        /// <summary>把事件放入权重队列并绑定 owner，owner 失效后事件被丢弃。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，不得为 null。本类型只保存引用。</param>
        /// <returns>成功入队返回 true；owner 失效或队列满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Enqueue(TagId topic, int weight, object owner)
        {
            return CurrentOrThrow.Enqueue(topic, weight, owner);
        }

        /// <summary>把带参数的事件放入权重队列并绑定 owner。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，不得为 null。本类型只保存引用。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>成功入队返回 true；owner 失效或队列满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Enqueue(TagId topic, int weight, object owner, in EventData data)
        {
            return CurrentOrThrow.Enqueue(topic, weight, owner, data);
        }

        /// <summary>安排延迟事件。到期后进入权重队列，遵循每拍预算。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>延迟事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle Schedule(TagId topic, double delaySeconds, int weight)
        {
            return CurrentOrThrow.Schedule(topic, delaySeconds, weight);
        }

        /// <summary>安排带参数的延迟事件。参数按值复制。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>延迟事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle Schedule(TagId topic, double delaySeconds, int weight, in EventData data)
        {
            return CurrentOrThrow.Schedule(topic, delaySeconds, weight, data);
        }

        /// <summary>安排延迟事件并绑定 owner，owner 失效时事件在到期前被移除。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="owner">失效检测对象，不得为 null。本类型只保存引用。</param>
        /// <returns>延迟事件凭证；owner 失效、容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner)
        {
            return CurrentOrThrow.Schedule(topic, delaySeconds, weight, owner);
        }

        /// <summary>安排带参数的延迟事件并绑定 owner。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="owner">失效检测对象，不得为 null。本类型只保存引用。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>延迟事件凭证；owner 失效、容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner, in EventData data)
        {
            return CurrentOrThrow.Schedule(topic, delaySeconds, weight, owner, data);
        }

        /// <summary>注册条件事件。条件每拍求值，返回 true 时自动进入队列并移除自己。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。本类型只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle When(TagId topic, IEventCondition condition, int weight)
        {
            return CurrentOrThrow.When(topic, condition, weight);
        }

        /// <summary>注册带参数的条件事件。条件满足后把参数原样放入权重队列。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。本类型只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">条件满足时派发的参数，最多 15 个。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle When(TagId topic, IEventCondition condition, int weight, in EventData data)
        {
            return CurrentOrThrow.When(topic, condition, weight, data);
        }

        /// <summary>注册条件事件并显式指定 owner，owner 失效时事件被自动移除。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。本类型只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。本类型只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 或 <paramref name="owner"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle When(TagId topic, IEventCondition condition, object owner, int weight)
        {
            return CurrentOrThrow.When(topic, condition, owner, weight);
        }

        /// <summary>注册带参数的条件事件并显式指定 owner。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。本类型只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。本类型只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">条件满足时派发的参数，最多 15 个。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 或 <paramref name="owner"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static EventHandle When(TagId topic, IEventCondition condition, object owner, int weight, in EventData data)
        {
            return CurrentOrThrow.When(topic, condition, owner, weight, data);
        }

        /// <summary>取消延迟或条件事件。取消是幂等的。</summary>
        /// <param name="handle">延迟或条件事件凭证。</param>
        /// <returns>真正取消了一个等待中的事件时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Cancel(EventHandle handle)
        {
            return CurrentOrThrow.Cancel(handle);
        }

        /// <summary>查询延迟或条件事件是否仍在等待。</summary>
        /// <param name="handle">延迟或条件事件凭证。</param>
        /// <returns>事件仍在等待时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsPending(EventHandle handle)
        {
            return CurrentOrThrow.IsPending(handle);
        }

        /// <summary>清空全部订阅、队列、延迟和条件事件。Tick 或回调中调用返回 false。</summary>
        /// <returns>清空成功返回 true；正在 Tick 或派发中返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Clear()
        {
            return CurrentOrThrow.Clear();
        }

        /// <summary>
        /// 装入事件服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">事件服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IEventService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("事件服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下事件服务。只由组合根在停止 Tick 之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检，
        /// 避免一个模块装上、另一个模块冲突时留下半装状态。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(IEventService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static IEventService CurrentOrThrow
        {
            get
            {
                IEventService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "事件服务未初始化：Runtime 组合根先调用 EventService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
