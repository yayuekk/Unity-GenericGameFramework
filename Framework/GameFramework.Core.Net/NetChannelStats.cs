namespace GameFramework.Net
{
    /// <summary>
    /// 单个通道的收发诊断快照，位于 Core.Net。由 <see cref="INetChannel.CopyStats"/> 创建。
    /// <para>
    /// 寿命与分配：值类型，不分配。
    /// </para>
    /// </summary>
    public readonly struct NetChannelStats
    {
        /// <summary>
        /// 创建快照。只由通道调用。
        /// </summary>
        /// <param name="kind">通道类型。</param>
        /// <param name="state">调用当下的状态。</param>
        /// <param name="connectionId">通道实例编号。</param>
        /// <param name="receivedBytes">已经收到的字节数。</param>
        /// <param name="sentBytes">已经发出的字节数。</param>
        /// <param name="receivedFrames">已经解码并进入分发队列的帧数。</param>
        /// <param name="sentFrames">已经编码并交给传输的帧数。</param>
        /// <param name="decodeErrors">协议错误次数。</param>
        /// <param name="checksumErrors">校验和不匹配次数。</param>
        /// <param name="droppedMessages">因为接收队列或分发队列满而丢弃的消息数。</param>
        /// <param name="pendingReceiveBuffers">尚未解析的原始接收缓冲区数量估算。</param>
        /// <param name="pendingSendBuffers">尚未发出的发送缓冲区数量估算。</param>
        /// <param name="sentCompressedFrames">已经发出、帧体压缩过的帧数。</param>
        /// <param name="receivedCompressedFrames">已经收到并解压的帧数。</param>
        /// <param name="sentBatchedMessages">已经通过批量帧发出的消息条数。</param>
        /// <param name="receivedBatchedMessages">已经从批量帧里展开出的消息条数。</param>
        public NetChannelStats(
            NetChannelKind kind,
            NetChannelState state,
            int connectionId,
            long receivedBytes,
            long sentBytes,
            long receivedFrames,
            long sentFrames,
            long decodeErrors,
            long checksumErrors,
            long droppedMessages,
            int pendingReceiveBuffers,
            int pendingSendBuffers,
            long sentCompressedFrames,
            long receivedCompressedFrames,
            long sentBatchedMessages,
            long receivedBatchedMessages)
        {
            Kind = kind;
            State = state;
            ConnectionId = connectionId;
            ReceivedBytes = receivedBytes;
            SentBytes = sentBytes;
            ReceivedFrames = receivedFrames;
            SentFrames = sentFrames;
            DecodeErrors = decodeErrors;
            ChecksumErrors = checksumErrors;
            DroppedMessages = droppedMessages;
            PendingReceiveBuffers = pendingReceiveBuffers;
            PendingSendBuffers = pendingSendBuffers;
            SentCompressedFrames = sentCompressedFrames;
            ReceivedCompressedFrames = receivedCompressedFrames;
            SentBatchedMessages = sentBatchedMessages;
            ReceivedBatchedMessages = receivedBatchedMessages;
        }

        /// <summary>通道类型。</summary>
        public NetChannelKind Kind { get; }

        /// <summary>调用当下的状态。</summary>
        public NetChannelState State { get; }

        /// <summary>通道实例编号。</summary>
        public int ConnectionId { get; }

        /// <summary>已经收到的字节数。</summary>
        public long ReceivedBytes { get; }

        /// <summary>已经发出的字节数。</summary>
        public long SentBytes { get; }

        /// <summary>已经解码并进入分发队列的帧数。</summary>
        public long ReceivedFrames { get; }

        /// <summary>已经编码并交给传输的帧数。</summary>
        public long SentFrames { get; }

        /// <summary>协议错误次数。</summary>
        public long DecodeErrors { get; }

        /// <summary>校验和不匹配次数。</summary>
        public long ChecksumErrors { get; }

        /// <summary>因为接收队列或分发队列满而丢弃的消息数。</summary>
        public long DroppedMessages { get; }

        /// <summary>尚未解析的原始接收缓冲区数量估算。</summary>
        public int PendingReceiveBuffers { get; }

        /// <summary>尚未发出的发送缓冲区数量估算。</summary>
        public int PendingSendBuffers { get; }

        /// <summary>已经发出、帧体压缩过的帧数。</summary>
        public long SentCompressedFrames { get; }

        /// <summary>已经收到并成功解压的帧数。</summary>
        public long ReceivedCompressedFrames { get; }

        /// <summary>已经通过批量帧发出的消息条数。批量帧本身计入 <see cref="SentFrames"/>。</summary>
        public long SentBatchedMessages { get; }

        /// <summary>已经从批量帧里展开出的消息条数，同样计入 <see cref="ReceivedFrames"/>。</summary>
        public long ReceivedBatchedMessages { get; }
    }
}
