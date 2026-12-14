namespace GameFramework.Threading
{
    /// <summary>
    /// 协作式取消令牌，位于 Core。工作线程在循环里读 <see cref="IsCancellationRequested"/>，
    /// 自己退出；框架不终止线程。对应 UE 里任务主动查询的取消标记。
    /// <para>
    /// 令牌是结构体，复制不分配。它记住签发时的世代：<see cref="CancellationSource.Reset"/> 之后，
    /// 旧令牌保持已取消，新令牌从「未取消」开始。
    /// </para>
    /// <para>
    /// 线程：任意线程可查询。查询是一次或两次原子读，不分配、不阻塞。
    /// </para>
    /// </summary>
    public readonly struct CancellationToken
    {
        /// <summary>签发这个令牌的源。为 null 表示 <see cref="None"/>，永远不取消。</summary>
        private readonly CancellationSource? _source;

        /// <summary>签发时的世代。源重置后世代变化，旧令牌视为已取消。</summary>
        private readonly int _epoch;

        /// <summary>永不取消的令牌。</summary>
        public static CancellationToken None
        {
            get { return default; }
        }

        /// <summary>
        /// 是否已经请求取消。源被 <see cref="CancellationSource.Cancel"/>、世代已经重置，
        /// 或这是一张过期令牌时返回 true。
        /// </summary>
        public bool IsCancellationRequested
        {
            get
            {
                CancellationSource? source = _source;
                return source != null && source.IsCancelled(_epoch);
            }
        }

        /// <summary>签发一张令牌。只由 <see cref="CancellationSource"/> 调用。</summary>
        /// <param name="source">令牌源，不得为 null。</param>
        /// <param name="epoch">签发时的世代。</param>
        internal CancellationToken(CancellationSource source, int epoch)
        {
            _source = source;
            _epoch = epoch;
        }
    }
}
