using System;
using System.Collections;
using GameFramework.Async;

namespace GameFramework.Unity.Coroutine
{
    /// <summary>
    /// Unity 协程桥模块的静态访问类，位于 Unity 层。业务和 Lua 通过本类型启动协程、等待 Core 异步凭证
    /// 或等待游戏时间，不持有 <see cref="CoroutineModule"/>，也不自己挂协程宿主对象。
    /// <para>
    /// 驱动：模块实例由 <c>UnityRuntimeBootstrap</c> 在启动期创建并调用一次 <see cref="Initialize"/> 装入；
    /// 本类型不创建模块，也不驱动任何 Tick。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不拥有模块，不释放它。
    /// 每个成员只做一次转发：停止类成员不分配，启动协程和创建等待迭代器属于冷路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class CoroutineService
    {
        /// <summary>已装入的协程服务。为 null 表示 Unity 运行时还没安装。</summary>
        private static ICoroutineService _service;

        /// <summary>是否已装入协程服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>启动一个协程，挂在模块的隐藏驱动对象上。模块已关闭时返回 null。</summary>
        /// <param name="routine">协程迭代器，不得为 null。</param>
        /// <returns>停止用的协程句柄；模块已关闭时为 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="routine"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static UnityEngine.Coroutine Run(IEnumerator routine)
        {
            return CurrentOrThrow.Run(routine);
        }

        /// <summary>停止一个由 <see cref="Run"/> 启动的协程。传 null 是空操作。</summary>
        /// <param name="routine">协程句柄，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void Stop(UnityEngine.Coroutine routine)
        {
            CurrentOrThrow.Stop(routine);
        }

        /// <summary>停止本模块启动的全部协程。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void StopAll()
        {
            CurrentOrThrow.StopAll();
        }

        /// <summary>返回一个在协程里等待异步凭证的迭代器。</summary>
        /// <param name="handle">要等待的异步凭证，可为无效凭证。</param>
        /// <returns>每帧查询一次异步状态的迭代器。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static IEnumerator WaitFor(AsyncHandle handle)
        {
            return CurrentOrThrow.WaitFor(handle);
        }

        /// <summary>返回一个按游戏时间等待指定秒数的迭代器。</summary>
        /// <param name="seconds">等待秒数，必须是有限的非负数。</param>
        /// <returns>每帧累计游戏时间的迭代器。</returns>
        /// <exception cref="ArgumentOutOfRangeException">秒数是负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static IEnumerator WaitSeconds(double seconds)
        {
            return CurrentOrThrow.WaitSeconds(seconds);
        }

        /// <summary>
        /// 装入协程服务。只由 <c>UnityRuntimeBootstrap</c> 在安装 Unity 运行时期间调用一次，
        /// 业务代码不调用。同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">协程服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(ICoroutineService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("协程服务已初始化，先关闭已安装的 Unity 运行时。");
            }

            _service = service;
        }

        /// <summary>卸下协程服务。只清引用，不释放实例；未初始化时是空操作。</summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        private static ICoroutineService CurrentOrThrow
        {
            get
            {
                ICoroutineService service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "协程服务未初始化：先让 UnityRuntimeBootstrap 安装 Unity 运行时。");
                }

                return service;
            }
        }
    }
}
