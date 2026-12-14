using System;

namespace GameFramework.Time
{
    /// <summary>
    /// 时间边界订阅凭证，位于 Core。由 <see cref="TimeSystem.Subscribe"/> 返回，调用 <see cref="Cancel"/>
    /// 可以停止接收对应监听器的通知。凭证是结构体，不产生堆分配。
    /// <para>
    /// 线程：与 <see cref="TimeSystem"/> 相同，只在主拍使用。取消后再次取消是空操作，返回 false。
    /// 取消后凭证不会自动失效为默认值，复制出的凭证携带同一个版本号，重复取消同样返回 false。
    /// </para>
    /// </summary>
    public readonly struct TimeSubscription : IEquatable<TimeSubscription>
    {
        /// <summary>订阅所属的时间系统。为 null 表示默认凭证，不指向任何订阅。</summary>
        private readonly TimeSystem? _owner;

        /// <summary>监听器槽位索引。只由 <see cref="TimeSystem"/> 读取。</summary>
        internal int Index { get; }

        /// <summary>槽位版本号。槽位每次释放时自增，用来识别过期的凭证。</summary>
        internal int Version { get; }

        /// <summary>不指向任何订阅的凭证，<see cref="Cancel"/> 返回 false。</summary>
        public static TimeSubscription Invalid
        {
            get { return default; }
        }

        /// <summary>是否指向一个曾经创建的订阅。订阅取消后仍可能为 true，真正的有效性由时间系统校验。</summary>
        public bool IsValid
        {
            get { return _owner != null && Version > 0; }
        }

        /// <summary>创建订阅凭证。只由 <see cref="TimeSystem"/> 调用。</summary>
        /// <param name="owner">订阅所属的时间系统，不得为 null。</param>
        /// <param name="index">监听器槽位索引，必须在有效范围内。</param>
        /// <param name="version">槽位版本号，必须大于 0。</param>
        internal TimeSubscription(TimeSystem owner, int index, int version)
        {
            _owner = owner;
            Index = index;
            Version = version;
        }

        /// <summary>
        /// 取消订阅。成功取消返回 true；凭证无效、已取消或槽位已被新订阅复用时返回 false。
        /// 取消后不再收到任何边界回调，可以立即释放监听器。
        /// </summary>
        /// <returns>本次调用真正移除了订阅时返回 true。</returns>
        public bool Cancel()
        {
            return _owner != null && _owner.Unsubscribe(this);
        }

        /// <inheritdoc />
        public bool Equals(TimeSubscription other)
        {
            return ReferenceEquals(_owner, other._owner) && Index == other.Index && Version == other.Version;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is TimeSubscription other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            int ownerHash = _owner == null ? 0 : _owner.GetHashCode();
            return ((ownerHash * 397) ^ Index) * 397 ^ Version;
        }

        /// <summary>判断两个凭证是否指向同一次订阅。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>两端都指向同一个时间系统的同一槽位版本时返回 true。</returns>
        public static bool operator ==(TimeSubscription left, TimeSubscription right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个凭证是否不是同一次订阅。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>两个凭证不同时返回 true。</returns>
        public static bool operator !=(TimeSubscription left, TimeSubscription right)
        {
            return !left.Equals(right);
        }
    }
}
