using System;

namespace GameFramework.Net
{
    /// <summary>
    /// RPC 信封的标志位，位于 Core.Net。当前只有「这条请求/响应是本次流的最后一条」一个标志，
    /// 一元调用用它把「一条请求 + 结束请求流」合成一帧。
    /// <para>
    /// 寿命与分配：枚举，不分配。线格式只接受这里定义的位，未知位按协议错误拒绝。
    /// </para>
    /// </summary>
    [Flags]
    public enum RpcFlags : byte
    {
        /// <summary>没有标志。</summary>
        None = 0,

        /// <summary>这条 <see cref="RpcKind.Request"/> 是请求流的最后一条；服务器收到后不再等后续请求。</summary>
        EndStream = 1,
    }
}
