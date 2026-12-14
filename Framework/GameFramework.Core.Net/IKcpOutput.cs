namespace GameFramework.Net
{
    /// <summary>
    /// KCP 输出端口，位于 Core.Net。协议核心把要发送的 UDP 数据报交给实现，
    /// 实现负责写到 UDP Socket。KCP 核心不直接持有 Socket，方便服务器复用同一份协议。
    /// <para>
    /// 线程：在调用 <see cref="KcpCore.Update"/> 或 <see cref="KcpCore.Send"/> 的线程上同步回调。
    /// 实现不得在本回调里再次进入同一个 <see cref="KcpCore"/>。
    /// </para>
    /// <para>
    /// 分配：缓冲区由 KCP 核心持有，只在回调期间有效；实现需要保留时必须自己拷贝。
    /// </para>
    /// </summary>
    public interface IKcpOutput
    {
        /// <summary>
        /// 输出一个 UDP 数据报，可能包含多个 KCP 段。
        /// </summary>
        /// <param name="buffer">数据报缓冲，不得为 null。只在本次回调期间有效。</param>
        /// <param name="offset">数据报起始下标。</param>
        /// <param name="length">数据报字节数，必须大于 0。</param>
        void OnKcpOutput(byte[] buffer, int offset, int length);
    }
}
