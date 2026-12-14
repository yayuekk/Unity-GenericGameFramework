using System;

namespace GameFramework.Pool
{
    /// <summary>
    /// 对象池的标识，位于 Core。由条目类型和调用方自定义的整数变体组成：同一个类型可以按变体拆成多个独立池，
    /// 例如不同配置的对象、不同预制体或不同容量的集合。键是值类型，作为字典键不装箱。
    /// <para>
    /// 所有权：由调用方按值传递，池管理器保存一份副本；本结构不持有任何可释放资源。
    /// 分配：构造、比较和取哈希都不分配；<see cref="ToString"/> 是诊断用冷路径，会分配字符串。
    /// </para>
    /// <para>线程：只允许主拍使用，没有锁。</para>
    /// </summary>
    public readonly struct PoolKey : IEquatable<PoolKey>
    {
        /// <summary>
        /// 创建对象池标识。
        /// </summary>
        /// <param name="itemType">池中条目的类型，不得为 null。管理器按它区分不同对象池。</param>
        /// <param name="variant">同一类型下的变体编号，由调用方约定；默认 0 表示该类型的默认池。</param>
        /// <exception cref="ArgumentNullException"><paramref name="itemType"/> 为 null。</exception>
        public PoolKey(Type itemType, int variant)
        {
            if (itemType == null)
            {
                throw new ArgumentNullException(nameof(itemType));
            }

            ItemType = itemType;
            Variant = variant;
        }

        /// <summary>池中条目的类型。默认结构体里为 null，表示这个键没有被初始化。</summary>
        public Type ItemType { get; }

        /// <summary>同一类型下的变体编号，由调用方约定。默认池使用 0。</summary>
        public int Variant { get; }

        /// <summary>键是否已经用类型初始化。默认结构体返回 false。</summary>
        public bool IsValid
        {
            get { return ItemType != null; }
        }

        /// <summary>
        /// 为条目类型创建默认变体或指定变体的键。属于冷路径，不分配。
        /// </summary>
        /// <typeparam name="T">池中条目的类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>对应类型和变体的键。</returns>
        public static PoolKey For<T>(int variant = 0)
        {
            return new PoolKey(typeof(T), variant);
        }

        /// <summary>判断两个键是否指向同一个池：类型和变体都相同。</summary>
        /// <param name="other">另一个键。</param>
        /// <returns>类型和变体都相同时返回 true。</returns>
        public bool Equals(PoolKey other)
        {
            return ReferenceEquals(ItemType, other.ItemType) && Variant == other.Variant;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is PoolKey other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                return (ItemType == null ? 0 : ItemType.GetHashCode() * 397) ^ Variant;
            }
        }

        /// <summary>
        /// 输出便于排查的文本。属于诊断冷路径，会分配字符串，不得放进热路径。
        /// </summary>
        /// <returns>形如「类型全名#变体」的字符串；未初始化的键输出空类型名。</returns>
        public override string ToString()
        {
            string typeName = ItemType == null ? "<invalid>" : ItemType.FullName ?? ItemType.Name;
            return typeName + "#" + Variant;
        }

        /// <summary>判断两个键是否相等。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>类型和变体都相同时返回 true。</returns>
        public static bool operator ==(PoolKey left, PoolKey right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个键是否不相等。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>类型或变体有一个不同时返回 true。</returns>
        public static bool operator !=(PoolKey left, PoolKey right)
        {
            return !left.Equals(right);
        }
    }
}
