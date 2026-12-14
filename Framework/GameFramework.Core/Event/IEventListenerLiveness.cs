namespace GameFramework.Event
{
    /// <summary>
    /// 监听器或 owner 的存活查询端口，位于 Core。事件系统在每拍扫描和派发前调用它，
    /// 发现对象已销毁就自动取消订阅或丢弃待派发事件。
    /// <para>
    /// 层：Core 端口。普通 C# 对象直接实现；Unity 的 <c>MonoBehaviour</c> 由 Unity 层
    /// 的 <c>UnityEventListener</c> 实现，或由 <c>UnityEventOwnerValidator</c> 统一判断。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用。实现不得分配、不得加锁。
    /// </para>
    /// </summary>
    public interface IEventListenerLiveness
    {
        /// <summary>对象是否仍然有效。销毁后返回 false，事件系统随后自动移除对应订阅。</summary>
        bool IsAlive { get; }
    }
}
