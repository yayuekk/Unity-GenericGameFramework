using System;
using GameFramework.Event;
using GameFramework.Logging;
using GameFramework.Runtime.Event;
using GameFramework.Runtime.Tag;
using GameFramework.Tag;
using UnityEngine;

namespace GameFramework.Unity.Event
{
    /// <summary>
    /// MonoBehaviour 事件监听基类，位于 Unity。派生类只写 <see cref="OnEvent"/>，在
    /// <see cref="OnEnable"/> 时自动订阅、<see cref="OnDisable"/> 和 <see cref="OnDestroy"/> 时自动取消，
    /// 不需要业务自己保存取消凭证。
    /// <para>
    /// 层：只依赖 <see cref="EventService"/> 静态门面、<see cref="TagService"/> 和 Core 参数结构。GameObject
    /// 被销毁但没走 <see cref="OnDisable"/> 时，Core 仍会通过 <see cref="UnityEventOwnerValidator"/> 在派发前或
    /// 每拍扫描时把订阅移除，不会调用到已销毁对象。
    /// </para>
    /// <para>
    /// 主题：Inspector 里填 <c>Event.</c> 前缀的点分主题名，启用时通过 <see cref="TagService"/> 解析成
    /// <see cref="TagId"/> 并缓存；运行期也可以直接用 <see cref="Topic"/> 指定已经解析好的句柄。
    /// 订阅和派发都是精确匹配，不展开父标签。
    /// </para>
    /// <para>
    /// 寿命与分配：订阅发生在启用时，取消在禁用或销毁时；每次订阅只分配一个值类型凭证保存在字段里。
    /// 主题名解析只发生在启用时，属于冷路径；回调参数 <see cref="EventData"/> 按 <c>in</c> 传入，不装箱。
    /// </para>
    /// <para>
    /// 线程：所有 Unity 消息和回调都在主线程；派生类不要在 <see cref="OnEvent"/> 里阻塞。
    /// </para>
    /// </summary>
    public abstract class UnityEventListener : MonoBehaviour, IEventListener, IEventListenerLiveness
    {
        /// <summary>
        /// 序列化保存的事件主题名，例如 <c>Event.Battle.UnitDamaged</c>。可在 Inspector 里配置；
        /// 启用时解析成 <see cref="Topic"/>，解析失败写 Warning 并跳过订阅。
        /// </summary>
        [SerializeField]
        private string _topicName = string.Empty;

        /// <summary>解析后的主题句柄。由 <see cref="Topic"/> 或启用时的名字解析写入，未解析时是默认值。</summary>
        private TagId _topic;

        /// <summary>当前订阅凭证。未启用或运行时未安装时是默认凭证。</summary>
        private EventSubscription _subscription;

        /// <summary>
        /// 监听的主题标签。启用中修改会先取消旧订阅、再订阅新主题；未启用时只记录，等下次启用。
        /// 从这里写入不会改动 Inspector 里的主题名。
        /// </summary>
        public TagId Topic
        {
            get { return _topic; }
            set
            {
                if (_topic == value)
                {
                    return;
                }

                _topic = value;
                if (isActiveAndEnabled)
                {
                    Unsubscribe();
                    Subscribe();
                }
            }
        }

        /// <summary>
        /// 是否仍然存活。Unity 对象被销毁后返回 false，事件系统在派发前或每拍扫描时自动移除订阅。
        /// 只由事件系统在主线程读取，不分配。
        /// </summary>
        public bool IsAlive
        {
            get { return this != null; }
        }

        /// <summary>
        /// Unity 启用消息。先把 Inspector 里的主题名解析成句柄，再自动订阅当前主题；
        /// 派生类重写时必须调用基类实现，否则不会收到事件。
        /// </summary>
        protected virtual void OnEnable()
        {
            ResolveTopic();
            Subscribe();
        }

        /// <summary>
        /// Unity 禁用消息。自动取消订阅；派生类重写时必须调用基类实现。
        /// </summary>
        protected virtual void OnDisable()
        {
            Unsubscribe();
        }

        /// <summary>
        /// Unity 销毁消息。再次取消订阅，作为没有走 <see cref="OnDisable"/> 时的兜底；
        /// 派生类重写时必须调用基类实现。
        /// </summary>
        protected virtual void OnDestroy()
        {
            Unsubscribe();
        }

        /// <summary>
        /// 收到订阅主题的事件。由 Core 在主拍调用；派生类在这里处理业务，不要保存
        /// <paramref name="data"/> 的引用，需要延后使用时先复制需要的值。
        /// </summary>
        /// <param name="topic">事件主题标签，等于 <see cref="Topic"/>。</param>
        /// <param name="data">事件参数，最多 15 个。只在本次回调内有效。</param>
        public abstract void OnEvent(TagId topic, in EventData data);

        /// <summary>
        /// 把 Inspector 里的主题名解析成句柄。只解析一次，句柄已有效或名字为空时直接返回。
        /// 冷路径，只在启用时调用；标签服务未安装或主题未登记时写 Warning，留给 <see cref="Subscribe"/> 跳过订阅。
        /// </summary>
        private void ResolveTopic()
        {
            if (_topic.IsValid || string.IsNullOrEmpty(_topicName))
            {
                return;
            }

            if (!TagService.IsInitialized)
            {
                this.Warning("标签服务尚未初始化，UnityEventListener 的主题无法解析：{0}", _topicName);
                return;
            }

            if (TagService.TryGetTag(_topicName, out TagId topic))
            {
                _topic = topic;
                return;
            }

            this.Warning("事件主题未登记，UnityEventListener 不会订阅：{0}", _topicName);
        }

        /// <summary>向 <see cref="EventService"/> 订阅当前主题；主题无效或运行时未安装时写 Warning 并跳过。</summary>
        private void Subscribe()
        {
            if (_subscription.IsActive)
            {
                return;
            }

            if (!_topic.IsValid)
            {
                this.Warning("UnityEventListener 没有有效主题，订阅被跳过。");
                return;
            }

            if (!EventService.IsInitialized)
            {
                this.Warning("事件服务尚未初始化，UnityEventListener 的订阅被跳过。");
                return;
            }

            _subscription = EventService.Subscribe(_topic, this, this);
        }

        /// <summary>取消当前订阅；未订阅、运行时已关闭或凭证已失效时是空操作。</summary>
        private void Unsubscribe()
        {
            if (!_subscription.IsValid)
            {
                return;
            }

            EventSubscription subscription = _subscription;
            _subscription = default;
            if (EventService.IsInitialized)
            {
                EventService.Cancel(subscription);
            }
        }
    }
}
