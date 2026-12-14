using System;
using System.Collections.Generic;
using GameFramework.Event;
using GameFramework.Runtime.Event;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 视图的事件与绑定登记袋，位于 Unity 层。视图在 <c>OnInit</c> / <c>OnShow</c> 里把订阅和回调适配器放进来，
    /// 关闭或卸载时一次清空，业务不需要手动反注册。
    /// <para>
    /// 职责：只保存取消凭证和可释放对象，不派发事件、不解释主题。订阅本身由 <c>EventService</c> 持有。
    /// </para>
    /// <para>
    /// 寿命与分配：由 <see cref="UIViewBase"/> 在初始化时按容量创建一次，属于视图生命周期内的长生命分配；
    /// 清空时不释放列表，只取消订阅和释放元素，列表留给下一次显示复用。线程：只在 Unity 主线程使用。
    /// </para>
    /// </summary>
    public sealed class UIEventBag
    {
        /// <summary>默认容量，覆盖一个普通界面的事件和绑定数量。</summary>
        public const int DefaultCapacity = 8;

        /// <summary>待取消的事件订阅。清空时逐个 <c>Cancel</c>，然后清空列表。</summary>
        private readonly List<EventSubscription> _subscriptions;

        /// <summary>待释放的回调适配器。清空时逐个 <c>Dispose</c>，然后清空列表。</summary>
        private readonly List<IDisposable> _disposables;

        /// <summary>创建一个空袋子。</summary>
        /// <param name="capacity">两类登记各自的初始容量，小于 1 时按 <see cref="DefaultCapacity"/>。</param>
        public UIEventBag(int capacity = DefaultCapacity)
        {
            int size = capacity < 1 ? DefaultCapacity : capacity;
            _subscriptions = new List<EventSubscription>(size);
            _disposables = new List<IDisposable>(size);
        }

        /// <summary>当前登记的事件订阅数，诊断用。</summary>
        public int SubscriptionCount
        {
            get { return _subscriptions.Count; }
        }

        /// <summary>当前登记的可释放对象数，诊断用。</summary>
        public int DisposableCount
        {
            get { return _disposables.Count; }
        }

        /// <summary>登记一个事件订阅，袋子清空时取消它。</summary>
        /// <param name="subscription">已注册的订阅；无效值直接忽略。</param>
        public void Add(EventSubscription subscription)
        {
            if (subscription.IsValid)
            {
                _subscriptions.Add(subscription);
            }
        }

        /// <summary>登记一个可释放对象，袋子清空时释放它。所有权转移给袋子。</summary>
        /// <param name="disposable">回调适配器，可为 null；null 直接忽略。</param>
        public void Add(IDisposable disposable)
        {
            if (disposable != null)
            {
                _disposables.Add(disposable);
            }
        }

        /// <summary>
        /// 取消全部订阅并释放全部适配器，然后清空列表。重复调用是空操作。
        /// 元素只做取消和释放，不回调业务。
        /// </summary>
        public void Clear()
        {
            for (int i = 0; i < _subscriptions.Count; i++)
            {
                EventSubscription subscription = _subscriptions[i];
                if (subscription.IsValid)
                {
                    subscription.Cancel();
                }
            }

            _subscriptions.Clear();

            for (int i = 0; i < _disposables.Count; i++)
            {
                IDisposable disposable = _disposables[i];
                if (disposable != null)
                {
                    disposable.Dispose();
                }
            }

            _disposables.Clear();
        }
    }
}
