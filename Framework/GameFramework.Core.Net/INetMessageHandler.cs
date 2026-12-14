namespace GameFramework.Net
{
    /// <summary>
    /// 按协议号接收网络消息的处理器，位于 Core.Net。上层把它注册到 <see cref="NetDispatcher"/>
    /// 或 Runtime 的 <c>NetService</c>，之后同一协议号的消息到达主拍时回调。
    /// <para>
    /// 线程：回调在主拍（调用 <see cref="NetDispatcher.Drain(int, int)"/> 的线程）执行，可以安全地碰
    /// Unity、Lua 和游戏状态。解析已经在工作线程完成。
    /// </para>
    /// <para>
    /// 分配：实现类型通常在启动期创建一次并长期持有，不要为每条消息 new 处理器。
    /// </para>
    /// </summary>
    public interface INetMessageHandler
    {
        /// <summary>
        /// 收到一条消息。抛出的异常由分发器捕获、计数并写 Error 日志，后续消息继续派发。
        /// </summary>
        /// <param name="message">消息视图。消息体只在本次回调期间有效，保存时必须自己拷贝。</param>
        void OnNetMessage(in NetMessageView message);
    }
}
