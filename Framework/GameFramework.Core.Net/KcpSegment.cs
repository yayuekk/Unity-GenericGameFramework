namespace GameFramework.Net
{
    /// <summary>
    /// KCP 协议段，位于 Core.Net。字段与 24 字节 KCP 头一一对应，并额外保存重传和
    /// 快速重传计数。段对象由 <see cref="KcpCore"/> 池化，数据缓冲从数组池借入。
    /// <para>
    /// 寿命与分配：对象在 KCP 会话内复用；数据缓冲在放入重传队列时借入，确认或释放时归还。
    /// </para>
    /// </summary>
    internal sealed class KcpSegment
    {
        /// <summary>会话编号。</summary>
        internal uint Conv;

        /// <summary>命令字：PUSH、ACK、WASK、WINS。</summary>
        internal byte Cmd;

        /// <summary>分片序号，0 表示完整消息的最后一片。</summary>
        internal byte Frg;

        /// <summary>接收窗口剩余数量。</summary>
        internal ushort Wnd;

        /// <summary>发送时刻，毫秒。</summary>
        internal uint Ts;

        /// <summary>序列号。</summary>
        internal uint Sn;

        /// <summary>对端已经确认到的最小未确认序列号。</summary>
        internal uint Una;

        /// <summary>下一次重传时刻，毫秒。</summary>
        internal uint ResendTs;

        /// <summary>当前重传超时，毫秒。</summary>
        internal int Rto;

        /// <summary>被后续 ACK 跳过的次数，用于快速重传。</summary>
        internal int FastAck;

        /// <summary>已经发送次数。</summary>
        internal int Xmit;

        /// <summary>消息体字节数。</summary>
        internal int Len;

        /// <summary>消息体缓冲，从数组池借入；没有消息体时为 null。</summary>
        internal byte[]? Data;

        /// <summary>链表前驱。</summary>
        internal KcpSegment? Prev;

        /// <summary>链表后继。</summary>
        internal KcpSegment? Next;

        /// <summary>清空本次使用的全部状态，供池复用时调用。</summary>
        internal void Reset()
        {
            Conv = 0;
            Cmd = 0;
            Frg = 0;
            Wnd = 0;
            Ts = 0;
            Sn = 0;
            Una = 0;
            ResendTs = 0;
            Rto = 0;
            FastAck = 0;
            Xmit = 0;
            Len = 0;
            Data = null;
            Prev = null;
            Next = null;
        }
    }
}
