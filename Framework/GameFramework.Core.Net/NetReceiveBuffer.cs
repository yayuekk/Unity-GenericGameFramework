namespace GameFramework.Net
{
    /// <summary>
    /// 原始接收缓冲区包装，位于 Core.Net。IO 线程把收到的字节放进它并入队，
    /// 解析线程消费完把包装放回通道自己的空闲栈。
    /// <para>
    /// 寿命与分配：包装对象由通道池化；缓冲在通道生命周期内复用，通道释放时归还。
    /// </para>
    /// </summary>
    internal sealed class NetReceiveBuffer
    {
        /// <summary>字节缓冲，长度在通道内按需要增长后复用。</summary>
        internal byte[] Buffer = System.Array.Empty<byte>();

        /// <summary>本次有效字节数，只有前这么多字节属于这次接收。</summary>
        internal int Length;
    }
}
