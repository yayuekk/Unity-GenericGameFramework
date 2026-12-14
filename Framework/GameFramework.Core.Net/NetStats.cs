namespace GameFramework.Net
{
    /// <summary>
    /// 网络分发器的诊断快照，位于 Core.Net。由 <see cref="NetDispatcher.CopyStats"/> 创建，
    /// 队列长度是并发下的估算值。
    /// <para>
    /// 寿命与分配：值类型，不分配。
    /// </para>
    /// </summary>
    public readonly struct NetStats
    {
        /// <summary>
        /// 创建快照。只由分发器调用。
        /// </summary>
        /// <param name="pendingMessages">尚未派发的消息数估算。</param>
        /// <param name="pendingEvents">尚未派发的通道事件数估算。</param>
        /// <param name="receivedMessages">已经进入消息队列的条数。</param>
        /// <param name="dispatchedMessages">已经回调处理器的条数。</param>
        /// <param name="droppedMessages">消息队列满而丢弃的条数。</param>
        /// <param name="unhandledMessages">没有注册处理器而被跳过的条数。</param>
        /// <param name="handlerFaults">处理器抛异常的条数。</param>
        /// <param name="registeredHandlers">当前注册的协议号数量。</param>
        /// <param name="postedChannelEvents">已经进入事件队列的条数。</param>
        /// <param name="dispatchedChannelEvents">已经回调监听器的事件数。</param>
        /// <param name="droppedChannelEvents">事件队列满而丢弃的条数。</param>
        /// <param name="listenerFaults">监听器抛异常的条数。</param>
        /// <param name="registeredListeners">当前注册的监听器数量。</param>
        public NetStats(
            int pendingMessages,
            int pendingEvents,
            long receivedMessages,
            long dispatchedMessages,
            long droppedMessages,
            long unhandledMessages,
            long handlerFaults,
            int registeredHandlers,
            long postedChannelEvents,
            long dispatchedChannelEvents,
            long droppedChannelEvents,
            long listenerFaults,
            int registeredListeners)
        {
            PendingMessages = pendingMessages;
            PendingEvents = pendingEvents;
            ReceivedMessages = receivedMessages;
            DispatchedMessages = dispatchedMessages;
            DroppedMessages = droppedMessages;
            UnhandledMessages = unhandledMessages;
            HandlerFaults = handlerFaults;
            RegisteredHandlers = registeredHandlers;
            PostedChannelEvents = postedChannelEvents;
            DispatchedChannelEvents = dispatchedChannelEvents;
            DroppedChannelEvents = droppedChannelEvents;
            ListenerFaults = listenerFaults;
            RegisteredListeners = registeredListeners;
        }

        /// <summary>尚未派发的消息数估算。</summary>
        public int PendingMessages { get; }

        /// <summary>尚未派发的通道事件数估算。</summary>
        public int PendingEvents { get; }

        /// <summary>已经进入消息队列的条数。</summary>
        public long ReceivedMessages { get; }

        /// <summary>已经回调处理器的条数。</summary>
        public long DispatchedMessages { get; }

        /// <summary>消息队列满而丢弃的条数。</summary>
        public long DroppedMessages { get; }

        /// <summary>没有注册处理器而被跳过的条数。</summary>
        public long UnhandledMessages { get; }

        /// <summary>处理器抛异常的条数。</summary>
        public long HandlerFaults { get; }

        /// <summary>当前注册的协议号数量。</summary>
        public int RegisteredHandlers { get; }

        /// <summary>已经进入事件队列的条数。</summary>
        public long PostedChannelEvents { get; }

        /// <summary>已经回调监听器的事件数。</summary>
        public long DispatchedChannelEvents { get; }

        /// <summary>事件队列满而丢弃的条数。</summary>
        public long DroppedChannelEvents { get; }

        /// <summary>监听器抛异常的条数。</summary>
        public long ListenerFaults { get; }

        /// <summary>当前注册的监听器数量。</summary>
        public int RegisteredListeners { get; }
    }
}
