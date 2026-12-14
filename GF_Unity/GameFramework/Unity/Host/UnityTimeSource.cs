using System;
using GameFramework.Time;

namespace GameFramework.Unity.Host
{
    /// <summary>
    /// Unity 宿主时钟，位于 Unity 层。实现 Core 的 <see cref="ITimeSource"/>，把
    /// <c>UnityEngine.Time.deltaTime</c> 和 <see cref="DateTime.UtcNow"/> 交给时间模块。
    /// <para>
    /// 层：Unity 宿主实现。暂停时增量返回 0，但帧数照常推进，与
    /// <c>GameRuntime.Tick(deltaSeconds)</c> 的约定一致。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="UnityRuntimeBootstrap"/> 在启动期创建一次，组合根只读不释放。
    /// </para>
    /// <para>
    /// 线程：只在主拍读取，不分配。实现里直接读引擎时间，不加锁也不缓存。
    /// </para>
    /// </summary>
    public sealed class UnityTimeSource : ITimeSource
    {
        /// <summary>生命周期端口，用来判断是否暂停。由启动入口注入，不归本类型释放。</summary>
        private readonly UnityAppLifecycle _lifecycle;

        /// <summary>
        /// 绑定生命周期端口。构造属于启动期分配，必须传入启动入口创建的那一份。
        /// </summary>
        /// <param name="lifecycle">生命周期端口，不得为 null。调用方保留所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="lifecycle"/> 为 null。</exception>
        public UnityTimeSource(UnityAppLifecycle lifecycle)
        {
            if (lifecycle == null)
            {
                throw new ArgumentNullException(nameof(lifecycle));
            }

            _lifecycle = lifecycle;
        }

        /// <summary>当前 UTC 时间，用于整分、整点、整天边界。主拍读取，不分配。</summary>
        public DateTime UtcNow
        {
            get { return DateTime.UtcNow; }
        }

        /// <summary>
        /// 本拍的游戏时间增量，读自 <c>UnityEngine.Time.deltaTime</c>；暂停时为 0。
        /// 主拍读取，不分配。
        /// </summary>
        public double DeltaSeconds
        {
            get { return _lifecycle.IsPaused ? 0d : UnityEngine.Time.deltaTime; }
        }
    }
}
