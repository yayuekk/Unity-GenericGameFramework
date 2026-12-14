using System;
using GameFramework.Tag;

namespace GameFramework.Event
{
    /// <summary>
    /// 延迟或条件事件凭证，位于 Core。由 <see cref="EventSystem.Schedule(TagId, double, int)"/> 或
    /// <see cref="EventSystem.When(TagId, IEventCondition, int)"/> 返回，用于查询状态或取消。
    /// <para>
    /// 层：Core 值类型，Runtime 门面原样转发。事件触发、取消或 owner 失效后槽位可以复用，
    /// 旧凭证的版本号与复用后的槽位不匹配，不会误取消新事件。
    /// </para>
    /// <para>寿命：由调用方保存；触发或取消后仍可安全查询。结构体，不产生堆分配。</para>
    /// <para>线程：只能在创建它的主拍使用，不跨线程取消。</para>
    /// </summary>
    public readonly struct EventHandle : IEquatable<EventHandle>
    {
        /// <summary>事件所属的事件系统。为 null 表示默认凭证，不指向任何事件。</summary>
        private readonly EventSystem? _owner;

        /// <summary>槽位索引。只由 <see cref="EventSystem"/> 读取。</summary>
        internal int Index { get; }

        /// <summary>槽位版本号。槽位每次释放时自增，用来识别过期的凭证。</summary>
        internal int Version { get; }

        /// <summary>凭证指向的槽位类型。</summary>
        public EventHandleKind Kind { get; }

        /// <summary>事件的主题标签，便于诊断。</summary>
        public TagId Topic { get; }

        /// <summary>事件所属的事件系统。为 null 表示默认凭证。只由 Core 内部读取。</summary>
        internal EventSystem? Owner
        {
            get { return _owner; }
        }

        /// <summary>不指向任何事件的凭证；查询返回 false，取消是空操作。</summary>
        public static EventHandle Invalid
        {
            get { return default; }
        }

        /// <summary>是否携带一个非零版本号。触发或取消后仍可能为 true，真正的有效性由 <see cref="IsPending"/> 判断。</summary>
        public bool IsValid
        {
            get { return _owner != null && Kind != EventHandleKind.None && Version > 0; }
        }

        /// <summary>事件是否仍在等待。延迟事件到期、条件事件触发或取消后返回 false。</summary>
        public bool IsPending
        {
            get
            {
                EventSystem? owner = _owner;
                return owner != null && owner.IsPending(this);
            }
        }

        /// <summary>创建事件凭证。只由 <see cref="EventSystem"/> 调用。</summary>
        /// <param name="owner">事件所属的事件系统，不得为 null。</param>
        /// <param name="index">槽位索引，必须在有效范围内。</param>
        /// <param name="version">槽位版本号，必须大于 0。</param>
        /// <param name="kind">槽位类型，不得为 <see cref="EventHandleKind.None"/>。</param>
        /// <param name="topic">事件的主题标签。</param>
        internal EventHandle(EventSystem owner, int index, int version, EventHandleKind kind, TagId topic)
        {
            _owner = owner;
            Index = index;
            Version = version;
            Kind = kind;
            Topic = topic;
        }

        /// <summary>取消延迟或条件事件，并立即释放槽位。已触发的事件不会再被取消。</summary>
        /// <returns>本次调用真正取消了一个等待中的事件时返回 true；已触发、已取消或凭证无效返回 false。</returns>
        public bool Cancel()
        {
            EventSystem? owner = _owner;
            return owner != null && owner.Cancel(this);
        }

        /// <inheritdoc />
        public bool Equals(EventHandle other)
        {
            return ReferenceEquals(_owner, other._owner) && Index == other.Index && Version == other.Version &&
                   Kind == other.Kind;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is EventHandle other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            int ownerHash = _owner == null ? 0 : _owner.GetHashCode();
            return (((ownerHash * 397) ^ Index) * 397 ^ Version) * 397 ^ (int)Kind;
        }

        /// <summary>判断两个凭证是否指向同一个事件。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>所属系统、槽位索引、版本和类型都相同时返回 true。</returns>
        public static bool operator ==(EventHandle left, EventHandle right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个凭证是否不是同一个事件。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>两个凭证不同时返回 true。</returns>
        public static bool operator !=(EventHandle left, EventHandle right)
        {
            return !left.Equals(right);
        }
    }
}
