using System;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// <see cref="LuaBehaviour" /> 桥的静态持有者，位于 Unity 层。XLua 启动流程在虚拟机可用后把桥装进来，
    /// 组件通过它创建 Lua 实例；本类型不创建桥，也不释放桥。
    /// <para>
    /// 职责：保存当前桥引用，供组件在 <c>Awake</c> / <c>Start</c> 时查询。桥没有装进来之前组件只延迟绑定，
    /// 不执行任何 Lua，也不创建替代实现。
    /// </para>
    /// <para>
    /// 寿命与分配：一个静态字段，<see cref="Install" /> 时赋值、<see cref="Uninstall" /> 时清空，
    /// 属于启动期长生命。成员只做一次字段读取和空判断，零分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程访问，没有锁。</para>
    /// </summary>
    public static class LuaBehaviourService
    {
        /// <summary>当前装入的桥；null 表示 Lua 还没启动或已经关闭。引用由 XLua 启动流程持有和释放。</summary>
        private static ILuaBehaviourBridge _bridge;

        /// <summary>桥是否已经装入。给组件和启动流程探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _bridge != null; }
        }

        /// <summary>当前桥；未装入时为 null。只给同程序集的 <see cref="LuaBehaviour" /> 读取。</summary>
        internal static ILuaBehaviourBridge Bridge
        {
            get { return _bridge; }
        }

        /// <summary>
        /// 装入 Lua 行为桥。只由 XLua 层的启动流程在虚拟机可用后调用一次；同一实例重复调用是空操作。
        /// 本类型只保存引用，不接管桥的释放责任。
        /// </summary>
        /// <param name="bridge">桥实现，不得为 null。调用方保留所有权，关闭时由调用方 <c>Shutdown</c>。</param>
        /// <exception cref="ArgumentNullException"><paramref name="bridge" /> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Install(ILuaBehaviourBridge bridge)
        {
            if (bridge == null)
            {
                throw new ArgumentNullException(nameof(bridge));
            }

            if (_bridge != null && !ReferenceEquals(_bridge, bridge))
            {
                throw new InvalidOperationException("LuaBehaviour 桥已初始化，先关闭已装入的桥。");
            }

            _bridge = bridge;
        }

        /// <summary>卸下当前桥，未装入时是空操作。只清引用，不调用桥的 <c>Shutdown</c>。</summary>
        public static void Uninstall()
        {
            _bridge = null;
        }
    }
}
