using System;
using System.Collections;
using GameFramework.Async;
using GameFramework.Logging;
using GameFramework.Runtime.Async;
using UnityEngine;

namespace GameFramework.Unity.Coroutine
{
    /// <summary>
    /// Unity 协程桥模块，位于 Unity 层。在一个隐藏的常驻对象上运行协程，并把 Core 异步凭证接进
    /// 协程等待流程。由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，业务和 Lua 只通过静态类
    /// <see cref="CoroutineService"/> 访问。
    /// <para>
    /// 职责：启动、停止协程；提供等待异步凭证和等待游戏时间两个迭代器。不驱动 Core 异步系统，
    /// 异步仍由组合根每拍推进。
    /// </para>
    /// <para>
    /// 寿命与分配：驱动对象和组件在构造时创建一次，属于启动期长生命；<see cref="Run"/>、<see cref="WaitFor"/>
    /// 和 <see cref="WaitSeconds"/> 属于冷路径，允许分配；<see cref="Stop"/> 和 <see cref="StopAll"/> 不分配。
    /// </para>
    /// <para>线程：只在 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public sealed class CoroutineModule : ICoroutineService
    {
        /// <summary>异步服务，只用来查询凭证是否仍在等待。由组合根注入，不归本模块释放。</summary>
        private readonly IAsyncService _async;

        /// <summary>协程宿主对象，模块关闭时销毁。</summary>
        private readonly GameObject _root;

        /// <summary>协程宿主组件，所有协程都挂在它上面，<see cref="StopAll"/> 一次清空。</summary>
        private readonly CoroutineRunner _runner;

        /// <summary>模块是否已经关闭。关闭后启动协程返回 null。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建协程桥模块，并建立隐藏的常驻驱动对象。构造属于启动期分配。
        /// </summary>
        /// <param name="async">异步服务，不得为 null。调用方保留所有权，本模块不释放它。</param>
        /// <exception cref="ArgumentNullException"><paramref name="async"/> 为 null。</exception>
        public CoroutineModule(IAsyncService async)
        {
            if (async == null)
            {
                throw new ArgumentNullException(nameof(async));
            }

            _async = async;
            _root = new GameObject("[GameFramework.Coroutine]");
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            _runner = _root.AddComponent<CoroutineRunner>();
        }

        /// <summary>
        /// 启动一个协程，挂在模块的隐藏驱动对象上。模块已关闭时返回 null 并写 Warning。
        /// </summary>
        /// <param name="routine">协程迭代器，不得为 null。</param>
        /// <returns>停止用的协程句柄；模块已关闭时为 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="routine"/> 为 null。</exception>
        public UnityEngine.Coroutine Run(IEnumerator routine)
        {
            if (routine == null)
            {
                throw new ArgumentNullException(nameof(routine));
            }

            if (_isShutdown)
            {
                Log.Warning("启动协程失败：协程模块已关闭");
                return null;
            }

            return _runner.StartCoroutine(routine);
        }

        /// <summary>停止一个由 <see cref="Run"/> 启动的协程。传 null 是空操作。</summary>
        /// <param name="routine">协程句柄，可为 null。</param>
        public void Stop(UnityEngine.Coroutine routine)
        {
            if (routine == null)
            {
                return;
            }

            _runner.StopCoroutine(routine);
        }

        /// <summary>停止本模块启动的全部协程。</summary>
        public void StopAll()
        {
            _runner.StopAllCoroutines();
        }

        /// <summary>
        /// 返回一个在协程里等待异步凭证的迭代器。取消或失效的凭证视为已经结束，不会卡住协程。
        /// </summary>
        /// <param name="handle">要等待的异步凭证，可为无效凭证。</param>
        /// <returns>每帧查询一次异步状态的迭代器。</returns>
        public IEnumerator WaitFor(AsyncHandle handle)
        {
            return new WaitForAsyncHandle(_async, handle);
        }

        /// <summary>
        /// 返回一个按游戏时间等待指定秒数的迭代器。参数非法时抛异常，不返回空迭代器。
        /// </summary>
        /// <param name="seconds">等待秒数，必须是有限的非负数。</param>
        /// <returns>每帧累计游戏时间的迭代器。</returns>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="seconds"/> 是负数、NaN 或无穷大。
        /// </exception>
        public IEnumerator WaitSeconds(double seconds)
        {
            return new WaitForSecondsEnumerator(seconds);
        }

        /// <summary>
        /// 关闭模块：停止全部协程并销毁驱动对象。重复调用是空操作，只由 <c>UnityRuntimeBootstrap</c> 调用。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            _runner.StopAllCoroutines();
            UnityEngine.Object.Destroy(_root);
        }
    }
}
