using System.Collections;
using GameFramework.Async;

namespace GameFramework.Unity.Coroutine
{
    /// <summary>
    /// Unity 协程桥接口，位于 Unity 层。把 Unity 协程和 Core 的 <see cref="AsyncHandle"/> 互相接起来：
    /// 协程里可以等一个异步操作，异步操作也可以等一个协程。业务和 Lua 通过静态类
    /// <see cref="CoroutineService"/> 使用。
    /// <para>
    /// 职责：在指定的 <see cref="CoroutineRunner"/> 上启动和停止协程，提供两个等待用的迭代器。
    /// 不调度时间、不推进 Core 异步系统，异步的 Tick 仍由组合根驱动。
    /// </para>
    /// <para>
    /// 线程：所有成员只在 Unity 主线程调用。每次 <see cref="WaitFor"/> 和 <see cref="WaitSeconds"/>
    /// 分配一个迭代器对象，属于冷路径；<see cref="Stop"/> 和 <see cref="StopAll"/> 不分配。
    /// </para>
    /// </summary>
    public interface ICoroutineService
    {
        /// <summary>
        /// 启动一个协程，挂在模块的隐藏驱动对象上。模块已关闭时返回 null 并写 Warning。
        /// </summary>
        /// <param name="routine">协程迭代器，不得为 null。由 <see cref="CoroutineRunner"/> 持有到结束。</param>
        /// <returns>停止用的协程句柄；模块已关闭时为 null。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="routine"/> 为 null。</exception>
        UnityEngine.Coroutine Run(IEnumerator routine);

        /// <summary>停止一个由 <see cref="Run"/> 启动的协程。传 null 是空操作。</summary>
        /// <param name="routine">协程句柄，可为 null。</param>
        void Stop(UnityEngine.Coroutine routine);

        /// <summary>停止本模块启动的全部协程。模块关闭时自动调用一次。</summary>
        void StopAll();

        /// <summary>
        /// 返回一个在协程里 <c>yield return</c> 的迭代器：异步操作不再等待时恢复。
        /// 取消或失效的凭证视为已经结束，不会卡住协程。
        /// </summary>
        /// <param name="handle">要等待的异步凭证，可为无效凭证。</param>
        /// <returns>每帧查询一次异步状态，不分配计时器。</returns>
        IEnumerator WaitFor(AsyncHandle handle);

        /// <summary>
        /// 返回一个按游戏时间累计秒数的迭代器。和 <c>WaitForSeconds</c> 不同，它不分配临时对象，
        /// 暂停时游戏时间不前进，协程自然被冻结。
        /// </summary>
        /// <param name="seconds">等待秒数，必须是有限的非负数。</param>
        /// <returns>每帧累计 <c>UnityEngine.Time.deltaTime</c> 的迭代器。</returns>
        /// <exception cref="System.ArgumentOutOfRangeException">
        /// <paramref name="seconds"/> 是负数、NaN 或无穷大。
        /// </exception>
        IEnumerator WaitSeconds(double seconds);
    }
}
