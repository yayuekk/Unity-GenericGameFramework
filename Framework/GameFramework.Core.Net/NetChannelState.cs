namespace GameFramework.Net
{
    /// <summary>
    /// 通道生命周期状态，位于 Core.Net。由通道自己在 IO 线程上推进，读取方只看快照。
    /// <para>
    /// 寿命与分配：值类型枚举，不分配。
    /// </para>
    /// </summary>
    public enum NetChannelState : byte
    {
        /// <summary>已创建，还没有开始连接。</summary>
        Created = 0,

        /// <summary>正在连接或握手。</summary>
        Connecting = 1,

        /// <summary>已连接，可以收发消息。</summary>
        Connected = 2,

        /// <summary>正在关闭，接收和发送线程准备退出。</summary>
        Closing = 3,

        /// <summary>已关闭，此后收发返回 false。</summary>
        Closed = 4,

        /// <summary>协议错误或 IO 错误导致不可继续使用，等待关闭。</summary>
        Faulted = 5,
    }
}
