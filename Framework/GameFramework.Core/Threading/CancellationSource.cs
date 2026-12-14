using System.Threading;

namespace GameFramework.Threading
{
    /// <summary>
    /// 协作式取消源，位于 Core。持有者调用 <see cref="Cancel"/> 把当前世代标成已取消，
    /// 工作线程通过 <see cref="Token"/> 观察到这个标记后自行退出。
    /// <para>
    /// 层：线程基础设施。不认识任务图和异步槽位。异步模块把一个源挂在工作项槽位上，
    /// 取消操作或取消组时调用 <see cref="Cancel"/>。
    /// </para>
    /// <para>
    /// 寿命与分配：可以由调用方长期持有，也可以由模块在启动期按容量一次创建后反复
    /// <see cref="Reset"/>。<see cref="Cancel"/>、<see cref="Reset"/> 和签发令牌都不分配。
    /// </para>
    /// <para>
    /// 线程：<see cref="Cancel"/> 任意线程可调用。<see cref="Reset"/> 只在确认没有线程还在执行
    /// 「上一世代的工作」时调用，调用后旧令牌保持已取消。
    /// </para>
    /// </summary>
    public sealed class CancellationSource
    {
        /// <summary>当前世代是否已请求取消。1 表示已取消。只通过原子操作读写。</summary>
        private int _cancelled;

        /// <summary>世代。每次 <see cref="Reset"/> 变化，用来让旧令牌失效。</summary>
        private int _epoch;

        /// <summary>
        /// 签发当前世代的令牌。应在 <see cref="Reset"/> 之后调用。
        /// 返回的是结构体，不分配。
        /// </summary>
        public CancellationToken Token
        {
            get { return new CancellationToken(this, Volatile.Read(ref _epoch)); }
        }

        /// <summary>当前世代是否已请求取消。旧世代的判断用令牌，不用这个属性。</summary>
        public bool IsCancellationRequested
        {
            get { return Volatile.Read(ref _cancelled) != 0; }
        }

        /// <summary>
        /// 请求取消当前世代。任意线程可调用，可重复调用，不分配、不阻塞。
        /// 已经在跑的工作要自己查令牌才会停。
        /// </summary>
        public void Cancel()
        {
            Interlocked.Exchange(ref _cancelled, 1);
        }

        /// <summary>
        /// 开始新世代：清除取消标记，并使之前签发的令牌全部视为已取消。
        /// 只在没有线程还在执行上一世代的工作时调用，一般在主拍复用这个源之前。
        /// </summary>
        public void Reset()
        {
            Volatile.Write(ref _cancelled, 0);
            int next = _epoch + 1;
            if (next == int.MaxValue)
            {
                next = 1;
            }

            Volatile.Write(ref _epoch, next);
        }

        /// <summary>
        /// 指定世代是否应视为已取消。世代不匹配表示源已经重置，旧工作必须停。
        /// </summary>
        /// <param name="epoch">令牌签发时的世代。</param>
        /// <returns>已取消或世代过期时返回 true。</returns>
        internal bool IsCancelled(int epoch)
        {
            if (Volatile.Read(ref _epoch) != epoch)
            {
                return true;
            }

            return Volatile.Read(ref _cancelled) != 0;
        }
    }
}
