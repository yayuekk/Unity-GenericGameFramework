using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 网络帧体压缩器端口，位于 Core.Net。通道在帧体达到阈值后调用它压缩，
    /// 解码器在收到带压缩标志的帧时调用它解压；不关心具体算法，也不关心帧头。
    /// <para>
    /// 层：Core.Net 的传输优化端口。默认实现是 <see cref="NetLz4Compressor"/>，
    /// 上层可以换成自己实现的压缩器，不需要改通道和解码器。
    /// </para>
    /// <para>
    /// 寿命与分配：实现由通道持有，构造属于启动期分配；<see cref="TryCompress"/> 和
    /// <see cref="TryDecompress"/> 只读写调用方提供的 span，不能在热路径分配。
    /// </para>
    /// <para>
    /// 线程：<see cref="TryDecompress"/> 必须是无状态的，可以被多个解析线程同时调用；
    /// <see cref="TryCompress"/> 只由通道内部串行调用，可以有实例状态。
    /// </para>
    /// </summary>
    public interface INetCompressor
    {
        /// <summary>压缩器名字，只用于诊断和日志。</summary>
        string Name { get; }

        /// <summary>
        /// 计算压缩输出的上界。调用方按这个值准备目标缓冲，任何输入都不会写出更多字节。
        /// </summary>
        /// <param name="sourceLength">输入字节数，必须大于等于 0。</param>
        /// <returns>压缩输出可能达到的最大字节数。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="sourceLength"/> 为负数。</exception>
        int MaxCompressedLength(int sourceLength);

        /// <summary>
        /// 压缩一段字节。压不小或目标缓冲不足时返回 false，调用方应改发原始帧。
        /// 失败时 <paramref name="written"/> 为 0，目标缓冲内容未定义。
        /// </summary>
        /// <param name="source">原始字节，调用方保留所有权。</param>
        /// <param name="destination">目标缓冲，长度必须至少是 <see cref="MaxCompressedLength"/> 的结果。</param>
        /// <param name="written">压缩后的字节数；失败时为 0。</param>
        /// <returns>压缩成功且比原始字节更短时返回 true。</returns>
        bool TryCompress(ReadOnlySpan<byte> source, Span<byte> destination, out int written);

        /// <summary>
        /// 解压一段字节。输入非法、截断、偏移越界或目标缓冲不足时返回 false，不抛异常；
        /// 本方法必须无状态，可以被多个线程同时调用。
        /// </summary>
        /// <param name="source">压缩字节，调用方保留所有权。</param>
        /// <param name="destination">目标缓冲，长度按帧头记录的解压后长度准备。</param>
        /// <param name="written">解压后的字节数；失败时为 0。</param>
        /// <returns>完整解压成功返回 true。</returns>
        bool TryDecompress(ReadOnlySpan<byte> source, Span<byte> destination, out int written);
    }
}
