namespace GameFramework.Net
{
    /// <summary>
    /// 分发器内部使用的一条已解码消息，位于 Core.Net。持有从数组池借来的消息体，
    /// 派发完成后由 <see cref="NetDispatcher"/> 归还并放回对象池。
    /// <para>
    /// 寿命与分配：对象本身池化；消息体从 <see cref="System.Buffers.ArrayPool{T}.Shared"/> 借入，
    /// 派发完成后归还。不要把这个类型暴露给上层，上层只看 <see cref="NetMessageView"/>。
    /// </para>
    /// </summary>
    internal sealed class NetInboundMessage
    {
        /// <summary>收到消息的通道类型。</summary>
        internal NetChannelKind Channel;

        /// <summary>通道实例编号。</summary>
        internal int ConnectionId;

        /// <summary>协议号。</summary>
        internal ushort MessageId;

        /// <summary>消息体缓冲，从数组池借入；归还后置空。</summary>
        internal byte[]? Buffer;

        /// <summary>消息体有效字节数。</summary>
        internal int Length;
    }
}
