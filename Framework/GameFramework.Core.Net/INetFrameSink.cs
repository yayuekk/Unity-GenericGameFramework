using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 完整帧的接收方，位于 Core.Net。由 <see cref="NetFrameDecoder"/> 在解出一个头合法、
    /// 校验和匹配的帧后调用；粘包、半包和校验都在解码器内部处理。
    /// <para>
    /// 线程：在调用 <see cref="NetFrameDecoder.Feed"/> 的线程上同步回调。
    /// </para>
    /// <para>
    /// 分配：实现通常把消息体复制进池化消息再入队，不在回调里保留传入的 span。
    /// </para>
    /// </summary>
    public interface INetFrameSink
    {
        /// <summary>
        /// 收到一个完整帧。抛出的异常由解码器原样上抛。
        /// </summary>
        /// <param name="messageId">协议号，已经排除 0。</param>
        /// <param name="body">消息体，只在本次回调期间有效，不得保存。</param>
        void OnFrame(ushort messageId, ReadOnlySpan<byte> body);
    }
}
