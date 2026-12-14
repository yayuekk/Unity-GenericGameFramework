namespace GameFramework.Net
{
    /// <summary>
    /// RPC 客户端或服务器的诊断快照，位于 Core.Net。值类型，构造后只读，不持有任何缓冲。
    /// <para>
    /// 寿命与分配：值类型，不分配；由 <c>CopyStats</c> 返回给上层诊断面板读取。
    /// </para>
    /// </summary>
    public readonly struct RpcStats
    {
        /// <summary>
        /// 创建诊断快照。
        /// </summary>
        /// <param name="sentFrames">已经成功交给通道发送的 RPC 帧数。</param>
        /// <param name="receivedFrames">已经解码并处理的 RPC 帧数。</param>
        /// <param name="malformedFrames">解码失败或字段非法的帧数。</param>
        /// <param name="droppedFrames">找不到对应调用、连接或方法而丢弃的帧数。</param>
        /// <param name="activeCalls">调用当下仍在进行的调用数。</param>
        /// <param name="completedCalls">已经成功或失败结束的调用数。</param>
        /// <param name="timedOutCalls">因为本地或服务器超时而结束的调用数。</param>
        public RpcStats(
            long sentFrames,
            long receivedFrames,
            long malformedFrames,
            long droppedFrames,
            int activeCalls,
            long completedCalls,
            long timedOutCalls)
        {
            SentFrames = sentFrames;
            ReceivedFrames = receivedFrames;
            MalformedFrames = malformedFrames;
            DroppedFrames = droppedFrames;
            ActiveCalls = activeCalls;
            CompletedCalls = completedCalls;
            TimedOutCalls = timedOutCalls;
        }

        /// <summary>已经成功交给通道发送的 RPC 帧数。</summary>
        public long SentFrames { get; }

        /// <summary>已经解码并处理的 RPC 帧数。</summary>
        public long ReceivedFrames { get; }

        /// <summary>解码失败或字段非法的帧数。</summary>
        public long MalformedFrames { get; }

        /// <summary>找不到对应调用、连接或方法而丢弃的帧数。</summary>
        public long DroppedFrames { get; }

        /// <summary>调用当下仍在进行的调用数。</summary>
        public int ActiveCalls { get; }

        /// <summary>已经成功或失败结束的调用数。</summary>
        public long CompletedCalls { get; }

        /// <summary>因为本地或服务器超时而结束的调用数。</summary>
        public long TimedOutCalls { get; }
    }
}
