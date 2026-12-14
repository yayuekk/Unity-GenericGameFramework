using GameFramework.Tag;

namespace GameFramework.Event
{
    /// <summary>
    /// 条件事件的判断接口，位于 Core。条件事件每拍检查一次，返回 true 后进入权重队列并自动移除。
    /// <para>
    /// 层：Core 接口，由业务实现。实现对象由调用方创建并持有；事件系统只保存引用，
    /// 触发、取消或 owner 失效后不再调用。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用，没有锁。实现不得分配、不得加锁；抛出的异常由事件系统捕获，
    /// 写 Error 日志并移除该条件事件。
    /// </para>
    /// </summary>
    public interface IEventCondition
    {
        /// <summary>判断条件是否已经满足。只在主拍调用。</summary>
        /// <param name="topic">条件事件的主题标签。</param>
        /// <param name="data">触发时携带的参数。</param>
        /// <returns>条件满足时返回 true，事件进入权重队列并自动移除。</returns>
        bool IsSatisfied(TagId topic, in EventData data);
    }
}
