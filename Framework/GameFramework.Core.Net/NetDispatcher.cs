using System;
using System.Buffers;
using System.Collections.Generic;
using System.Threading;
using GameFramework.Logging;
using GameFramework.Threading;

namespace GameFramework.Net
{
    /// <summary>
    /// 网络消息与通道事件的公共分发器，位于 Core.Net。IO 线程和解析工作线程把解码好的消息、
    /// 连接事件投进来，主拍调用 <see cref="Drain"/> 时按协议号回调处理器、按监听器回调事件。
    /// <para>
    /// 层：TCP、KCP、HTTP 三个通道共用这一份队列和注册表；通道只负责自己的传输和帧解析，
    /// 协议号路由、队列上限、丢弃计数、异常隔离都在这里完成。
    /// </para>
    /// <para>
    /// 寿命与分配：队列、处理器字典、监听器数组和消息对象池在构造时一次分配，属于启动期长生命。
    /// 已解码消息体从 <see cref="ArrayPool{T}.Shared"/> 借入，派发后归还；消息对象本身池化。
    /// <see cref="TryPostMessage"/> 在池已热时不分配；<see cref="Drain"/> 正常路径零分配。
    /// 连接事件走冷路径，每次创建一个事件对象。
    /// </para>
    /// <para>
    /// 线程：<see cref="TryPostMessage"/>、<see cref="PostChannelEvent"/> 任意线程可调用；
    /// 注册、注销、<see cref="Drain"/>、<see cref="Clear"/>、<see cref="CopyStats"/> 只在主拍调用。
    /// </para>
    /// </summary>
    public sealed class NetDispatcher : IDisposable
    {
        /// <summary>待派发的已解码消息队列，多生产者、单消费者。</summary>
        private readonly BoundedQueue<NetInboundMessage> _messages;

        /// <summary>待派发的通道事件队列，多生产者、单消费者。</summary>
        private readonly BoundedQueue<NetChannelEvent> _events;

        /// <summary>协议号到处理器的注册表，容量在构造时确定，只在主拍读写。</summary>
        private readonly Dictionary<ushort, INetMessageHandler> _handlers;

        /// <summary>协议号处理器注册表上限，构造时确定。</summary>
        private readonly int _handlerCapacity;

        /// <summary>监听器数组，取消时置 null 留空洞，主拍照常整理。</summary>
        private readonly INetChannelListener?[] _listeners;

        /// <summary>消息对象空闲队列，解析线程和主拍都会取还，容量与消息队列一致。</summary>
        private readonly BoundedQueue<NetInboundMessage> _messagePool;

        /// <summary>有效监听器数量，不含空洞。</summary>
        private int _listenerCount;

        /// <summary>1 表示正在 <see cref="Drain"/> 中，此时不整理监听器数组。</summary>
        private int _draining;

        /// <summary>1 表示已经释放，不再接受新的投递。</summary>
        private int _closed;

        /// <summary>已经进入消息队列的条数。</summary>
        private long _receivedMessages;

        /// <summary>已经回调处理器的条数。</summary>
        private long _dispatchedMessages;

        /// <summary>消息队列满而丢弃的条数。</summary>
        private long _droppedMessages;

        /// <summary>没有注册处理器而被跳过的条数。</summary>
        private long _unhandledMessages;

        /// <summary>处理器抛异常的条数。</summary>
        private long _handlerFaults;

        /// <summary>已经进入事件队列的条数。</summary>
        private long _postedEvents;

        /// <summary>已经回调监听器的事件数。</summary>
        private long _dispatchedEvents;

        /// <summary>事件队列满而丢弃的条数。</summary>
        private long _droppedEvents;

        /// <summary>监听器抛异常的条数。</summary>
        private long _listenerFaults;

        /// <summary>
        /// 创建分发器并一次分配队列、注册表和监听器数组。构造属于启动期分配。
        /// </summary>
        /// <param name="messageCapacity">消息队列上限，必须大于 0；实际容量向上取整到 2 的幂。</param>
        /// <param name="eventCapacity">事件队列上限，必须大于 0；实际容量向上取整到 2 的幂。</param>
        /// <param name="handlerCapacity">可注册的不同协议号数量上限，必须大于 0。</param>
        /// <param name="listenerCapacity">可同时注册的通道监听器数量上限，必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0。</exception>
        public NetDispatcher(
            int messageCapacity = 1024,
            int eventCapacity = 64,
            int handlerCapacity = 128,
            int listenerCapacity = 8)
        {
            if (messageCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(messageCapacity), "消息队列容量必须大于 0。");
            }

            if (eventCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(eventCapacity), "事件队列容量必须大于 0。");
            }

            if (handlerCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(handlerCapacity), "处理器容量必须大于 0。");
            }

            if (listenerCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(listenerCapacity), "监听器容量必须大于 0。");
            }

            _messages = new BoundedQueue<NetInboundMessage>(messageCapacity);
            _events = new BoundedQueue<NetChannelEvent>(eventCapacity);
            _handlers = new Dictionary<ushort, INetMessageHandler>(handlerCapacity);
            _handlerCapacity = handlerCapacity;
            _listeners = new INetChannelListener[listenerCapacity];
            _messagePool = new BoundedQueue<NetInboundMessage>(messageCapacity);
        }

        /// <summary>消息队列上限，构造时确定。</summary>
        public int MessageCapacity
        {
            get { return _messages.Capacity; }
        }

        /// <summary>事件队列上限，构造时确定。</summary>
        public int EventCapacity
        {
            get { return _events.Capacity; }
        }

        /// <summary>监听器容量，构造时确定。</summary>
        public int ListenerCapacity
        {
            get { return _listeners.Length; }
        }

        /// <summary>当前注册的协议号数量，只在主拍读取。</summary>
        public int HandlerCount
        {
            get { return _handlers.Count; }
        }

        /// <summary>当前注册的监听器数量，只在主拍读取。</summary>
        public int ListenerCount
        {
            get { return _listenerCount; }
        }

        /// <summary>是否已经释放，释放后投递返回 false。</summary>
        public bool IsDisposed
        {
            get { return Volatile.Read(ref _closed) != 0; }
        }

        /// <summary>
        /// 注册一个协议号处理器。冷路径，不分配；已存在同一协议号、协议号为 0 或容量满时返回 false。
        /// 只在主拍调用。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="handler">处理器，不得为 null。分发器不持有所有权，注销后由调用方释放。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        public bool RegisterHandler(ushort messageId, INetMessageHandler handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            if (messageId == NetProtocol.InvalidMessageId || _handlers.Count >= _handlerCapacity)
            {
                return false;
            }

            if (_handlers.ContainsKey(messageId))
            {
                return false;
            }

            _handlers.Add(messageId, handler);
            return true;
        }

        /// <summary>
        /// 注销一个协议号处理器。冷路径，不分配。只在主拍调用。
        /// </summary>
        /// <param name="messageId">协议号。</param>
        /// <returns>找到并删除时返回 true。</returns>
        public bool UnregisterHandler(ushort messageId)
        {
            return _handlers.Remove(messageId);
        }

        /// <summary>
        /// 注册一个通道生命周期监听器。冷路径，不分配；重复注册或容量满返回 false。
        /// 只在主拍调用。
        /// </summary>
        /// <param name="listener">监听器，不得为 null。分发器不持有所有权，注销后由调用方释放。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        public bool RegisterListener(INetChannelListener listener)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            for (int i = 0; i < _listeners.Length; i++)
            {
                if (ReferenceEquals(_listeners[i], listener))
                {
                    return false;
                }
            }

            for (int i = 0; i < _listeners.Length; i++)
            {
                if (_listeners[i] != null)
                {
                    continue;
                }

                _listeners[i] = listener;
                _listenerCount++;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 注销一个通道生命周期监听器。冷路径，不分配。只在主拍调用；正在派发时留空洞，本拍结束后整理。
        /// </summary>
        /// <param name="listener">监听器，不得为 null。</param>
        /// <returns>找到并注销时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="listener"/> 为 null。</exception>
        public bool UnregisterListener(INetChannelListener listener)
        {
            if (listener == null)
            {
                throw new ArgumentNullException(nameof(listener));
            }

            for (int i = 0; i < _listeners.Length; i++)
            {
                if (!ReferenceEquals(_listeners[i], listener))
                {
                    continue;
                }

                _listeners[i] = null;
                _listenerCount--;
                if (Volatile.Read(ref _draining) == 0)
                {
                    CompactListeners();
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// 投递一条已经解码的消息。任意线程可调用，不阻塞、池已热时不分配。
        /// 队列满或分发器已释放返回 false，并计入丢弃数；消息体在返回前已经复制。
        /// </summary>
        /// <param name="channel">收到消息的通道类型。</param>
        /// <param name="connectionId">通道实例编号。</param>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>成功进入队列返回 true。</returns>
        public bool TryPostMessage(NetChannelKind channel, int connectionId, ushort messageId, ReadOnlySpan<byte> body)
        {
            if (messageId == NetProtocol.InvalidMessageId || Volatile.Read(ref _closed) != 0)
            {
                return false;
            }

            int length = body.Length;
            NetInboundMessage message = RentMessage();
            byte[] buffer = ArrayPool<byte>.Shared.Rent(length <= 0 ? 1 : length);
            if (length > 0)
            {
                body.CopyTo(buffer);
            }

            message.Channel = channel;
            message.ConnectionId = connectionId;
            message.MessageId = messageId;
            message.Buffer = buffer;
            message.Length = length;

            if (!_messages.TryEnqueue(message))
            {
                Interlocked.Increment(ref _droppedMessages);
                ReturnMessage(message);
                return false;
            }

            Interlocked.Increment(ref _receivedMessages);
            return true;
        }

        /// <summary>
        /// 投递一条通道事件。任意线程可调用，不阻塞；事件队列满或已释放返回 false。
        /// 连接、断开和错误属于冷路径，这里会创建一个事件对象。
        /// </summary>
        /// <param name="kind">事件类型。</param>
        /// <param name="channel">通道类型。</param>
        /// <param name="connectionId">通道实例编号。</param>
        /// <param name="error">错误对象，可为 null。分发器只保存引用。</param>
        /// <param name="detail">补充说明，可为 null。分发器只保存引用。</param>
        /// <returns>成功进入队列返回 true。</returns>
        public bool PostChannelEvent(
            NetChannelEventKind kind,
            NetChannelKind channel,
            int connectionId,
            Exception? error = null,
            string? detail = null)
        {
            if (Volatile.Read(ref _closed) != 0)
            {
                return false;
            }

            NetChannelEvent channelEvent = new NetChannelEvent(kind, channel, connectionId, error, detail);
            if (!_events.TryEnqueue(channelEvent))
            {
                Interlocked.Increment(ref _droppedEvents);
                return false;
            }

            Interlocked.Increment(ref _postedEvents);
            return true;
        }

        /// <summary>
        /// 在主拍排空队列：先回调通道事件监听器，再按协议号派发消息。
        /// 每条消息和每个监听器单独捕获异常，一条失败不影响后面的条目。热路径，正常情况零分配。
        /// </summary>
        /// <param name="maxMessages">本次最多派发多少条消息，必须大于等于 0；用于限制单拍开销。</param>
        /// <param name="maxEvents">本次最多派发多少条事件，必须大于等于 0。</param>
        /// <returns>本次处理的消息和事件总数。</returns>
        /// <exception cref="ArgumentOutOfRangeException">任一上限为负数。</exception>
        public int Drain(int maxMessages = int.MaxValue, int maxEvents = int.MaxValue)
        {
            if (maxMessages < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxMessages), "消息派发上限不能为负数。");
            }

            if (maxEvents < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxEvents), "事件派发上限不能为负数。");
            }

            Interlocked.Increment(ref _draining);
            int total = 0;
            try
            {
                int events = 0;
                while (events < maxEvents && _events.TryDequeue(out NetChannelEvent? channelEvent))
                {
                    events++;
                    total++;
                    DispatchEvent(channelEvent!);
                }

                int messages = 0;
                while (messages < maxMessages && _messages.TryDequeue(out NetInboundMessage? message))
                {
                    messages++;
                    total++;
                    DispatchMessage(message!);
                }
            }
            finally
            {
                Interlocked.Decrement(ref _draining);
                if (_listenerCount != AliveListenerCount())
                {
                    CompactListeners();
                }
            }

            return total;
        }

        /// <summary>
        /// 清空两个队列并归还消息缓冲，同时清掉处理器和监听器注册。只在主拍、所有通道关闭之后调用。
        /// 排队中的消息不会派发。返回被清理的条目数量。
        /// </summary>
        /// <returns>被清理的消息和事件总数。</returns>
        public int Clear()
        {
            int removed = 0;
            while (_messages.TryDequeue(out NetInboundMessage? message))
            {
                removed++;
                ReturnMessage(message!);
            }

            while (_events.TryDequeue(out _))
            {
                removed++;
            }

            _handlers.Clear();
            for (int i = 0; i < _listeners.Length; i++)
            {
                _listeners[i] = null;
            }

            _listenerCount = 0;
            return removed;
        }

        /// <summary>
        /// 拷贝一份诊断快照。主拍调用。队列长度是并发下的估算值。
        /// </summary>
        /// <returns>调用当下的计数。</returns>
        public NetStats CopyStats()
        {
            return new NetStats(
                _messages.ApproximateCount,
                _events.ApproximateCount,
                Interlocked.Read(ref _receivedMessages),
                Interlocked.Read(ref _dispatchedMessages),
                Interlocked.Read(ref _droppedMessages),
                Interlocked.Read(ref _unhandledMessages),
                Interlocked.Read(ref _handlerFaults),
                _handlers.Count,
                Interlocked.Read(ref _postedEvents),
                Interlocked.Read(ref _dispatchedEvents),
                Interlocked.Read(ref _droppedEvents),
                Interlocked.Read(ref _listenerFaults),
                _listenerCount);
        }

        /// <summary>
        /// 释放分发器：标记关闭、清空队列并归还缓冲。重复调用是空操作。
        /// 调用前要先关闭所有通道并停止解析线程，否则关闭后投递的消息会被直接丢弃。
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0)
            {
                return;
            }

            Clear();
        }

        /// <summary>
        /// 派发一条消息。没有处理器时只计数；处理器抛异常时计数并写 Error 日志，消息体仍然归还。
        /// </summary>
        /// <param name="message">已解码消息，不得为 null。执行完归还给池。</param>
        private void DispatchMessage(NetInboundMessage message)
        {
            try
            {
                if (_handlers.TryGetValue(message.MessageId, out INetMessageHandler? handler))
                {
                    byte[] buffer = message.Buffer!;
                    NetMessageView view = new NetMessageView(
                        message.Channel,
                        message.ConnectionId,
                        message.MessageId,
                        buffer,
                        0,
                        message.Length);
                    try
                    {
                        handler.OnNetMessage(in view);
                    }
                    catch (Exception exception)
                    {
                        Interlocked.Increment(ref _handlerFaults);
                        this.Error(exception);
                    }
                }
                else
                {
                    Interlocked.Increment(ref _unhandledMessages);
                }

                Interlocked.Increment(ref _dispatchedMessages);
            }
            finally
            {
                ReturnMessage(message);
            }
        }

        /// <summary>
        /// 派发一条通道事件。监听器抛异常时计数并写 Error 日志，后面的监听器继续收到。
        /// </summary>
        /// <param name="channelEvent">事件对象，不得为 null。派发后不再使用。</param>
        private void DispatchEvent(NetChannelEvent channelEvent)
        {
            for (int i = 0; i < _listeners.Length; i++)
            {
                INetChannelListener? listener = _listeners[i];
                if (listener == null)
                {
                    continue;
                }

                try
                {
                    listener.OnChannelEvent(in channelEvent);
                }
                catch (Exception exception)
                {
                    Interlocked.Increment(ref _listenerFaults);
                    this.Error(exception);
                }
            }

            Interlocked.Increment(ref _dispatchedEvents);
        }

        /// <summary>从空闲队列取一个消息对象；队列空时创建一个，只在池首次填充时分配。</summary>
        /// <returns>可填充的消息对象。</returns>
        private NetInboundMessage RentMessage()
        {
            if (_messagePool.TryDequeue(out NetInboundMessage? message))
            {
                return message!;
            }

            return new NetInboundMessage();
        }

        /// <summary>
        /// 把消息体归还数组池，再把消息对象放回空闲队列。队列已满时丢弃包装对象，
        /// 此时数组已经归还，不会泄漏；正常负载下队列不会满。
        /// </summary>
        /// <param name="message">要归还的消息，不得为 null。</param>
        private void ReturnMessage(NetInboundMessage message)
        {
            byte[]? buffer = message.Buffer;
            message.Buffer = null;
            message.Length = 0;
            message.MessageId = 0;
            if (buffer != null)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            _messagePool.TryEnqueue(message);
        }

        /// <summary>统计监听器数组里真实存在的监听器数量，只用于判断是否需要整理。</summary>
        /// <returns>非 null 的监听器数量。</returns>
        private int AliveListenerCount()
        {
            int alive = 0;
            for (int i = 0; i < _listeners.Length; i++)
            {
                if (_listeners[i] != null)
                {
                    alive++;
                }
            }

            return alive;
        }

        /// <summary>去掉取消留下的空洞，保持剩余监听器的注册顺序。只在没有派发时调用。</summary>
        private void CompactListeners()
        {
            int write = 0;
            for (int read = 0; read < _listeners.Length; read++)
            {
                INetChannelListener? listener = _listeners[read];
                if (listener == null)
                {
                    continue;
                }

                if (write != read)
                {
                    _listeners[write] = listener;
                }

                write++;
            }

            for (int i = write; i < _listeners.Length; i++)
            {
                _listeners[i] = null;
            }

            _listenerCount = write;
        }
    }
}
