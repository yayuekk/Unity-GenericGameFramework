using System;

namespace GameFramework.Net
{
    /// <summary>
    /// RPC 方法编号，位于 Core.Net。内部是 32 位方法路径的稳定哈希，客户端和服务器只要注册同一个
    /// 路径 <c>/package.Service/Method</c> 就得到同一个编号，不依赖注册顺序，也不需要生成代码。
    /// <para>
    /// 层：Core.Net 的值类型。协议号、调用号和超时都按值传递，不装箱。
    /// </para>
    /// <para>
    /// 寿命与分配：只读结构体，不分配。0 固定表示无效编号，注册和发送都拒绝。
    /// </para>
    /// </summary>
    public readonly struct RpcMethodId : IEquatable<RpcMethodId>
    {
        /// <summary>无效方法编号，值为 0。</summary>
        public static RpcMethodId Invalid
        {
            get { return default; }
        }

        /// <summary>
        /// 用给定的 32 位编号创建方法标识。业务一般通过 <see cref="RpcMethodRegistry.Register(string)"/>
        /// 从路径得到编号，只有需要跨语言约定固定编号时才直接构造。
        /// </summary>
        /// <param name="value">方法编号，必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> 小于等于 0。</exception>
        public RpcMethodId(int value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "RPC 方法编号必须大于 0。");
            }

            Value = value;
        }

        /// <summary>32 位方法编号，0 表示无效。</summary>
        public int Value { get; }

        /// <summary>是否是有效编号。</summary>
        public bool IsValid
        {
            get { return Value > 0; }
        }

        /// <summary>和另一个方法编号比较。</summary>
        /// <param name="other">另一个编号。</param>
        /// <returns>编号相同时返回 true。</returns>
        public bool Equals(RpcMethodId other)
        {
            return Value == other.Value;
        }

        /// <summary>和任意对象比较，只有装箱的 <see cref="RpcMethodId"/> 才可能相等。</summary>
        /// <param name="obj">待比较对象，可为 null。</param>
        /// <returns>类型和编号都相同时返回 true。</returns>
        public override bool Equals(object? obj)
        {
            return obj is RpcMethodId other && Equals(other);
        }

        /// <summary>返回编号的哈希值。</summary>
        /// <returns>编号本身。</returns>
        public override int GetHashCode()
        {
            return Value;
        }

        /// <summary>返回便于日志阅读的文本。</summary>
        /// <returns>形如 <c>RpcMethodId(123)</c> 的字符串；调用方在热路径不要使用。</returns>
        public override string ToString()
        {
            return "RpcMethodId(" + Value + ")";
        }

        /// <summary>比较两个编号是否相等。</summary>
        /// <param name="left">左值。</param>
        /// <param name="right">右值。</param>
        /// <returns>相等返回 true。</returns>
        public static bool operator ==(RpcMethodId left, RpcMethodId right)
        {
            return left.Value == right.Value;
        }

        /// <summary>比较两个编号是否不相等。</summary>
        /// <param name="left">左值。</param>
        /// <param name="right">右值。</param>
        /// <returns>不相等返回 true。</returns>
        public static bool operator !=(RpcMethodId left, RpcMethodId right)
        {
            return left.Value != right.Value;
        }
    }
}
