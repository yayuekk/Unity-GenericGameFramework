using System;
using System.Collections;

namespace GameFramework.Unity.Coroutine
{
    /// <summary>
    /// 按游戏时间等待指定秒数的协程迭代器，位于 Unity 层。每帧累加
    /// <c>UnityEngine.Time.deltaTime</c>，达到目标就结束；暂停时增量不变，等待自然冻结。
    /// <para>
    /// 职责：只做秒数累计。不读取真实时间，不使用 <c>WaitForSeconds</c>，因此每次等待只需一个实例，
    /// 不会为每个时长分配引擎对象。
    /// </para>
    /// <para>
    /// 寿命与分配：每次 <see cref="ICoroutineService.WaitSeconds"/> 分配一个实例，属于冷路径。
    /// </para>
    /// <para>线程：只在 Unity 主线程推进，没有锁。</para>
    /// </summary>
    public sealed class WaitForSecondsEnumerator : IEnumerator
    {
        /// <summary>目标等待秒数，构造时校验后不再改变。</summary>
        private readonly double _duration;

        /// <summary>已经累计的游戏时间秒数，<see cref="Reset"/> 时归零。</summary>
        private double _elapsed;

        /// <summary>
        /// 创建一个按游戏时间等待的迭代器。
        /// </summary>
        /// <param name="seconds">等待秒数，必须是有限的非负数。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="seconds"/> 是负数、NaN 或无穷大。
        /// </exception>
        public WaitForSecondsEnumerator(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(seconds), "等待秒数必须是有限的非负数。");
            }

            _duration = seconds;
        }

        /// <summary>Unity 协程要求的值，本迭代器不需要，恒为 null。</summary>
        public object Current
        {
            get { return null; }
        }

        /// <summary>累加本帧游戏时间，未到目标秒数时返回 true。</summary>
        /// <returns>协程是否应该继续等待。</returns>
        public bool MoveNext()
        {
            _elapsed += UnityEngine.Time.deltaTime;
            return _elapsed < _duration;
        }

        /// <summary>把已累计时间归零，便于复用同一个迭代器实例。</summary>
        public void Reset()
        {
            _elapsed = 0d;
        }
    }
}
