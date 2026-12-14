using System;
using GameFramework.Event;
using GameFramework.Tag;

namespace GameFramework.Runtime.Event
{
    /// <summary>
    /// 对上层暴露的事件服务，位于 Runtime。Unity、XLua、Lua 和服务器通过静态类
    /// <see cref="EventService"/> 取用，不创建 <see cref="EventSystem"/>，也不自己驱动 Tick。
    /// <para>
    /// 能力范围：0 到 15 个参数的事件、瞬发派发、权重队列、延迟事件、条件事件、事件环保护和
    /// owner 失效自动移除。参数用 <see cref="EventData"/> 按值传入，运行期不装箱、不分配。
    /// </para>
    /// <para>
    /// 实现由 Runtime 组合根在启动期创建并持有；<c>Tick</c> 不进本接口，由组合根注册到
    /// <see cref="Tick.TickDriver"/> 驱动。本接口只暴露订阅、派发和状态查询。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁；订阅类操作是冷路径，派发和入队是热路径。
    /// 容量耗尽、事件环和 owner 失效都返回 false 或无效凭证，不抛异常。
    /// </para>
    /// </summary>
    public interface IEventService
    {
        /// <summary>当前活跃订阅数量。</summary>
        int SubscriptionCount { get; }

        /// <summary>权重队列里尚未派发的事件数量，不含延迟和条件事件。</summary>
        int QueuedEventCount { get; }

        /// <summary>尚未到期的延迟事件数量。</summary>
        int DelayedEventCount { get; }

        /// <summary>仍在等待条件的条件事件数量。</summary>
        int ConditionalEventCount { get; }

        /// <summary>累计派发事件数，包含瞬发、队列、延迟和条件事件。诊断用。</summary>
        long TotalDispatched { get; }

        /// <summary>累计被事件环保护拒绝的次数。诊断用。</summary>
        long LoopRejectCount { get; }

        /// <summary>累计因 owner 失效被移除的订阅、延迟和条件事件数量。诊断用。</summary>
        long DeadOwnerRemovalCount { get; }

        /// <summary>
        /// 订阅主题，监听器同时作为 owner。监听器实现 <see cref="IEventListenerLiveness"/> 时按自己的
        /// <c>IsAlive</c> 自动移除；Unity 对象由宿主注入的校验器判断。
        /// </summary>
        /// <param name="topic">事件主题标签，由组合根的标签注册表登记。</param>
        /// <param name="listener">回调，不得为 null。事件服务只保存引用。</param>
        /// <returns>订阅凭证；容量满时返回默认凭证并写 Warning。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        EventSubscription Subscribe(TagId topic, IEventListener listener);

        /// <summary>订阅主题并显式指定 owner。owner 只用于失效检测，不会传给监听器。</summary>
        /// <param name="topic">事件主题标签，由组合根的标签注册表登记。</param>
        /// <param name="listener">回调，不得为 null。事件服务只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件服务只保存引用。</param>
        /// <returns>订阅凭证；容量满时返回默认凭证并写 Warning。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 或 <paramref name="owner"/> 为 null。</exception>
        EventSubscription Subscribe(TagId topic, IEventListener listener, object owner);

        /// <summary>取消订阅。派发期间取消立即停止收到后续事件，槽位在派发根返回后释放。</summary>
        /// <param name="subscription">订阅凭证。</param>
        /// <returns>真正取消了一个活跃订阅时返回 true。</returns>
        bool Cancel(EventSubscription subscription);

        /// <summary>查询订阅是否仍然有效。owner 失效后返回 false。</summary>
        /// <param name="subscription">订阅凭证。</param>
        /// <returns>凭证指向活跃订阅时返回 true。</returns>
        bool IsSubscriptionActive(EventSubscription subscription);

        /// <summary>瞬发事件。主拍同步派发；检测到当前路径重复主题时拒绝并返回 false。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <returns>成功进入派发返回 true；被事件环保护拒绝返回 false。</returns>
        bool Publish(TagId topic);

        /// <summary>带参数的瞬发事件。参数按值传入，不分配。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="data">事件参数，最多 15 个。调用方保留所有权。</param>
        /// <returns>成功进入派发返回 true；被事件环保护拒绝返回 false。</returns>
        bool Publish(TagId topic, in EventData data);

        /// <summary>
        /// 把事件放入权重队列。权重越大越先派发，同权重先进先出；每拍派发数量受预算限制。
        /// </summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，任意 int；越大越优先。</param>
        /// <returns>成功入队返回 true；队列满或深度超限返回 false。</returns>
        bool Enqueue(TagId topic, int weight);

        /// <summary>把带参数的事件放入权重队列。参数按值复制。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>成功入队返回 true；队列满或深度超限返回 false。</returns>
        bool Enqueue(TagId topic, int weight, in EventData data);

        /// <summary>把事件放入权重队列并绑定 owner，owner 失效后事件被丢弃。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件服务只保存引用。</param>
        /// <returns>成功入队返回 true；owner 失效、队列满或深度超限返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        bool Enqueue(TagId topic, int weight, object owner);

        /// <summary>把带参数的事件放入权重队列并绑定 owner。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="weight">权重，越大越优先。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件服务只保存引用。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>成功入队返回 true；owner 失效、队列满或深度超限返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        bool Enqueue(TagId topic, int weight, object owner, in EventData data);

        /// <summary>安排延迟事件。延迟到期后进入权重队列，遵循同一套每拍预算。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>延迟事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        EventHandle Schedule(TagId topic, double delaySeconds, int weight);

        /// <summary>安排带参数的延迟事件。参数按值复制。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>延迟事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        EventHandle Schedule(TagId topic, double delaySeconds, int weight, in EventData data);

        /// <summary>安排延迟事件并绑定 owner，owner 失效时事件在到期前被移除。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件服务只保存引用。</param>
        /// <returns>延迟事件凭证；owner 失效、容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner);

        /// <summary>安排带参数的延迟事件并绑定 owner。</summary>
        /// <param name="topic">事件主题标签。</param>
        /// <param name="delaySeconds">延迟秒数，必须大于等于 0 且有限。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件服务只保存引用。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        /// <returns>延迟事件凭证；owner 失效、容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="delaySeconds"/> 为负数、NaN 或无穷大。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> 为 null。</exception>
        EventHandle Schedule(TagId topic, double delaySeconds, int weight, object owner, in EventData data);

        /// <summary>
        /// 注册条件事件。条件每拍求值，返回 true 时自动进入权重队列并移除自己。
        /// 条件对象同时作为 owner，失效时事件在求值前被移除。
        /// </summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件服务只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 为 null。</exception>
        EventHandle When(TagId topic, IEventCondition condition, int weight);

        /// <summary>注册带参数的条件事件。条件满足后把参数原样放入权重队列。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件服务只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">条件满足时派发的参数，最多 15 个。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 为 null。</exception>
        EventHandle When(TagId topic, IEventCondition condition, int weight, in EventData data);

        /// <summary>注册条件事件并显式指定 owner，owner 失效时事件被自动移除。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件服务只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件服务只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 或 <paramref name="owner"/> 为 null。</exception>
        EventHandle When(TagId topic, IEventCondition condition, object owner, int weight);

        /// <summary>注册带参数的条件事件并显式指定 owner。</summary>
        /// <param name="topic">满足条件后派发的事件主题标签。</param>
        /// <param name="condition">条件，不得为 null。事件服务只保存引用。</param>
        /// <param name="owner">失效检测对象，不得为 null。事件服务只保存引用。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="data">条件满足时派发的参数，最多 15 个。</param>
        /// <returns>条件事件凭证；容量满或深度超限时返回 <see cref="EventHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="condition"/> 或 <paramref name="owner"/> 为 null。</exception>
        EventHandle When(TagId topic, IEventCondition condition, object owner, int weight, in EventData data);

        /// <summary>取消延迟或条件事件。取消是幂等的。</summary>
        /// <param name="handle">延迟或条件事件凭证。</param>
        /// <returns>真正取消了一个等待中的事件时返回 true。</returns>
        bool Cancel(EventHandle handle);

        /// <summary>查询延迟或条件事件是否仍在等待。</summary>
        /// <param name="handle">延迟或条件事件凭证。</param>
        /// <returns>事件仍在等待时返回 true。</returns>
        bool IsPending(EventHandle handle);

        /// <summary>清空全部订阅、队列、延迟和条件事件，让旧凭证失效。Tick 或回调中调用返回 false。</summary>
        /// <returns>清空成功返回 true；正在 Tick 或派发中返回 false。</returns>
        bool Clear();
    }
}
