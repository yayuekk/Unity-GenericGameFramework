using System;
using System.Buffers.Binary;

namespace GameFramework.Net
{
    /// <summary>
    /// 帧编码器，位于 Core.Net。把协议号、消息体写成
    /// HeaderLength + MessageId + BodyLength + Checksum + Body 的字节序列；
    /// 需要压缩或批量时改写成 16 字节扩展头，追加 Flags + Reserved + OriginalLength。
    /// <para>
    /// 寿命与分配：只写入调用方提供的 <see cref="Span{T}"/>，不分配。发送路径从池里取缓冲区后调用本类型。
    /// </para>
    /// </summary>
    public static class NetFrameWriter
    {
        /// <summary>按消息体长度计算整帧长度。</summary>
        /// <param name="bodyLength">消息体字节数，必须大于等于 0。</param>
        /// <returns>整帧字节数，包含 10 字节头。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="bodyLength"/> 为负数。</exception>
        public static int GetFrameLength(int bodyLength)
        {
            if (bodyLength < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(bodyLength), "消息体长度不能为负数。");
            }

            return NetProtocol.HeaderLength + bodyLength;
        }

        /// <summary>
        /// 按消息体长度计算带扩展帧头的整帧长度，压缩和批量帧使用。
        /// </summary>
        /// <param name="bodyLength">帧体字节数，必须大于等于 0。</param>
        /// <returns>整帧字节数，包含 16 字节头。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="bodyLength"/> 为负数。</exception>
        public static int GetExtendedFrameLength(int bodyLength)
        {
            if (bodyLength < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(bodyLength), "消息体长度不能为负数。");
            }

            return NetProtocol.ExtendedHeaderLength + bodyLength;
        }

        /// <summary>
        /// 按帧体长度计算整帧长度上界，压缩可能让帧体略微变大，调用方按它租缓冲最稳妥。
        /// </summary>
        /// <param name="bodyLength">帧体字节数，必须大于等于 0。</param>
        /// <returns>包含扩展帧头的帧长度上界。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="bodyLength"/> 为负数。</exception>
        public static int GetMaxFrameLength(int bodyLength)
        {
            return GetExtendedFrameLength(bodyLength);
        }

        /// <summary>
        /// 把一帧写入目标缓冲区。协议号为 0、目标缓冲区不够长或消息体过长时返回 false，不写入部分数据。
        /// </summary>
        /// <param name="destination">目标缓冲区，长度必须至少是 <see cref="GetFrameLength(int)"/> 的结果。</param>
        /// <param name="messageId">协议号，不能为 0。</param>
        /// <param name="body">消息体，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>写入成功返回 true；参数不合法或目标缓冲区不足返回 false。</returns>
        public static bool TryWrite(Span<byte> destination, ushort messageId, ReadOnlySpan<byte> body)
        {
            if (messageId == NetProtocol.InvalidMessageId)
            {
                return false;
            }

            int frameLength;
            try
            {
                frameLength = checked(NetProtocol.HeaderLength + body.Length);
            }
            catch (OverflowException)
            {
                return false;
            }

            if (destination.Length < frameLength)
            {
                return false;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(destination, NetProtocol.HeaderLength);
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(2), messageId);
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(4), body.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(
                destination.Slice(8),
                NetChecksum.Compute(messageId, body));
            body.CopyTo(destination.Slice(NetProtocol.HeaderLength));
            return true;
        }

        /// <summary>
        /// 把一帧连同扩展帧头写入目标缓冲区。压缩帧把原始长度写进扩展头，
        /// 批量帧的协议号必须是 <see cref="NetProtocol.BatchMessageId"/>。
        /// 校验和按实际发出去的帧体计算，解压前就能校验。
        /// </summary>
        /// <param name="destination">目标缓冲区，长度必须至少是 <see cref="GetExtendedFrameLength(int)"/> 的结果。</param>
        /// <param name="messageId">协议号，不能为 0。批量帧使用保留协议号。</param>
        /// <param name="flags">压缩、批量标志，至少置一位，不能含未定义位；没有标志时用普通帧。</param>
        /// <param name="originalLength">压缩前的帧体长度；没有压缩时等于帧体长度，必须大于等于 0。</param>
        /// <param name="body">实际发出去的帧体，可为空。调用方保留所有权，本方法只读取。</param>
        /// <returns>写入成功返回 true；参数不合法或目标缓冲区不足返回 false。</returns>
        public static bool TryWriteExtended(
            Span<byte> destination,
            ushort messageId,
            NetFrameFlags flags,
            int originalLength,
            ReadOnlySpan<byte> body)
        {
            if (messageId == NetProtocol.InvalidMessageId || originalLength < 0)
            {
                return false;
            }

            if (flags == NetFrameFlags.None ||
                (flags & ~(NetFrameFlags.Compressed | NetFrameFlags.Batched)) != 0)
            {
                return false;
            }

            int frameLength;
            try
            {
                frameLength = checked(NetProtocol.ExtendedHeaderLength + body.Length);
            }
            catch (OverflowException)
            {
                return false;
            }

            if (destination.Length < frameLength)
            {
                return false;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(destination, NetProtocol.ExtendedHeaderLength);
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(2), messageId);
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(4), body.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(
                destination.Slice(8),
                NetChecksum.Compute(messageId, body));
            destination[NetProtocol.FlagsOffset] = (byte)flags;
            destination[NetProtocol.FlagsOffset + 1] = 0;
            BinaryPrimitives.WriteInt32LittleEndian(
                destination.Slice(NetProtocol.OriginalLengthOffset, 4),
                originalLength);
            body.CopyTo(destination.Slice(NetProtocol.ExtendedHeaderLength));
            return true;
        }

        /// <summary>
        /// 按帧格式计算校验和并返回整帧长度。调用方已经用 <see cref="TryWrite"/> 写入时不需要再调用。
        /// </summary>
        /// <param name="messageId">协议号。</param>
        /// <param name="body">消息体，可为空。</param>
        /// <param name="frameLength">整帧长度。</param>
        /// <param name="checksum">计算出的校验和。</param>
        /// <returns>协议号有效且长度没有溢出时返回 true。</returns>
        public static bool TryMeasure(ushort messageId, ReadOnlySpan<byte> body, out int frameLength, out ushort checksum)
        {
            frameLength = 0;
            checksum = 0;
            if (messageId == NetProtocol.InvalidMessageId)
            {
                return false;
            }

            try
            {
                frameLength = checked(NetProtocol.HeaderLength + body.Length);
            }
            catch (OverflowException)
            {
                return false;
            }

            checksum = NetChecksum.Compute(messageId, body);
            return true;
        }
    }
}
