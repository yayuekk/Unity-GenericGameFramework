using UnityEngine;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 层的生命周期驱动组件，位于 XLua 层。挂在 <see cref="LuaBootstrap"/> 创建的隐藏常驻对象上，
    /// 只在 Unity 销毁对象或应用退出时把关闭请求转给 <see cref="LuaBootstrap.Shutdown"/>。
    /// 每拍回收不在这里驱动，由组合根通过 <c>ITickable</c> 调用 <see cref="LuaModule.OnTick"/>。
    /// <para>
    /// 寿命与分配：实例随隐藏对象创建一次，属于启动期长生命；组件本身不持有虚拟机，
    /// 也不分配任何集合或缓冲。只由 <see cref="LuaBootstrap"/> 创建和销毁。
    /// </para>
    /// <para>线程：只在 Unity 主线程回调，没有锁。</para>
    /// </summary>
    public sealed class LuaDriver : MonoBehaviour
    {
        /// <summary>
        /// 独立播放器退出时先触发一次；此时日志系统通常还活着，关闭日志能进 Console。
        /// </summary>
        private void OnApplicationQuit()
        {
            LuaBootstrap.Shutdown();
        }

        /// <summary>
        /// 编辑器退出播放模式不触发 <see cref="OnApplicationQuit"/>，由对象销毁兜底。
        /// 重复关闭由 <see cref="LuaBootstrap.Shutdown"/> 自己保证空操作。
        /// </summary>
        private void OnDestroy()
        {
            LuaBootstrap.Shutdown();
        }
    }
}
