namespace GameFramework.Event
{
    /// <summary>
    /// owner 存活检查端口，位于 Core。Core 默认只检查 <see cref="IEventListenerLiveness"/>；
    /// Unity 层注入实现后会额外检查 <c>UnityEngine.Object</c> 的假 null。
    /// <para>
    /// 层：Core 端口，实现由宿主提供。Runtime 组合根通过 <see cref="EventOptions.OwnerValidator"/>
    /// 装入，Unity 的实现在 <c>GameFramework.Unity.Event</c>。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用，没有锁。实现不得分配、不得反向调用事件系统。
    /// </para>
    /// </summary>
    public interface IEventOwnerValidator
    {
        /// <summary>判断 owner 是否仍然有效。只在主拍调用。</summary>
        /// <param name="owner">订阅或待派发事件登记的 owner，不会为 null。</param>
        /// <returns>owner 仍可回调时返回 true；已销毁时返回 false。</returns>
        bool IsAlive(object owner);
    }
}
