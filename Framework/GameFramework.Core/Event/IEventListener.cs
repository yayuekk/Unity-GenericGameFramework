using GameFramework.Tag;

namespace GameFramework.Event
{
    /// <summary>
    /// 事件订阅回调，位于 Core。由 <see cref="EventSystem.Subscribe(TagId, IEventListener)"/> 登记，
    /// 每次派发时在主拍按订阅顺序调用。
    /// <para>
    /// 层：Core 接口，Unity、XLua、Lua 和服务器都通过 Runtime 门面注册实现。
    /// 实现对象由订阅方创建并持有，事件系统只保存引用，取消后不再调用。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用，没有锁。回调里可以再发布、订阅或取消事件；抛出的异常被
    /// <see cref="EventSystem"/> 捕获并写 Error 日志，其它订阅继续。
    /// </para>
    /// </summary>
    public interface IEventListener
    {
        /// <summary>收到一次事件。只在主拍调用；参数以 <c>in</c> 传入，回调结束后不再引用。</summary>
        /// <param name="topic">事件主题标签，属于创建事件系统时装入的同一份标签注册表。</param>
        /// <param name="data">事件参数，可能没有参数。</param>
        void OnEvent(TagId topic, in EventData data);
    }
}
