using System;
using System.Collections;
using GameFramework.Async;
using GameFramework.Runtime.Async;

namespace GameFramework.Unity.Coroutine
{
    /// <summary>
    /// 在 Unity 协程里等待一个 Core 异步凭证的迭代器，位于 Unity 层。每帧查询一次
    /// <see cref="IAsyncService.IsPending"/>，凭证结束、取消或失效时恢复协程。
    /// <para>
    /// 职责：只把异步状态翻译成 <see cref="MoveNext"/> 的返回值，不创建计时器、不订阅回调，
    /// 所以协程被外部停止时也不会留下悬挂引用。
    /// </para>
    /// <para>
    /// 寿命与分配：每次 <see cref="ICoroutineService.WaitFor"/> 分配一个实例，属于冷路径；
    /// 协程结束后即可被回收，不池化。
    /// </para>
    /// <para>线程：只在 Unity 主线程推进，没有锁。</para>
    /// </summary>
    public sealed class WaitForAsyncHandle : IEnumerator
    {
        /// <summary>异步服务，用来查询凭证是否仍在等待。由调用方注入，本类型不释放。</summary>
        private readonly IAsyncService _async;

        /// <summary>要等待的凭证。可以是无效凭证，此时第一次推进就结束。</summary>
        private readonly AsyncHandle _handle;

        /// <summary>
        /// 创建一个等待异步凭证的迭代器。
        /// </summary>
        /// <param name="async">异步服务，不得为 null。调用方保留所有权。</param>
        /// <param name="handle">要等待的凭证，可为无效凭证。</param>
        /// <exception cref="ArgumentNullException"><paramref name="async"/> 为 null。</exception>
        public WaitForAsyncHandle(IAsyncService async, AsyncHandle handle)
        {
            if (async == null)
            {
                throw new ArgumentNullException(nameof(async));
            }

            _async = async;
            _handle = handle;
        }

        /// <summary>Unity 协程要求的值，本迭代器不需要，恒为 null。</summary>
        public object Current
        {
            get { return null; }
        }

        /// <summary>异步凭证仍在等待时返回 true；结束、取消或失效时返回 false。</summary>
        /// <returns>协程是否应该继续等待。</returns>
        public bool MoveNext()
        {
            return _async.IsPending(_handle);
        }

        /// <summary>Unity 协程不支持重置，调用即抛异常。</summary>
        /// <exception cref="NotSupportedException">总是抛出。</exception>
        public void Reset()
        {
            throw new NotSupportedException("等待异步凭证的迭代器不支持重置。");
        }
    }
}
