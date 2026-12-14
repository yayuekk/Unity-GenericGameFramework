using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 已连接的客户端网络通道，位于 Core.Net。TCP、KCP、HTTP 三个实现都提供
    /// 「按协议号发消息、按协议号收消息」这一层，上层不直接接触 Socket、粘包或 KCP 分片。
    /// <para>
    /// 线程：<see cref="Send"/> 和 <see cref="Close"/> 任意线程可调用；<see cref="State"/> 和诊断计数只读。
    /// 收到的消息由 <see cref="NetDispatcher"/> 在主拍回调，不在 IO 线程回调业务。
    /// </para>
    /// <para>
    /// 寿命与分配：由 Runtime 的 <c>NetModule</c> 或调用方创建并持有。连接、握手和线程启动属于冷路径；
    /// 成功连接后 <see cref="Send"/> 从池里取缓冲，正常路径不分配。关闭后必须调用 <see cref="IDisposable.Dispose"/>
    /// 释放缓冲和线程资源，Runtime 关闭时统一处理。
    /// </para>
    /// </summary>
    public interface INetChannel : IDisposable
    {
        /// <summary>通道类型。</summary>
        NetChannelKind Kind { get; }

        /// <summary>当前状态快照，由通道自己在 IO 线程上推进。</summary>
        NetChannelState State { get; }

        /// <summary>通道实例编号，同一个进程内不重复。</summary>
        int ConnectionId { get; }

        /// <summary>
        /// 按协议号发送一条消息。消息体会被立即编码并复制进发送缓冲，调用返回后调用方可以释放自己的缓冲。
        /// 未连接、发送队列满、协议号为 0 或消息体超过通道上限时返回 false，不抛异常。
        /// </summary>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>成功进入发送队列返回 true。</returns>
        bool Send(ushort messageId, ReadOnlySpan<byte> body);

        /// <summary>
        /// 把当前攒在批量缓冲里的消息立即编码成一个帧放进发送队列。没有开启批量或缓冲为空时是空操作。
        /// 关闭批量时上层不需要调用；开启后 <c>NetModule</c> 每拍会自动刷出，只有必须立刻发出时才自己调。
        /// 任意线程可调用，不阻塞。
        /// </summary>
        void Flush();

        /// <summary>
        /// 请求关闭通道。重复调用是空操作。关闭过程中仍在队列里的消息可能不会被发出。
        /// </summary>
        void Close();

        /// <summary>拷贝一份通道诊断快照。任意线程可调用，不分配。</summary>
        /// <returns>调用当下的计数。</returns>
        NetChannelStats CopyStats();
    }
}
