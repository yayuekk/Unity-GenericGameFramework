namespace GameFramework.Net
{
    /// <summary>
    /// 已编码待发送缓冲区包装，位于 Core.Net。发送路径从通道自己的空闲栈取一个，
    /// 编码好整帧后交给发送线程或 KCP 队列，发出后放回。
    /// <para>
    /// 寿命与分配：包装对象和缓冲都由通道池化复用，关闭时归还。
    /// </para>
    /// </summary>
    internal sealed class NetSendBuffer
    {
        /// <summary>字节缓冲，长度在通道内按需要增长后复用。</summary>
        internal byte[] Buffer = System.Array.Empty<byte>();

        /// <summary>本次有效帧长度，只有前这么多字节需要发送。</summary>
        internal int Length;
    }
}
