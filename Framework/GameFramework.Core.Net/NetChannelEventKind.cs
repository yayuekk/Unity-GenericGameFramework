namespace GameFramework.Net
{
    /// <summary>
    /// 通道生命周期事件类型，位于 Core.Net。
    /// <para>
    /// 寿命与分配：值类型枚举，不分配。
    /// </para>
    /// </summary>
    public enum NetChannelEventKind : byte
    {
        /// <summary>连接或握手成功，之后可以收发消息。</summary>
        Connected = 0,

        /// <summary>连接已经关闭，正常断开和出错后关闭都走这一条。</summary>
        Disconnected = 1,

        /// <summary>连接、收发或协议校验失败。错误对象由事件携带。</summary>
        Error = 2,
    }
}
