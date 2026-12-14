using System;

namespace GameFramework.Async
{
    /// <summary>
    /// 异步操作组凭证，位于 Core。一个组同时是「取消作用域」和「组合等待点」：
    /// 组取消时连同全部子操作一起取消；给组挂上 <see cref="AsyncSystem.WhenAll"/> 回调后，
    /// 全部子操作进入终态时回调一次。
    /// <para>
    /// 典型用法是界面打开时创建组、把该界面的延迟挂在组上，界面关闭时只调用一次
    /// <see cref="Cancel"/>，不需要保存每个子操作凭证。组和子操作共用同一张固定容量槽位表，
    /// 凭证是结构体，不产生堆分配。
    /// </para>
    /// <para>
    /// 线程：只能在创建它的主拍使用。组不能再作为另一个组的子操作，取消只有一层。
    /// </para>
    /// </summary>
    public readonly struct AsyncGroup : IEquatable<AsyncGroup>
    {
        /// <summary>组所属的异步系统。为 null 表示默认凭证，不指向任何组。</summary>
        private readonly AsyncSystem? _owner;

        /// <summary>组槽位索引。只由 <see cref="AsyncSystem"/> 读取。</summary>
        internal int Index { get; }

        /// <summary>槽位版本号。槽位每次释放时自增，用来识别过期的凭证。</summary>
        internal int Version { get; }

        /// <summary>不指向任何组的凭证；查询返回 false，取消是空操作。</summary>
        public static AsyncGroup Invalid
        {
            get { return default; }
        }

        /// <summary>是否仍指向一个存在的组。组取消或释放后返回 false。</summary>
        public bool IsValid
        {
            get
            {
                AsyncSystem? owner = _owner;
                return owner != null && owner.IsGroupAlive(this);
            }
        }

        /// <summary>组内仍在等待的子操作数量。没有子操作时返回 0，组已释放时也返回 0。</summary>
        public int PendingCount
        {
            get
            {
                AsyncSystem? owner = _owner;
                return owner == null ? 0 : owner.GetPendingChildCount(this);
            }
        }

        /// <summary>组所属的异步系统。为 null 表示默认凭证。只由 Core 内部读取。</summary>
        internal AsyncSystem? Owner
        {
            get { return _owner; }
        }

        /// <summary>创建组凭证。只由 <see cref="AsyncSystem.CreateGroup"/> 调用。</summary>
        /// <param name="owner">组所属的异步系统，不得为 null。</param>
        /// <param name="index">槽位索引，必须在有效范围内。</param>
        /// <param name="version">槽位版本号，必须大于 0。</param>
        internal AsyncGroup(AsyncSystem owner, int index, int version)
        {
            _owner = owner;
            Index = index;
            Version = version;
        }

        /// <summary>
        /// 给组挂上「全部子操作完成」回调。只有第一次调用生效；组已释放或已经挂过回调时返回 false。
        /// 挂回调时组内没有子操作，回调会在下一拍派发阶段执行；之后同一拍内再挂的子操作会让本次完成作废，
        /// 等它们也结束再回调。
        /// </summary>
        /// <param name="callback">完成回调，不得为 null。组被取消时不会回调。</param>
        /// <returns>回调挂上时返回 true。</returns>
        public bool WhenAll(IAsyncCallback callback)
        {
            AsyncSystem? owner = _owner;
            return owner != null && owner.WhenAll(this, callback);
        }

        /// <summary>
        /// 取消组、组内全部子操作，并立即归还组槽位。已挂的完成回调不会执行。
        /// </summary>
        /// <returns>真正取消了一个存在的组时返回 true；组已释放或凭证无效返回 false。</returns>
        public bool Cancel()
        {
            AsyncSystem? owner = _owner;
            return owner != null && owner.CancelGroup(this);
        }

        /// <inheritdoc />
        public bool Equals(AsyncGroup other)
        {
            return ReferenceEquals(_owner, other._owner) && Index == other.Index && Version == other.Version;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is AsyncGroup other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            int ownerHash = _owner == null ? 0 : _owner.GetHashCode();
            return ((ownerHash * 397) ^ Index) * 397 ^ Version;
        }

        /// <summary>判断两个凭证是否指向同一个组。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>所属系统、槽位索引和版本都相同时返回 true。</returns>
        public static bool operator ==(AsyncGroup left, AsyncGroup right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个凭证是否不是同一个组。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>两个凭证不同时返回 true。</returns>
        public static bool operator !=(AsyncGroup left, AsyncGroup right)
        {
            return !left.Equals(right);
        }

        /// <summary>返回诊断用的文本。属于冷路径，会分配字符串。</summary>
        /// <returns>包含槽位索引和版本号的文本。</returns>
        public override string ToString()
        {
            return "AsyncGroup(" + Index + ", " + Version + ")";
        }
    }
}
