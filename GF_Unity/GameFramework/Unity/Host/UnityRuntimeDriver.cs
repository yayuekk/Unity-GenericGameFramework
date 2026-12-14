using System;
using GameFramework.Logging;
using GameFramework.Runtime.Save;
using UnityEngine;

namespace GameFramework.Unity.Host
{
    /// <summary>
    /// Unity 运行时生命周期驱动，位于 Unity 层。挂在启动入口创建的隐藏对象上，只接收暂停、焦点和退出回调，
    /// 把状态写进 <see cref="UnityAppLifecycle"/>；每一拍由 PlayerLoop 驱动，不由本组件驱动。
    /// <para>
    /// 层：Unity 宿主实现。隐藏对象设置 <c>DontDestroyOnLoad</c>，跨场景保留；Tick 不进本组件，
    /// 避免和 PlayerLoop 的插入顺序重复。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="UnityRuntimeBootstrap"/> 在启动期创建，随隐藏对象存活，属于启动期长生命分配；
    /// 退出时由启动入口销毁。
    /// </para>
    /// <para>
    /// 线程：所有回调都由 Unity 主线程调用，不分配。
    /// </para>
    /// </summary>
    public sealed class UnityRuntimeDriver : MonoBehaviour
    {
        /// <summary>要写入状态的生命周期端口。未初始化时为 null，回调直接忽略。</summary>
        private UnityAppLifecycle _lifecycle;

        /// <summary>
        /// 绑定生命周期端口。由启动入口在创建对象后调用一次。之后字段不再变化。
        /// </summary>
        /// <param name="lifecycle">要写入的端口，不得为 null。调用方保留所有权。</param>
        internal void Initialize(UnityAppLifecycle lifecycle)
        {
            _lifecycle = lifecycle;
        }

        /// <summary>切到后台或挂起时先落盘存档，再写入暂停状态。由 Unity 主线程调用。</summary>
        /// <param name="pauseStatus">true 表示暂停。</param>
        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                FlushPendingSaves();
            }

            UnityAppLifecycle lifecycle = _lifecycle;
            if (lifecycle != null)
            {
                lifecycle.SetPaused(pauseStatus);
            }
        }

        /// <summary>窗口获得或失去焦点时写入焦点状态。由 Unity 主线程调用，不分配。</summary>
        /// <param name="hasFocus">true 表示重新获得焦点。</param>
        private void OnApplicationFocus(bool hasFocus)
        {
            UnityAppLifecycle lifecycle = _lifecycle;
            if (lifecycle != null)
            {
                lifecycle.SetFocused(hasFocus);
            }
        }

        /// <summary>
        /// 应用退出时先标记退出，再交给启动入口按「停 PlayerLoop → 关组合根 → 停日志」的顺序收尾。
        /// 由 Unity 主线程调用，重复调用由启动入口屏蔽。
        /// </summary>
        private void OnApplicationQuit()
        {
            UnityAppLifecycle lifecycle = _lifecycle;
            if (lifecycle != null)
            {
                lifecycle.MarkQuitting();
            }

            UnityRuntimeBootstrap.Shutdown();
        }

        /// <summary>
        /// 切后台前把待写存档同步刷到磁盘。Android、iOS 和鸿蒙都可能在挂起后直接回收进程，
        /// 不能在后台再等异步写；只在存档模块已装入且未关闭时执行，异常写日志不影响暂停流程。
        /// </summary>
        private static void FlushPendingSaves()
        {
            if (!SaveService.IsInitialized || SaveService.IsShutdown)
            {
                return;
            }

            try
            {
                SaveService.FlushBlocking(FlushTimeoutMilliseconds);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>切后台时等待写盘完成的上限毫秒数。三端挂起前的回调预算都很短。</summary>
        private const int FlushTimeoutMilliseconds = 2000;
    }
}
