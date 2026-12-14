using System;

namespace GameFramework.Net
{
    /// <summary>
    /// RPC 客户端配置，位于 Core.Net。创建 <see cref="RpcClient"/> 时校验一次，之后不再变化。
    /// <para>
    /// 寿命与分配：属于冷路径配置对象，由调用方创建并持有；客户端只读，不释放。
    /// </para>
    /// </summary>
    public sealed class RpcClientOptions
    {
        /// <summary>同时存在的调用上限，必须大于 0，默认 64。构造客户端时按这个容量一次分配槽位。</summary>
        public int CallCapacity { get; set; } = RpcProtocol.DefaultClientCallCapacity;

        /// <summary>
        /// 调用默认超时秒数，必须大于等于 0；0 表示不在本地计时，默认 0。
        /// 单个调用可以用 <see cref="RpcCallOptions"/> 覆盖。
        /// </summary>
        public double DefaultTimeoutSeconds { get; set; } = RpcProtocol.DefaultTimeoutSeconds;
    }
}
