using System;
using GameFramework.Tag;

namespace GameFramework.Event
{
    /// <summary>
    /// 事件订阅凭证，位于 Core。由 <see cref="EventSystem.Subscribe(TagId, IEventListener)"/> 返回，
    /// 用于查询订阅是否仍然生效或取消订阅。
    /// <para>
    /// 层：Core 值类型，Runtime 门面原样转发给上层。订阅取消后槽位可以立即复用，
    /// 旧凭证携带的版本号与复用后的槽位不匹配，因此不会误取消新订阅。
    /// </para>
    /// <para>
    /// 寿命：由订阅方保存；取消后凭证仍可安全查询，但 <see cref="IsActive"/> 返回 false。
    /// 结构体，不产生堆分配。
    /// </para>
    /// <para>线程：只能在创建它的主拍使用，不跨线程取消。</para>
    /// </summary>
    public readonly struct EventSubscription : IEquatable<EventSubscription>
    {
        /// <summary>订阅所属的事件系统。为 null 表示默认凭证，不指向任何订阅。</summary>
        private readonly EventSystem? _owner;

        /// <summary>订阅槽位索引。只由 <see cref="EventSystem"/> 读取。</summary>
        internal int Index { get; }

        /// <summary>槽位版本号。槽位每次释放时自增，用来识别过期的凭证。</summary>
        internal int Version { get; }

        /// <summary>订阅的主题标签，便于诊断和在同一主题上重复判断。</summary>
        public TagId Topic { get; }

        /// <summary>订阅所属的事件系统。为 null 表示默认凭证。只由 Core 内部读取。</summary>
        internal EventSystem? Owner
        {
            get { return _owner; }
        }

        /// <summary>不指向任何订阅的凭证；查询返回 false，取消是空操作。</summary>
        public static EventSubscription Invalid
        {
            get { return default; }
        }

        /// <summary>是否携带一个非零版本号。取消后仍可能为 true，真正的有效性由 <see cref="IsActive"/> 判断。</summary>
        public bool IsValid
        {
            get { return _owner != null && Version > 0; }
        }

        /// <summary>订阅是否仍然生效。取消后或槽位复用后返回 false。</summary>
        public bool IsActive
        {
            get
            {
                EventSystem? owner = _owner;
                return owner != null && owner.IsSubscriptionActive(this);
            }
        }

        /// <summary>创建订阅凭证。只由 <see cref="EventSystem"/> 调用。</summary>
        /// <param name="owner">订阅所属的事件系统，不得为 null。</param>
        /// <param name="index">槽位索引，必须在有效范围内。</param>
        /// <param name="version">槽位版本号，必须大于 0。</param>
        /// <param name="topic">订阅的主题标签。</param>
        internal EventSubscription(EventSystem owner, int index, int version, TagId topic)
        {
            _owner = owner;
            Index = index;
            Version = version;
            Topic = topic;
        }

        /// <summary>取消订阅并释放槽位。取消后不会再收到事件，重复取消是空操作。</summary>
        /// <returns>本次调用真正取消了一个有效订阅时返回 true；已经取消或凭证无效返回 false。</returns>
        public bool Cancel()
        {
            EventSystem? owner = _owner;
            return owner != null && owner.Cancel(this);
        }

        /// <inheritdoc />
        public bool Equals(EventSubscription other)
        {
            return ReferenceEquals(_owner, other._owner) && Index == other.Index && Version == other.Version;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is EventSubscription other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            int ownerHash = _owner == null ? 0 : _owner.GetHashCode();
            return ((ownerHash * 397) ^ Index) * 397 ^ Version;
        }

        /// <summary>判断两个凭证是否指向同一个订阅。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>所属系统、槽位索引和版本都相同时返回 true。</returns>
        public static bool operator ==(EventSubscription left, EventSubscription right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个凭证是否不是同一个订阅。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>两个凭证不同时返回 true。</returns>
        public static bool operator !=(EventSubscription left, EventSubscription right)
        {
            return !left.Equals(right);
        }
    }
}
