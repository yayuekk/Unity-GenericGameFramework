using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 一条已经解码完成、正在派发的网络消息，位于 Core.Net。消息体指向分发器借出的缓冲，
    /// 只在本轮回调期间有效；需要跨回调保存时必须自己拷贝。
    /// <para>
    /// 层：分发器把视图交给 <see cref="INetMessageHandler"/>，上层只依赖协议号和消息体，
    /// 不需要知道 TCP 粘包、KCP 分片或 HTTP 请求。
    /// </para>
    /// <para>
    /// 寿命与分配：值类型，不分配；内部缓冲由 <see cref="NetDispatcher"/> 从池里借出并在回调后归还。
    /// </para>
    /// </summary>
    public readonly struct NetMessageView
    {
        /// <summary>消息体缓冲。由分发器持有，回调结束后归还，视图本身不释放。</summary>
        private readonly byte[] _buffer;

        /// <summary>消息体在 <see cref="_buffer"/> 中的起始下标。</summary>
        private readonly int _offset;

        /// <summary>消息体字节数。</summary>
        private readonly int _length;

        /// <summary>
        /// 创建消息视图。只由 <see cref="NetDispatcher"/> 在派发时调用。
        /// </summary>
        /// <param name="channel">收到消息的通道类型。</param>
        /// <param name="connectionId">通道实例编号，由组合根分配。</param>
        /// <param name="messageId">协议号。</param>
        /// <param name="buffer">消息体缓冲，不得为 null。调用方保留所有权。</param>
        /// <param name="offset">消息体起始下标。</param>
        /// <param name="length">消息体字节数。</param>
        internal NetMessageView(NetChannelKind channel, int connectionId, ushort messageId, byte[] buffer, int offset, int length)
        {
            Channel = channel;
            ConnectionId = connectionId;
            MessageId = messageId;
            _buffer = buffer;
            _offset = offset;
            _length = length;
        }

        /// <summary>收到消息的通道类型。</summary>
        public NetChannelKind Channel { get; }

        /// <summary>通道实例编号，同一个进程内不重复；连接断开后编号不会复用。</summary>
        public int ConnectionId { get; }

        /// <summary>协议号，上层按它注册处理器。</summary>
        public ushort MessageId { get; }

        /// <summary>
        /// 消息体。默认是 Protobuf 字节，但框架不引用任何 Protobuf 库，上层自己解码。
        /// 只在回调期间有效，需要保存时调用 <c>ToArray()</c>。
        /// </summary>
        public ReadOnlySpan<byte> Body
        {
            get { return new ReadOnlySpan<byte>(_buffer, _offset, _length); }
        }

        /// <summary>协议号和消息体是否有效。默认视图返回 false。</summary>
        public bool IsValid
        {
            get { return _buffer != null && MessageId != NetProtocol.InvalidMessageId; }
        }
    }
}
