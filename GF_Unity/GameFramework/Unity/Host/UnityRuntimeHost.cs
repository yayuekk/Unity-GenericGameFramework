using System;
using GameFramework.Runtime.Host;

namespace GameFramework.Unity.Host
{
    /// <summary>
    /// Unity 宿主端口集合，位于 Unity 层。把主线程、生命周期和路径三个 Unity 实现打成一包交给组合根，
    /// 让 <c>GameRuntime</c> 在不知道 <c>UnityEngine</c> 的前提下拿到宿主能力。
    /// <para>
    /// 层：Unity 宿主实现。由 <see cref="UnityRuntimeBootstrap"/> 在启动期创建一次。
    /// </para>
    /// <para>
    /// 寿命：三个端口和本集合都属于启动期长生命分配；组合根只保存引用，关闭时由入口释放。
    /// </para>
    /// <para>
    /// 线程：属性只读；端口各自的线程要求见 <see cref="UnityMainThread"/>、
    /// <see cref="UnityAppLifecycle"/> 和 <see cref="UnityPathProvider"/>。
    /// </para>
    /// </summary>
    public sealed class UnityRuntimeHost : IRuntimeHost
    {
        /// <summary>Unity 主线程端口，构造时注入，只读。</summary>
        private readonly UnityMainThread _mainThread;

        /// <summary>Unity 生命周期端口，构造时注入，只读。</summary>
        private readonly UnityAppLifecycle _lifecycle;

        /// <summary>Unity 路径端口，构造时注入，只读。</summary>
        private readonly UnityPathProvider _paths;

        /// <summary>
        /// 用三个 Unity 实现创建端口集合。构造属于启动期分配，之后字段不再变化。
        /// </summary>
        /// <param name="mainThread">主线程端口，不得为 null。调用方保留所有权。</param>
        /// <param name="lifecycle">生命周期端口，不得为 null。调用方保留所有权。</param>
        /// <param name="paths">路径端口，不得为 null。调用方保留所有权。</param>
        /// <exception cref="ArgumentNullException">任一端口为 null。</exception>
        public UnityRuntimeHost(UnityMainThread mainThread, UnityAppLifecycle lifecycle, UnityPathProvider paths)
        {
            if (mainThread == null)
            {
                throw new ArgumentNullException(nameof(mainThread));
            }

            if (lifecycle == null)
            {
                throw new ArgumentNullException(nameof(lifecycle));
            }

            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            _mainThread = mainThread;
            _lifecycle = lifecycle;
            _paths = paths;
        }

        /// <summary>Unity 主线程端口的接口视图。</summary>
        IMainThread IRuntimeHost.MainThread
        {
            get { return _mainThread; }
        }

        /// <summary>Unity 生命周期端口的接口视图。</summary>
        IAppLifecycle IRuntimeHost.Lifecycle
        {
            get { return _lifecycle; }
        }

        /// <summary>Unity 路径端口的接口视图。</summary>
        IPathProvider IRuntimeHost.Paths
        {
            get { return _paths; }
        }

        /// <summary>具体主线程端口，给启动入口排空命令用。只读。</summary>
        public UnityMainThread MainThread
        {
            get { return _mainThread; }
        }

        /// <summary>具体生命周期端口，给启动入口和驱动对象写入状态用。只读。</summary>
        public UnityAppLifecycle Lifecycle
        {
            get { return _lifecycle; }
        }

        /// <summary>具体路径端口。只读。</summary>
        public UnityPathProvider Paths
        {
            get { return _paths; }
        }
    }
}
