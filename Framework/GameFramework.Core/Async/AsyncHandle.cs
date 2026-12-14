using System;

namespace GameFramework.Async
{
    /// <summary>
    /// 异步操作凭证，位于 Core。由 <see cref="AsyncSystem"/> 的延迟或组合创建方法返回，
    /// 用于查询是否仍在等待、取消操作，或在组取消时被一并结束。
    /// <para>
    /// 操作完成或取消后槽位立即归还，版本号自增，旧凭证与复用同一槽位的新操作不匹配，
    /// 因此旧凭证不会误取消新操作。凭证是结构体，不产生堆分配。
    /// </para>
    /// <para>
    /// 线程：只能在创建它的主拍使用，不能跨线程传递后直接取消。IO 线程要取消时先切回主拍。
    /// </para>
    /// </summary>
    public readonly struct AsyncHandle : IEquatable<AsyncHandle>
    {
        /// <summary>操作所属的异步系统。为 null 表示默认凭证，不指向任何操作。</summary>
        private readonly AsyncSystem? _owner;

        /// <summary>操作槽位索引。只由 <see cref="AsyncSystem"/> 读取。</summary>
        internal int Index { get; }

        /// <summary>槽位版本号。槽位每次释放时自增，用来识别过期的凭证。</summary>
        internal int Version { get; }

        /// <summary>不指向任何操作的凭证；查询返回 false，取消是空操作。</summary>
        public static AsyncHandle Invalid
        {
            get { return default; }
        }

        /// <summary>是否携带一个非零版本号。完成或取消后仍可能为 true，真正的有效性由 <see cref="IsPending"/> 判断。</summary>
        public bool IsValid
        {
            get { return _owner != null && Version > 0; }
        }

        /// <summary>操作是否仍然在等待。完成后返回 false，槽位复用后也返回 false。</summary>
        public bool IsPending
        {
            get
            {
                AsyncSystem? owner = _owner;
                return owner != null && owner.IsPending(this);
            }
        }

        /// <summary>操作所属的异步系统。为 null 表示默认凭证。只由 Core 内部读取。</summary>
        internal AsyncSystem? Owner
        {
            get { return _owner; }
        }

        /// <summary>创建操作凭证。只由 <see cref="AsyncSystem"/> 调用。</summary>
        /// <param name="owner">操作所属的异步系统，不得为 null。</param>
        /// <param name="index">槽位索引，必须在有效范围内。</param>
        /// <param name="version">槽位版本号，必须大于 0。</param>
        internal AsyncHandle(AsyncSystem owner, int index, int version)
        {
            _owner = owner;
            Index = index;
            Version = version;
        }

        /// <summary>
        /// 取消操作并立即归还槽位。取消的操作不会调用完成回调。
        /// 操作属于某个组时，会从该组的子操作链上摘除；组因此没有待完成子操作时，
        /// 已挂的 <see cref="AsyncSystem.WhenAll"/> 回调会在本拍或下一拍派发阶段执行。
        /// </summary>
        /// <returns>本次调用真正取消了一个等待中的操作时返回 true；完成、已取消或凭证无效返回 false。</returns>
        public bool Cancel()
        {
            AsyncSystem? owner = _owner;
            return owner != null && owner.Cancel(this);
        }

        /// <inheritdoc />
        public bool Equals(AsyncHandle other)
        {
            return ReferenceEquals(_owner, other._owner) && Index == other.Index && Version == other.Version;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is AsyncHandle other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            int ownerHash = _owner == null ? 0 : _owner.GetHashCode();
            return ((ownerHash * 397) ^ Index) * 397 ^ Version;
        }

        /// <summary>判断两个凭证是否指向同一个操作。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>所属系统、槽位索引和版本都相同时返回 true。</returns>
        public static bool operator ==(AsyncHandle left, AsyncHandle right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个凭证是否不是同一个操作。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>两个凭证不同时返回 true。</returns>
        public static bool operator !=(AsyncHandle left, AsyncHandle right)
        {
            return !left.Equals(right);
        }

        /// <summary>返回诊断用的文本。属于冷路径，会分配字符串。</summary>
        /// <returns>包含槽位索引和版本号的文本。</returns>
        public override string ToString()
        {
            return "AsyncHandle(" + Index + ", " + Version + ")";
        }
    }
}
