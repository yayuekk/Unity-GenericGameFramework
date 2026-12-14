using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 服务器发送 RPC 帧的端口，位于 Core.Net。<see cref="RpcServer"/> 只负责编码和状态机，
    /// 真正把字节写到 UDP/TCP 会话由服务器传输实现本接口。
    /// <para>
    /// 层：Core.Net 的端口接口。客户端用 <see cref="INetChannel.Send"/> 直接发送，不需要实现它；
    /// 服务器端由 <c>GameFramework.Server</c> 或自检程序实现。
    /// </para>
    /// <para>
    /// 线程：由 <see cref="RpcServer"/> 在服务器处理线程或主拍调用，一次一条；实现必须线程安全地使用自己的会话。
    /// </para>
    /// </summary>
    public interface IRpcFrameSender
    {
        /// <summary>
        /// 发送一整条 RPC 帧。实现如果要在返回后继续持有字节，必须自己复制；传入的切面会立即被归还池。
        /// </summary>
        /// <param name="frame">完整的 RPC 消息体，已经编码好；只在本次调用期间有效。</param>
        /// <returns>成功交给传输时返回 true；会话已关闭或队列满时返回 false。</returns>
        bool SendRpcFrame(ReadOnlySpan<byte> frame);
    }
}
