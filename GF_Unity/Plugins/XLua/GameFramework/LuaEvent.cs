using System;
using GameFramework.Event;
using GameFramework.Logging;
using GameFramework.Runtime.Event;
using GameFramework.Runtime.Tag;
using GameFramework.Tag;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的事件入口，位于 XLua 层。Lua 用点分主题名订阅、派发、入队和安排延迟事件，参数统一用
    /// 一个 Lua 数组传入、按位置展开给回调。
    /// <para>
    /// 职责：把主题名解析成 <see cref="TagId"/>，把 Lua 数组转成 <see cref="EventData"/>，
    /// 保存和释放回调适配器。不创建事件系统，也不驱动每拍派发。
    /// </para>
    /// <para>
    /// 寿命与分配：返回的订阅和延迟凭证由 Lua 持有，内部各持有一个 <c>LuaFunction</c> 引用，
    /// 取消时归还。主题名解析、事件参数转换和派发到 Lua 都属于 Lua 边界冷路径，允许装箱和数组分配；
    /// 纯 C# 订阅者仍走零分配路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁；回调在主拍触发。</para>
    /// </summary>
    public static class LuaEvent
    {
        /// <summary>事件参数的最大个数，由 <see cref="EventData"/> 的固定槽位决定。</summary>
        private const int MaxArguments = 15;

        /// <summary>订阅主题。主题必须已经在标签注册表里登记，否则写 Warning 并返回 null。</summary>
        /// <param name="topicName">点分主题名，例如 <c>Event.Battle.UnitDamaged</c>。</param>
        /// <param name="handler">Lua 回调，参数依次为主题名和事件参数。本方法取得它的释放责任。</param>
        /// <returns>取消凭证；主题未登记、回调为空或容量满时返回 null。</returns>
        public static LuaEventSubscription Subscribe(string topicName, LuaFunction handler)
        {
            if (handler == null)
            {
                Log.Warning("LuaEvent.Subscribe 忽略空回调。");
                return null;
            }

            if (!TryResolveTopic(topicName, out TagId topic))
            {
                LuaBridge.Release(ref handler);
                return null;
            }

            LuaEventListener listener = new LuaEventListener(topicName, handler);
            EventSubscription subscription;
            try
            {
                subscription = EventService.Subscribe(topic, listener);
            }
            catch (Exception exception)
            {
                listener.Dispose();
                Log.Error(exception);
                return null;
            }

            if (!subscription.IsValid)
            {
                listener.Dispose();
                return null;
            }

            return new LuaEventSubscription(subscription, listener);
        }

        /// <summary>瞬发无参数事件。主拍同步派发，检测到事件环时返回 false。</summary>
        /// <param name="topicName">点分主题名。</param>
        /// <returns>进入派发返回 true；主题未登记或事件环被拒绝返回 false。</returns>
        public static bool Publish(string topicName)
        {
            return Publish(topicName, null);
        }

        /// <summary>瞬发带参数事件，参数按位置装进事件槽位。</summary>
        /// <param name="topicName">点分主题名。</param>
        /// <param name="args">Lua 数组形式的参数，可为 null 或空。</param>
        /// <returns>进入派发返回 true；主题未登记、参数超过 15 个或事件环被拒绝返回 false。</returns>
        public static bool Publish(string topicName, object[] args)
        {
            if (!TryResolveTopic(topicName, out TagId topic))
            {
                return false;
            }

            if (!TryBuildData(args, out EventData data))
            {
                return false;
            }

            return data.IsEmpty ? EventService.Publish(topic) : EventService.Publish(topic, data);
        }

        /// <summary>把无参数事件放进权重队列，由每拍预算派发。</summary>
        /// <param name="topicName">点分主题名。</param>
        /// <param name="weight">权重，越大越先派发。</param>
        /// <returns>入队成功返回 true；队列满或主题未登记返回 false。</returns>
        public static bool Enqueue(string topicName, int weight)
        {
            return Enqueue(topicName, weight, null);
        }

        /// <summary>把带参数事件放进权重队列。</summary>
        /// <param name="topicName">点分主题名。</param>
        /// <param name="weight">权重，越大越先派发。</param>
        /// <param name="args">Lua 数组形式的参数，可为 null 或空。</param>
        /// <returns>入队成功返回 true；参数非法、队列满或主题未登记返回 false。</returns>
        public static bool Enqueue(string topicName, int weight, object[] args)
        {
            if (!TryResolveTopic(topicName, out TagId topic))
            {
                return false;
            }

            if (!TryBuildData(args, out EventData data))
            {
                return false;
            }

            return data.IsEmpty ? EventService.Enqueue(topic, weight) : EventService.Enqueue(topic, weight, data);
        }

        /// <summary>安排延迟事件，到期后进入权重队列。延迟和权重都受事件系统容量限制。</summary>
        /// <param name="topicName">点分主题名。</param>
        /// <param name="delaySeconds">延迟秒数，必须是非负有限值。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="args">Lua 数组形式的参数，可为 null 或空。</param>
        /// <returns>可取消的延迟凭证；参数非法或容量满时返回 null。</returns>
        public static LuaEventHandle Schedule(string topicName, double delaySeconds, int weight, object[] args = null)
        {
            if (!TryResolveTopic(topicName, out TagId topic))
            {
                return null;
            }

            if (!TryBuildData(args, out EventData data))
            {
                return null;
            }

            try
            {
                EventHandle handle = data.IsEmpty
                    ? EventService.Schedule(topic, delaySeconds, weight)
                    : EventService.Schedule(topic, delaySeconds, weight, data);

                return handle.IsValid ? new LuaEventHandle(handle, null) : null;
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>注册条件事件：条件每拍求值，返回 true 时进入权重队列并自动移除。</summary>
        /// <param name="topicName">点分主题名。</param>
        /// <param name="condition">Lua 条件回调，返回 true 表示满足；本方法取得它的释放责任。</param>
        /// <param name="weight">进入队列后的权重。</param>
        /// <param name="args">条件满足时派发的参数，可为 null 或空。</param>
        /// <returns>可取消的条件凭证；参数非法或容量满时返回 null。</returns>
        public static LuaEventHandle When(string topicName, LuaFunction condition, int weight, object[] args = null)
        {
            if (condition == null)
            {
                Log.Warning("LuaEvent.When 忽略空条件。");
                return null;
            }

            if (!TryResolveTopic(topicName, out TagId topic))
            {
                LuaBridge.Release(ref condition);
                return null;
            }

            if (!TryBuildData(args, out EventData data))
            {
                LuaBridge.Release(ref condition);
                return null;
            }

            LuaEventCondition adapter = new LuaEventCondition(condition);
            try
            {
                EventHandle handle = data.IsEmpty
                    ? EventService.When(topic, adapter, weight)
                    : EventService.When(topic, adapter, weight, data);

                if (!handle.IsValid)
                {
                    adapter.Dispose();
                    return null;
                }

                return new LuaEventHandle(handle, adapter);
            }
            catch (Exception exception)
            {
                adapter.Dispose();
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>清空全部订阅、队列、延迟和条件事件。正在 Tick 或派发中调用返回 false。</summary>
        /// <returns>清空成功返回 true。</returns>
        public static bool Clear()
        {
            return EventService.Clear();
        }

        /// <summary>把主题名解析成已登记的标签句柄，未登记时写 Warning。</summary>
        /// <param name="topicName">点分主题名。</param>
        /// <param name="topic">解析成功时写入句柄。</param>
        /// <returns>主题已登记返回 true。</returns>
        private static bool TryResolveTopic(string topicName, out TagId topic)
        {
            topic = TagId.Invalid;
            if (string.IsNullOrWhiteSpace(topicName))
            {
                Log.Warning("LuaEvent 收到空白主题名。");
                return false;
            }

            try
            {
                if (TagService.TryGetTag(topicName, out topic))
                {
                    return true;
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return false;
            }

            Log.Warning("LuaEvent 主题未登记：" + topicName);
            return false;
        }

        /// <summary>把 Lua 数组转成事件参数。没有参数时返回 <see cref="EventData.Empty"/>。</summary>
        /// <param name="args">Lua 数组形式的参数，可为 null 或空。</param>
        /// <param name="data">成功时写入事件数据。</param>
        /// <returns>参数个数合法返回 true；超过 15 个返回 false。</returns>
        private static bool TryBuildData(object[] args, out EventData data)
        {
            data = EventData.Empty;
            if (args == null || args.Length == 0)
            {
                return true;
            }

            if (args.Length > MaxArguments)
            {
                Log.Warning("LuaEvent 参数超过 15 个，本次事件被丢弃。");
                return false;
            }

            data = BuildData(args);
            return true;
        }

        /// <summary>按参数个数选择对应的 <see cref="EventData.Create(EventArg)"/> 重载。</summary>
        /// <param name="args">参数数组，长度 1 到 15。</param>
        /// <returns>已经装好参数的不可变事件数据。</returns>
        private static EventData BuildData(object[] args)
        {
            switch (args.Length)
            {
                case 1:
                    return EventData.Create(EventArg.FromObject(args[0]));
                case 2:
                    return EventData.Create(EventArg.FromObject(args[0]), EventArg.FromObject(args[1]));
                case 3:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]));
                case 4:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]));
                case 5:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]));
                case 6:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]));
                case 7:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]));
                case 8:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]));
                case 9:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]), EventArg.FromObject(args[8]));
                case 10:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]), EventArg.FromObject(args[8]),
                        EventArg.FromObject(args[9]));
                case 11:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]), EventArg.FromObject(args[8]),
                        EventArg.FromObject(args[9]), EventArg.FromObject(args[10]));
                case 12:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]), EventArg.FromObject(args[8]),
                        EventArg.FromObject(args[9]), EventArg.FromObject(args[10]), EventArg.FromObject(args[11]));
                case 13:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]), EventArg.FromObject(args[8]),
                        EventArg.FromObject(args[9]), EventArg.FromObject(args[10]), EventArg.FromObject(args[11]),
                        EventArg.FromObject(args[12]));
                case 14:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]), EventArg.FromObject(args[8]),
                        EventArg.FromObject(args[9]), EventArg.FromObject(args[10]), EventArg.FromObject(args[11]),
                        EventArg.FromObject(args[12]), EventArg.FromObject(args[13]));
                default:
                    return EventData.Create(
                        EventArg.FromObject(args[0]), EventArg.FromObject(args[1]), EventArg.FromObject(args[2]),
                        EventArg.FromObject(args[3]), EventArg.FromObject(args[4]), EventArg.FromObject(args[5]),
                        EventArg.FromObject(args[6]), EventArg.FromObject(args[7]), EventArg.FromObject(args[8]),
                        EventArg.FromObject(args[9]), EventArg.FromObject(args[10]), EventArg.FromObject(args[11]),
                        EventArg.FromObject(args[12]), EventArg.FromObject(args[13]), EventArg.FromObject(args[14]));
            }
        }
    }

    /// <summary>
    /// Lua 持有的事件订阅凭证，位于 XLua 层。取消后归还回调引用。
    /// <para>寿命：由 <see cref="LuaEvent.Subscribe"/> 创建并交给 Lua；线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public sealed class LuaEventSubscription : IDisposable
    {
        /// <summary>底层订阅凭证。</summary>
        private EventSubscription _subscription;

        /// <summary>Lua 回调适配器；取消后置为 null。</summary>
        private LuaEventListener _listener;

        /// <summary>创建订阅凭证。只由 <see cref="LuaEvent"/> 调用。</summary>
        /// <param name="subscription">已经注册成功的订阅凭证。</param>
        /// <param name="listener">回调适配器，本类型取得所有权。</param>
        internal LuaEventSubscription(EventSubscription subscription, LuaEventListener listener)
        {
            _subscription = subscription;
            _listener = listener;
        }

        /// <summary>订阅是否仍然有效。</summary>
        public bool IsActive
        {
            get { return _subscription.IsActive; }
        }

        /// <summary>取消订阅并归还 Lua 回调引用。重复调用是空操作。</summary>
        /// <returns>真正取消了一个活动订阅时返回 true。</returns>
        public bool Cancel()
        {
            bool cancelled = _subscription.IsValid && _subscription.Cancel();
            _subscription = EventSubscription.Invalid;

            LuaEventListener listener = _listener;
            _listener = null;
            if (listener != null)
            {
                listener.Dispose();
            }

            return cancelled;
        }

        /// <summary>与 <see cref="Cancel"/> 相同。</summary>
        public void Dispose()
        {
            Cancel();
        }
    }

    /// <summary>
    /// Lua 持有的延迟或条件事件凭证，位于 XLua 层。取消后归还条件回调引用。
    /// <para>寿命：由 <see cref="LuaEvent.Schedule"/> 或 <see cref="LuaEvent.When"/> 创建并交给 Lua。</para>
    /// <para>线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public sealed class LuaEventHandle : IDisposable
    {
        /// <summary>底层事件凭证。</summary>
        private EventHandle _handle;

        /// <summary>条件回调适配器；延迟事件为 null，条件事件取消后置为 null。</summary>
        private LuaEventCondition _condition;

        /// <summary>创建事件凭证。只由 <see cref="LuaEvent"/> 调用。</summary>
        /// <param name="handle">已经注册成功的事件凭证。</param>
        /// <param name="condition">条件适配器，可为 null。本类型取得它的所有权。</param>
        internal LuaEventHandle(EventHandle handle, LuaEventCondition condition)
        {
            _handle = handle;
            _condition = condition;
        }

        /// <summary>事件是否仍在等待。</summary>
        public bool IsPending
        {
            get { return _handle.IsValid && _handle.IsPending; }
        }

        /// <summary>取消延迟或条件事件并归还条件引用。重复调用是空操作。</summary>
        /// <returns>真正取消了一个等待中的事件时返回 true。</returns>
        public bool Cancel()
        {
            bool cancelled = _handle.IsValid && _handle.Cancel();
            _handle = EventHandle.Invalid;

            LuaEventCondition condition = _condition;
            _condition = null;
            if (condition != null)
            {
                condition.Dispose();
            }

            return cancelled;
        }

        /// <summary>与 <see cref="Cancel"/> 相同。</summary>
        public void Dispose()
        {
            Cancel();
        }
    }

    /// <summary>
    /// 事件订阅的 Lua 回调适配器，位于 XLua 层。实现 <see cref="IEventListener"/>。
    /// <para>
    /// 寿命：由 <see cref="LuaEvent.Subscribe"/> 创建，订阅取消时由包装释放 Lua 引用。
    /// 回调参数数组按个数预分配，派发时只写入元素，不再创建数组。
    /// </para>
    /// <para>线程：只在主拍回调，没有锁。</para>
    /// </summary>
    internal sealed class LuaEventListener : IEventListener, IDisposable
    {
        /// <summary>参数个数对应的预分配数组，下标 0 到 15；每个数组第 0 位是主题名。</summary>
        private readonly object[][] _buffers;

        /// <summary>主题名，作为回调的第一个参数。</summary>
        private readonly string _topicName;

        /// <summary>Lua 回调；释放后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。</summary>
        /// <param name="topicName">主题名，不得为 null。</param>
        /// <param name="handler">Lua 回调，不得为 null，本类型取得所有权。</param>
        public LuaEventListener(string topicName, LuaFunction handler)
        {
            _topicName = topicName;
            _handler = handler;
            _buffers = new object[16][];
            for (int count = 0; count < _buffers.Length; count++)
            {
                object[] buffer = new object[count + 1];
                buffer[0] = topicName;
                _buffers[count] = buffer;
            }
        }

        /// <summary>收到事件时在主拍调用 Lua 回调，参数依次为主题名和事件参数。</summary>
        /// <param name="topic">事件主题标签，本类型使用创建时保存的主题名。</param>
        /// <param name="data">事件参数，最多 15 个。</param>
        public void OnEvent(TagId topic, in EventData data)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return;
            }

            int count = data.Count;
            if (count < 0 || count >= _buffers.Length)
            {
                count = 0;
            }

            object[] buffer = _buffers[count];
            for (int i = 0; i < count; i++)
            {
                buffer[i + 1] = data[i].AsObject();
            }

            handler.Call(buffer);
        }

        /// <summary>释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>
    /// 条件事件的 Lua 条件适配器，位于 XLua 层。实现 <see cref="IEventCondition"/>。
    /// <para>
    /// 寿命：由 <see cref="LuaEvent.When"/> 创建，条件触发、取消或 owner 失效时由凭证释放 Lua 引用。
    /// 每拍求值会调用一次 Lua，返回数组是 xLua 边界分配，无法避免。
    /// </para>
    /// <para>线程：只在主拍求值，没有锁。</para>
    /// </summary>
    internal sealed class LuaEventCondition : IEventCondition, IDisposable
    {
        /// <summary>预分配的空参数数组。</summary>
        private static readonly object[] EmptyArgs = new object[0];

        /// <summary>Lua 条件回调；释放后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。</summary>
        /// <param name="handler">Lua 条件回调，不得为 null，本类型取得所有权。</param>
        public LuaEventCondition(LuaFunction handler)
        {
            _handler = handler;
        }

        /// <summary>在主拍调用一次 Lua 条件，读取第一个返回值是否为 true。</summary>
        /// <param name="topic">事件主题标签，本类型不使用。</param>
        /// <param name="data">条件满足时派发的参数，本类型不使用。</param>
        /// <returns>Lua 返回 true 时返回 true。</returns>
        public bool IsSatisfied(TagId topic, in EventData data)
        {
            if (!LuaBridge.IsAlive)
            {
                return false;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return false;
            }

            object[] result = handler.Call(EmptyArgs);
            return result.Length > 0 && result[0] is bool satisfied && satisfied;
        }

        /// <summary>释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }
}
