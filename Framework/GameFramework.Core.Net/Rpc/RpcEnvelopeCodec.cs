using System;
using System.Text;

namespace GameFramework.Net
{
    /// <summary>
    /// RPC 信封的 Protobuf 线格式编解码器，位于 Core.Net。所有 RPC 帧共用
    /// <see cref="RpcProtocol.MessageId"/>，消息体是「信封 + 可选业务负载」；
    /// 信封字段号固定为 1 到 8，未知字段解码时跳过，便于以后加字段而不破坏旧端。
    /// <para>
    /// 层：Core.Net 的编解码原语。客户端和服务器共用同一份编码规则，线格式与标准 Protobuf 兼容，
    /// 服务器可以用任何 Protobuf 实现解析同一条信封。
    /// </para>
    /// <para>
    /// 寿命与分配：<see cref="TryWrite"/> 只写调用方提供的 <see cref="Span{T}"/>，零分配；
    /// <see cref="TryRead"/> 返回 ref struct 视图，零分配；只有 <see cref="RpcEnvelope.StatusMessage"/>
    /// 非空时编码会做一次 UTF-8 长度计算，属于错误路径。
    /// </para>
    /// <para>
    /// 线程：无共享状态，任意线程可调用。发送缓冲由调用方自己持有和归还。
    /// </para>
    /// </summary>
    public static class RpcEnvelopeCodec
    {
        /// <summary>
        /// 计算一条信封加负载编码后的字节数，用来租用恰好大小的发送缓冲。纯计算，不分配。
        /// </summary>
        /// <param name="envelope">信封描述，不得包含非法值。</param>
        /// <param name="payloadLength">业务负载字节数，不能为负数。</param>
        /// <returns>编码后的完整字节数；参数非法时返回 0。</returns>
        public static int GetEncodedLength(in RpcEnvelope envelope, int payloadLength)
        {
            if (payloadLength < 0 || envelope.CallId <= 0 || !envelope.Method.IsValid)
            {
                return 0;
            }

            if (envelope.Kind == RpcKind.Invalid || !IsKnownKind(envelope.Kind) || !AreFlagsValid(envelope.Flags))
            {
                return 0;
            }

            if (envelope.Status < RpcStatus.Ok || envelope.Status > RpcStatus.Unauthenticated)
            {
                return 0;
            }

            if ((payloadLength > 0) && (envelope.Kind != RpcKind.Request && envelope.Kind != RpcKind.Response))
            {
                return 0;
            }

            int length = 0;
            length += TagSize(RpcProtocol.CallIdField) + ProtoWriter.GetVarintSize((ulong)envelope.CallId);
            length += TagSize(RpcProtocol.MethodField) + ProtoWriter.GetVarintSize((ulong)envelope.Method.Value);
            length += TagSize(RpcProtocol.KindField) + ProtoWriter.GetVarintSize((ulong)(byte)envelope.Kind);
            length += TagSize(RpcProtocol.FlagsField) + ProtoWriter.GetVarintSize((ulong)(byte)envelope.Flags);
            length += TagSize(RpcProtocol.StatusField) + ProtoWriter.GetVarintSize((ulong)(int)envelope.Status);

            int statusBytes = GetStatusMessageByteCount(envelope.StatusMessage);
            if (statusBytes > 0)
            {
                if (statusBytes > RpcProtocol.MaxStatusMessageBytes)
                {
                    return 0;
                }

                length += TagSize(RpcProtocol.StatusMessageField) +
                          ProtoWriter.GetVarintSize((ulong)statusBytes) + statusBytes;
            }

            if (payloadLength > 0)
            {
                length += TagSize(RpcProtocol.PayloadField) +
                          ProtoWriter.GetVarintSize((ulong)payloadLength) + payloadLength;
            }

            if (envelope.TimeoutMilliseconds > 0)
            {
                length += TagSize(RpcProtocol.TimeoutField) +
                          ProtoWriter.GetVarintSize(envelope.TimeoutMilliseconds);
            }

            return length;
        }

        /// <summary>
        /// 把信封和负载写进调用方提供的缓冲。空间不足或参数非法时返回 false，不写半条消息。
        /// 热路径，零分配。
        /// </summary>
        /// <param name="destination">目标缓冲，由调用方持有，长度至少是 <see cref="GetEncodedLength"/> 的结果。</param>
        /// <param name="envelope">信封描述。</param>
        /// <param name="payload">业务负载，可为空；调用方保留所有权，本方法只读取。</param>
        /// <param name="written">写入的字节数；失败时为 0。</param>
        /// <returns>写入成功返回 true。</returns>
        public static bool TryWrite(Span<byte> destination, in RpcEnvelope envelope, ReadOnlySpan<byte> payload, out int written)
        {
            written = 0;
            int required = GetEncodedLength(envelope, payload.Length);
            if (required <= 0 || destination.Length < required)
            {
                return false;
            }

            ProtoWriter writer = new ProtoWriter(destination);
            if (!writer.TryWriteUInt64(RpcProtocol.CallIdField, (ulong)envelope.CallId) ||
                !writer.TryWriteUInt32(RpcProtocol.MethodField, (uint)envelope.Method.Value) ||
                !writer.TryWriteUInt32(RpcProtocol.KindField, (uint)(byte)envelope.Kind) ||
                !writer.TryWriteUInt32(RpcProtocol.FlagsField, (uint)(byte)envelope.Flags) ||
                !writer.TryWriteInt32(RpcProtocol.StatusField, (int)envelope.Status))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(envelope.StatusMessage) &&
                !writer.TryWriteString(RpcProtocol.StatusMessageField, envelope.StatusMessage))
            {
                return false;
            }

            if (payload.Length > 0 && !writer.TryWriteBytes(RpcProtocol.PayloadField, payload))
            {
                return false;
            }

            if (envelope.TimeoutMilliseconds > 0 &&
                !writer.TryWriteUInt32(RpcProtocol.TimeoutField, envelope.TimeoutMilliseconds))
            {
                return false;
            }

            if (writer.Position != required)
            {
                return false;
            }

            written = writer.Position;
            return true;
        }

        /// <summary>
        /// 从消息体解码一条信封视图。格式非法、必填字段缺失或取值越界时返回 false。
        /// 热路径，零分配。
        /// </summary>
        /// <param name="source">完整的 RPC 消息体，只在本次调用和返回的视图生命周期内有效。</param>
        /// <param name="view">解码结果；失败时为默认视图。</param>
        /// <returns>解码成功返回 true。</returns>
        public static bool TryRead(ReadOnlySpan<byte> source, out RpcEnvelopeView view)
        {
            view = default;
            if (source.Length == 0)
            {
                return false;
            }

            long callId = 0;
            int methodValue = 0;
            int kindValue = 0;
            int flagsValue = 0;
            int statusValue = 0;
            uint timeout = 0;
            ReadOnlySpan<byte> statusMessage = default;
            ReadOnlySpan<byte> payload = default;

            ProtoReader reader = new ProtoReader(source);
            while (!reader.IsAtEnd)
            {
                if (!reader.TryReadTag(out int field, out ProtoWireType wireType))
                {
                    return false;
                }

                switch (field)
                {
                    case RpcProtocol.CallIdField:
                        if (wireType != ProtoWireType.Varint || !reader.TryReadUInt64(out ulong rawCallId) ||
                            rawCallId == 0 || rawCallId > long.MaxValue)
                        {
                            return false;
                        }

                        callId = (long)rawCallId;
                        break;

                    case RpcProtocol.MethodField:
                        if (wireType != ProtoWireType.Varint || !reader.TryReadUInt32(out uint rawMethod) ||
                            rawMethod == 0 || rawMethod > int.MaxValue)
                        {
                            return false;
                        }

                        methodValue = (int)rawMethod;
                        break;

                    case RpcProtocol.KindField:
                        if (wireType != ProtoWireType.Varint || !reader.TryReadInt32(out kindValue) || !IsKnownKind((RpcKind)kindValue))
                        {
                            return false;
                        }

                        break;

                    case RpcProtocol.FlagsField:
                        if (wireType != ProtoWireType.Varint || !reader.TryReadInt32(out flagsValue) ||
                            !AreFlagsValid((RpcFlags)(byte)flagsValue))
                        {
                            return false;
                        }

                        break;

                    case RpcProtocol.StatusField:
                        if (wireType != ProtoWireType.Varint || !reader.TryReadInt32(out statusValue) ||
                            statusValue < (int)RpcStatus.Ok || statusValue > (int)RpcStatus.Unauthenticated)
                        {
                            return false;
                        }

                        break;

                    case RpcProtocol.StatusMessageField:
                        if (wireType != ProtoWireType.LengthDelimited ||
                            !reader.TryReadLengthDelimited(out statusMessage) ||
                            statusMessage.Length > RpcProtocol.MaxStatusMessageBytes)
                        {
                            return false;
                        }

                        break;

                    case RpcProtocol.PayloadField:
                        if (wireType != ProtoWireType.LengthDelimited ||
                            !reader.TryReadLengthDelimited(out payload))
                        {
                            return false;
                        }

                        break;

                    case RpcProtocol.TimeoutField:
                        if (wireType != ProtoWireType.Varint || !reader.TryReadUInt32(out timeout))
                        {
                            return false;
                        }

                        break;

                    default:
                        if (!reader.TrySkipField(wireType))
                        {
                            return false;
                        }

                        break;
                }
            }

            RpcKind kind = (RpcKind)kindValue;
            if (callId == 0 || methodValue == 0 || !IsKnownKind(kind))
            {
                return false;
            }

            if (payload.Length > 0 && kind != RpcKind.Request && kind != RpcKind.Response)
            {
                return false;
            }

            view = new RpcEnvelopeView(
                callId,
                new RpcMethodId(methodValue),
                kind,
                (RpcFlags)(byte)flagsValue,
                (RpcStatus)statusValue,
                timeout,
                statusMessage,
                payload);
            return true;
        }

        /// <summary>判断信封类型是否是线格式定义的值。纯计算。</summary>
        /// <param name="kind">信封类型。</param>
        /// <returns>已知类型返回 true。</returns>
        private static bool IsKnownKind(RpcKind kind)
        {
            return kind == RpcKind.Request ||
                   kind == RpcKind.Response ||
                   kind == RpcKind.End ||
                   kind == RpcKind.Cancel ||
                   kind == RpcKind.HalfClose;
        }

        /// <summary>判断标志位是否只包含已定义的位。纯计算。</summary>
        /// <param name="flags">标志位。</param>
        /// <returns>没有未知位时返回 true。</returns>
        private static bool AreFlagsValid(RpcFlags flags)
        {
            return ((byte)flags & ~(byte)RpcFlags.EndStream) == 0;
        }

        /// <summary>计算状态说明的 UTF-8 字节数，null 和空字符串都按 0。纯计算。</summary>
        /// <param name="message">状态说明，可为 null。</param>
        /// <returns>UTF-8 字节数。</returns>
        private static int GetStatusMessageByteCount(string? message)
        {
            return string.IsNullOrEmpty(message) ? 0 : Encoding.UTF8.GetByteCount(message);
        }

        /// <summary>读取字段标签的字节数，字段号固定为 1 到 8。纯计算。</summary>
        /// <param name="fieldNumber">字段号。</param>
        /// <returns>标签字节数。</returns>
        private static int TagSize(int fieldNumber)
        {
            return ProtoWriter.GetTagSize(fieldNumber);
        }
    }
}
