namespace GameFramework.Net
{
    /// <summary>
    /// 通道生命周期监听器，位于 Core.Net。接收连接成功、断开和错误事件；
    /// 消息本身走 <see cref="INetMessageHandler"/>，两条路互不影响。
    /// <para>
    /// 线程：回调在主拍（调用 <see cref="NetDispatcher.Drain(int, int)"/> 的线程）执行。
    /// </para>
    /// <para>
    /// 分配：实现类型通常在启动期创建一次并长期持有。
    /// </para>
    /// </summary>
    public interface INetChannelListener
    {
        /// <summary>
        /// 收到一条通道事件。抛出的异常由分发器捕获、计数并写 Error 日志，其它监听器继续收到。
        /// </summary>
        /// <param name="channelEvent">事件对象。只在本次回调期间有效，需要保存时自己拷贝字段。</param>
        void OnChannelEvent(in NetChannelEvent channelEvent);
    }
}
