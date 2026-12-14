using System;

namespace GameFramework.Threading
{
    /// <summary>
    /// 任务图节点凭证，位于 Core。由 <see cref="TaskGraphSystem"/> 的提交、汇合、并行方法返回，
    /// 用于查询是否完成、以及作为后继任务的前驱。对应 UE 的 <c>FGraphEventRef</c>：它表示
    /// 「这件事做完了」这一事件，而不是任务对象本身。
    /// <para>
    /// 节点完成后槽位归还，版本号自增。旧凭证与复用同一槽位的新节点不匹配：
    /// <see cref="IsPending"/> 为 false，<see cref="IsComplete"/> 为 true，把它当作前驱时视为已满足。
    /// 凭证是结构体，不产生堆分配。
    /// </para>
    /// <para>
    /// 线程：可以跨线程查询和当作前驱传递。取消不在这一层，见后续协作式取消。
    /// </para>
    /// </summary>
    public readonly struct TaskHandle : IEquatable<TaskHandle>
    {
        /// <summary>节点所属的任务图。为 null 表示默认凭证，不指向任何节点。</summary>
        private readonly TaskGraphSystem? _owner;

        /// <summary>节点槽位索引。只由 <see cref="TaskGraphSystem"/> 读取。</summary>
        internal int Index { get; }

        /// <summary>槽位版本号。槽位每次释放时自增，用来识别过期的凭证。</summary>
        internal int Version { get; }

        /// <summary>不指向任何节点的凭证；查询返回 false，当作前驱时视为已满足。</summary>
        public static TaskHandle Invalid
        {
            get { return default; }
        }

        /// <summary>是否携带一个非零版本号。完成后仍可能为 true，真正的未完成由 <see cref="IsPending"/> 判断。</summary>
        public bool IsValid
        {
            get { return _owner != null && Version > 0; }
        }

        /// <summary>节点是否仍在等待前驱或尚未执行完。完成后、槽位复用后都返回 false。</summary>
        public bool IsPending
        {
            get
            {
                TaskGraphSystem? owner = _owner;
                return owner != null && owner.IsPending(this);
            }
        }

        /// <summary>
        /// 节点是否已经完成。无效凭证返回 false；槽位已复用视为原节点已完成，返回 true。
        /// 已经完成的凭证仍可作为新任务的前驱，图会把它当成立刻满足。
        /// </summary>
        public bool IsComplete
        {
            get
            {
                TaskGraphSystem? owner = _owner;
                return owner != null && owner.IsComplete(this);
            }
        }

        /// <summary>节点所属的任务图。为 null 表示默认凭证。只由 Core 内部读取。</summary>
        internal TaskGraphSystem? Owner
        {
            get { return _owner; }
        }

        /// <summary>创建节点凭证。只由 <see cref="TaskGraphSystem"/> 调用。</summary>
        /// <param name="owner">节点所属的任务图，不得为 null。</param>
        /// <param name="index">槽位索引，必须在有效范围内。</param>
        /// <param name="version">槽位版本号，必须大于 0。</param>
        internal TaskHandle(TaskGraphSystem owner, int index, int version)
        {
            _owner = owner;
            Index = index;
            Version = version;
        }

        /// <inheritdoc />
        public bool Equals(TaskHandle other)
        {
            return ReferenceEquals(_owner, other._owner) && Index == other.Index && Version == other.Version;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is TaskHandle other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            int ownerHash = _owner == null ? 0 : _owner.GetHashCode();
            return ((ownerHash * 397) ^ Index) * 397 ^ Version;
        }

        /// <summary>判断两个凭证是否指向同一个节点。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>所属系统、槽位索引和版本都相同时返回 true。</returns>
        public static bool operator ==(TaskHandle left, TaskHandle right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个凭证是否不是同一个节点。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>两个凭证不同时返回 true。</returns>
        public static bool operator !=(TaskHandle left, TaskHandle right)
        {
            return !left.Equals(right);
        }

        /// <summary>返回诊断用的文本。属于冷路径，会分配字符串。</summary>
        /// <returns>包含槽位索引和版本号的文本。</returns>
        public override string ToString()
        {
            return "TaskHandle(" + Index + ", " + Version + ")";
        }
    }
}
