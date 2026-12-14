using System;
using GameFramework.Logging;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 回调适配器的存活开关，位于 XLua 层的桥程序集。缓存实例、计时器、异步、事件、网络和 RPC 的适配器
    /// 都各自持有一个 <see cref="LuaFunction"/>；<c>LuaEnv.Dispose</c> 之后这些引用会随 Lua 状态一起失效，
    /// 再从主拍回调过去会访问已关闭的 Lua 状态。
    /// <para>
    /// 职责：由启动流程在安装时打开、关闭虚拟机前关闭，并统一释放回调引用。不持有任何适配器，
    /// 也不跟踪订阅；适配器只在回调入口读一次布尔值。
    /// </para>
    /// <para>
    /// 为什么是 public：本类型编译进 <c>XLua</c> 程序集，和 Lua 桥同程序集；启动流程在
    /// <c>GameFramework.XLua</c> 程序集，只能通过 public 成员调用它。业务代码不调用本类型。
    /// </para>
    /// <para>
    /// 寿命与分配：一个静态布尔和几个静态方法调用，零分配。关闭后所有回调入口直接返回，
    /// 释放回调引用时不再触碰已经失效的 Lua 状态。
    /// </para>
    /// <para>线程：只允许 Unity 主线程读写，没有锁。</para>
    /// </summary>
    public static class LuaBridge
    {
        /// <summary>Lua 虚拟机是否可以安全回调。安装时置 true，关闭虚拟机前置 false。</summary>
        private static bool _isAlive;

        /// <summary>当前虚拟机。安装时绑定，关闭时清空；只给同程序集的桥创建 Lua 表用。</summary>
        private static LuaEnv _environment;

        /// <summary>回调是否可以安全进入 Lua。适配器在每个回调入口读一次。</summary>
        public static bool IsAlive
        {
            get { return _isAlive; }
        }

        /// <summary>
        /// 当前 Lua 虚拟机；安装前和关闭后为 null。只给同程序集的桥创建表用，
        /// 业务代码不要保存这个引用，虚拟机释放后它会失效。
        /// </summary>
        public static LuaEnv Environment
        {
            get { return _environment; }
        }

        /// <summary>安装完成后打开回调开关。只由启动流程在启动期调用。</summary>
        public static void Open()
        {
            _isAlive = true;
        }

        /// <summary>释放虚拟机前关闭回调开关。只由启动流程在关闭期调用，重复调用是空操作。</summary>
        public static void Close()
        {
            _isAlive = false;
            _environment = null;
        }

        /// <summary>
        /// 绑定当前虚拟机，让同程序集的桥能创建 Lua 表。只由启动流程在 <see cref="Open"/> 之后调用一次；
        /// 本类型不释放虚拟机。
        /// </summary>
        /// <param name="environment">当前虚拟机，不得为 null；调用方保留所有权。</param>
        public static void AttachEnvironment(LuaEnv environment)
        {
            _environment = environment;
        }

        /// <summary>
        /// 释放一个 Lua 回调引用并清空字段。虚拟机已经关闭时只清字段，不再调用 <c>Dispose</c>，
        /// 避免访问已经释放的 Lua 状态；释放失败只写 Error 日志，不向调用方抛出。
        /// </summary>
        /// <param name="handler">回调字段，可为 null；调用后一定是 null。</param>
        public static void Release(ref LuaFunction handler)
        {
            LuaFunction target = handler;
            handler = null;
            if (target == null || !_isAlive)
            {
                return;
            }

            try
            {
                target.Dispose();
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }
    }
}
