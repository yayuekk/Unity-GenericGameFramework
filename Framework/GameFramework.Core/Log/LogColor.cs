using System;
using System.Globalization;

namespace GameFramework.Logging
{
    /// <summary>
    /// 日志颜色，位于 Core。只保存 RGBA 字节，不引用 <c>UnityEngine.Color</c>。
    /// 值类型，随 <see cref="LogRecord"/> 放在栈上，不产生堆分配。
    /// 控制台附加器把它转成 ANSI 24 位颜色，Unity 附加器把它转成富文本用的十六进制文本。
    /// </summary>
    public readonly struct LogColor : IEquatable<LogColor>
    {
        /// <summary>红色分量，0 到 255。</summary>
        public byte R { get; }

        /// <summary>绿色分量，0 到 255。</summary>
        public byte G { get; }

        /// <summary>蓝色分量，0 到 255。</summary>
        public byte B { get; }

        /// <summary>透明度，0 到 255。控制台和 Unity 控制台通常忽略该值。</summary>
        public byte A { get; }

        /// <summary>
        /// 创建一个不透明颜色。
        /// </summary>
        /// <param name="r">红色分量，0 到 255。</param>
        /// <param name="g">绿色分量，0 到 255。</param>
        /// <param name="b">蓝色分量，0 到 255。</param>
        public LogColor(byte r, byte g, byte b)
            : this(r, g, b, 255)
        {
        }

        /// <summary>
        /// 创建一个带透明度的颜色。
        /// </summary>
        /// <param name="r">红色分量，0 到 255。</param>
        /// <param name="g">绿色分量，0 到 255。</param>
        /// <param name="b">蓝色分量，0 到 255。</param>
        /// <param name="a">透明度，0 到 255。</param>
        public LogColor(byte r, byte g, byte b, byte a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        /// <summary>
        /// 把颜色打包成 0xRRGGBBAA，供渲染或序列化使用。
        /// </summary>
        /// <returns>按 RGBA 顺序排列的 32 位值。</returns>
        public uint ToRgba32()
        {
            return ((uint)R << 24) | ((uint)G << 16) | ((uint)B << 8) | A;
        }

        /// <summary>
        /// 比较两个颜色是否完全相同。
        /// </summary>
        /// <param name="other">要比较的颜色。</param>
        /// <returns>四个分量都相等时返回 true。</returns>
        public bool Equals(LogColor other)
        {
            return R == other.R && G == other.G && B == other.B && A == other.A;
        }

        /// <summary>
        /// 比较本颜色与任意对象。对象不是 <see cref="LogColor"/> 时返回 false。
        /// </summary>
        /// <param name="obj">要比较的对象。</param>
        /// <returns>类型和分量都相同时返回 true。</returns>
        public override bool Equals(object? obj)
        {
            return obj is LogColor other && Equals(other);
        }

        /// <summary>
        /// 计算四个分量的哈希值。只在诊断和测试里使用，不进入热路径。
        /// </summary>
        /// <returns>由 RGBA 分量组成的哈希值。</returns>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = R;
                hash = (hash * 397) ^ G;
                hash = (hash * 397) ^ B;
                hash = (hash * 397) ^ A;
                return hash;
            }
        }

        /// <summary>
        /// 输出 #RRGGBBAA 文本。只在诊断和日志里使用，会产生字符串分配。
        /// </summary>
        /// <returns>十六进制颜色文本。</returns>
        public override string ToString()
        {
            return string.Concat(
                "#",
                R.ToString("X2", CultureInfo.InvariantCulture),
                G.ToString("X2", CultureInfo.InvariantCulture),
                B.ToString("X2", CultureInfo.InvariantCulture),
                A.ToString("X2", CultureInfo.InvariantCulture));
        }

        /// <summary>判断两个颜色是否相等。</summary>
        /// <param name="left">左值。</param>
        /// <param name="right">右值。</param>
        /// <returns>四个分量都相等时返回 true。</returns>
        public static bool operator ==(LogColor left, LogColor right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个颜色是否不相等。</summary>
        /// <param name="left">左值。</param>
        /// <param name="right">右值。</param>
        /// <returns>任一分量不同时返回 true。</returns>
        public static bool operator !=(LogColor left, LogColor right)
        {
            return !left.Equals(right);
        }
    }
}
