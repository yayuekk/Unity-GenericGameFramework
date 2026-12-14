using System;

namespace GameFramework.Timer
{
    /// <summary>
    /// 计时器句柄，位于 Core。由 <see cref="TimerSystem.Schedule(TimerType, int, ITimerListener)"/> 等重载返回，用于暂停、恢复或取消对应计时器。
    /// 槽位取消后会被复用，旧句柄携带的版本号与当前槽位不匹配，因此不会误操作新计时器。
    /// <para>
    /// 线程：在创建它的主拍使用。结构体，不产生堆分配。
    /// </para>
    /// </summary>
    public readonly struct TimerId : IEquatable<TimerId>
    {
        /// <summary>计时器槽位索引。只由 <see cref="TimerSystem"/> 读取。</summary>
        internal int Index { get; }

        /// <summary>槽位版本号。槽位每次释放时自增，用来识别过期的句柄。</summary>
        internal int Version { get; }

        /// <summary>不指向任何计时器的句柄，按句柄操作都返回 false。</summary>
        public static TimerId Invalid
        {
            get { return default; }
        }

        /// <summary>
        /// 是否携带一个非零版本号。取消后旧句柄仍可能为 true，真正的有效性由
        /// <see cref="TimerSystem"/> 校验槽位状态和版本。
        /// </summary>
        public bool IsValid
        {
            get { return Version > 0; }
        }

        /// <summary>创建计时器句柄。只由 <see cref="TimerSystem.Schedule(TimerType, int, ITimerListener)"/> 等重载调用。</summary>
        /// <param name="index">槽位索引，必须大于等于 0。</param>
        /// <param name="version">槽位版本号，必须大于 0。</param>
        internal TimerId(int index, int version)
        {
            Index = index;
            Version = version;
        }

        /// <inheritdoc />
        public bool Equals(TimerId other)
        {
            return Index == other.Index && Version == other.Version;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is TimerId other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return (Index * 397) ^ Version;
        }

        /// <summary>判断两个句柄是否指向同一个槽位的同一版本。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>索引和版本都相同时返回 true。</returns>
        public static bool operator ==(TimerId left, TimerId right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个句柄是否不同。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>索引或版本不同时返回 true。</returns>
        public static bool operator !=(TimerId left, TimerId right)
        {
            return !left.Equals(right);
        }

        /// <summary>返回诊断用的文本。属于冷路径，会分配字符串。</summary>
        /// <returns>包含槽位索引和版本号的文本。</returns>
        public override string ToString()
        {
            return "TimerId(" + Index + ", " + Version + ")";
        }
    }
}
