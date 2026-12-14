namespace GameFramework.Event
{
    /// <summary>
    /// 延迟或条件事件的凭证类型，位于 Core。同一个 <see cref="EventHandle"/> 只会是其中一种，
    /// 取消时按这个标记选择对应的槽位表。
    /// </summary>
    public enum EventHandleKind : byte
    {
        /// <summary>不是有效凭证。默认值。</summary>
        None = 0,

        /// <summary>延迟事件，按秒到期后进入权重队列。</summary>
        Delayed = 1,

        /// <summary>条件事件，每拍检查条件，满足后进入权重队列。</summary>
        Conditional = 2,
    }
}
