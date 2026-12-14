using System;

namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// 场景流程状态机的容量配置，位于 Unity 层。由 <see cref="SceneFlowModule"/> 构造时读取并复制，
    /// 运行期不再变化；实例由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，属于启动期长生命。
    /// <para>
    /// 职责：只描述状态机注册表和单次切换的上限，不包含任何场景加载参数。
    /// </para>
    /// <para>线程：只在 Unity 主线程构造和读取，没有锁。</para>
    /// </summary>
    public sealed class SceneFlowOptions
    {
        /// <summary>默认登记的场景状态数量。按场景总数预留，注册时不再扩容。</summary>
        public const int DefaultStateCapacity = 8;

        /// <summary>默认的单次切换连续转移上限，用来截断状态回调里形成的切换环。</summary>
        public const int DefaultMaxTransitionsPerCall = 16;

        /// <summary>
        /// 进程内共享的默认配置实例。只读，运行期不得修改；多个模块可以共用同一份。
        /// </summary>
        public static readonly SceneFlowOptions Default = new SceneFlowOptions();

        /// <summary>状态机注册表的初始容量，构造时一次分配。</summary>
        public int StateCapacity { get; }

        /// <summary>单次切换允许连续应用的状态数上限。</summary>
        public int MaxTransitionsPerCall { get; }

        /// <summary>
        /// 创建一份场景流程配置。构造属于启动期冷路径，允许分配。
        /// </summary>
        /// <param name="stateCapacity">状态机注册表初始容量，必须大于 0。</param>
        /// <param name="maxTransitionsPerCall">单次切换的连续转移上限，必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException">任一参数小于 1。</exception>
        public SceneFlowOptions(
            int stateCapacity = DefaultStateCapacity,
            int maxTransitionsPerCall = DefaultMaxTransitionsPerCall)
        {
            if (stateCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(stateCapacity), "状态容量必须大于 0。");
            }

            if (maxTransitionsPerCall < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxTransitionsPerCall), "连续转移上限必须大于 0。");
            }

            StateCapacity = stateCapacity;
            MaxTransitionsPerCall = maxTransitionsPerCall;
        }
    }
}
