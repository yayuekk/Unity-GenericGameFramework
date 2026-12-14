using System;

namespace GameFramework.Event
{
    /// <summary>
    /// 事件系统的启动期配置，位于 Core。所有容量和上限在构造 <see cref="EventSystem"/> 时一次确定，
    /// 之后不扩容；构造期校验，失败时抛参数异常，不留半创建状态。
    /// <para>
    /// 层：Core 配置类型，Runtime 组合根通过构造函数接收，Unity 层在
    /// <c>UnityRuntimeBootstrap</c> 里构造并把 <see cref="IEventOwnerValidator"/> 注入进来。
    /// </para>
    /// <para>
    /// 主题现在是 <see cref="GameFramework.Tag.TagId"/>；事件系统构造时另外接收标签注册表，
    /// <see cref="TopicCapacity"/> 只决定主题链字典的初始容量。
    /// </para>
    /// <para>
    /// 寿命：启动期创建，事件系统只读取；不持有校验器的所有权，由创建者释放。
    /// 属于启动期长生命分配。
    /// </para>
    /// <para>线程：构造后只读，可跨线程读取；事件系统本身只在主拍使用。</para>
    /// </summary>
    public sealed class EventOptions
    {
        /// <summary>默认配置。事件系统没有传入配置时使用它；只读，不要在运行期修改。</summary>
        public static readonly EventOptions Default = new EventOptions();

        /// <summary>
        /// 创建事件系统配置。所有容量必须大于 0；不传时使用默认值。
        /// 构造属于启动期分配，之后只读。
        /// </summary>
        /// <param name="subscriptionCapacity">同时存在的订阅上限，必须大于 0。</param>
        /// <param name="topicCapacity">主题链表的初始容量，必须大于 0。</param>
        /// <param name="queueCapacity">权重队列上限，必须大于 0。</param>
        /// <param name="delayedCapacity">同时存在的延迟事件上限，必须大于 0。</param>
        /// <param name="conditionalCapacity">同时存在的条件事件上限，必须大于 0。</param>
        /// <param name="maxDispatchDepth">一条派发链允许的最大深度，必须大于 0。</param>
        /// <param name="maxDispatchesPerTick">每拍从权重队列派发的默认上限，必须大于 0。</param>
        /// <param name="livenessScanBudget">每拍扫描订阅 owner 的数量上限，必须大于 0。</param>
        /// <param name="ownerValidator">额外的 owner 校验器，可为 null。本类型不持有它的所有权。</param>
        /// <exception cref="ArgumentOutOfRangeException">任一容量或上限小于等于 0。</exception>
        public EventOptions(
            int subscriptionCapacity = 256,
            int topicCapacity = 64,
            int queueCapacity = 1024,
            int delayedCapacity = 256,
            int conditionalCapacity = 64,
            int maxDispatchDepth = 32,
            int maxDispatchesPerTick = 64,
            int livenessScanBudget = 64,
            IEventOwnerValidator? ownerValidator = null)
        {
            if (subscriptionCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(subscriptionCapacity), "订阅容量必须大于 0。");
            }

            if (topicCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(topicCapacity), "主题容量必须大于 0。");
            }

            if (queueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(queueCapacity), "事件队列容量必须大于 0。");
            }

            if (delayedCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(delayedCapacity), "延迟事件容量必须大于 0。");
            }

            if (conditionalCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(conditionalCapacity), "条件事件容量必须大于 0。");
            }

            if (maxDispatchDepth <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDispatchDepth), "派发链深度上限必须大于 0。");
            }

            if (maxDispatchesPerTick <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDispatchesPerTick), "每拍派发上限必须大于 0。");
            }

            if (livenessScanBudget <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(livenessScanBudget), "存活扫描预算必须大于 0。");
            }

            SubscriptionCapacity = subscriptionCapacity;
            TopicCapacity = topicCapacity;
            QueueCapacity = queueCapacity;
            DelayedCapacity = delayedCapacity;
            ConditionalCapacity = conditionalCapacity;
            MaxDispatchDepth = maxDispatchDepth;
            MaxDispatchesPerTick = maxDispatchesPerTick;
            LivenessScanBudget = livenessScanBudget;
            OwnerValidator = ownerValidator;
        }

        /// <summary>同时存在的订阅上限。达到后新的订阅被拒绝并写 Warning。</summary>
        public int SubscriptionCapacity { get; }

        /// <summary>主题链表的初始容量。第一次遇到新主题时会创建一条链。</summary>
        public int TopicCapacity { get; }

        /// <summary>权重队列上限。达到后新事件被丢弃并写 Warning。</summary>
        public int QueueCapacity { get; }

        /// <summary>同时存在的延迟事件上限。达到后新的延迟事件被拒绝。</summary>
        public int DelayedCapacity { get; }

        /// <summary>同时存在的条件事件上限。达到后新的条件事件被拒绝。</summary>
        public int ConditionalCapacity { get; }

        /// <summary>派发链深度上限，也是事件环保护的上限。</summary>
        public int MaxDispatchDepth { get; }

        /// <summary>每拍从权重队列派发的默认上限；Runtime 会按性能压力再缩放。</summary>
        public int MaxDispatchesPerTick { get; }

        /// <summary>每拍扫描订阅 owner 的数量上限。订阅多时分摊到多拍完成。</summary>
        public int LivenessScanBudget { get; }

        /// <summary>额外的 owner 校验器，可为 null。由宿主创建并持有，事件系统不释放。</summary>
        public IEventOwnerValidator? OwnerValidator { get; }
    }
}
