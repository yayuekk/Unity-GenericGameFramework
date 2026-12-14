using System;

namespace GameFramework.Net
{
    /// <summary>
    /// 消息校验和，位于 Core.Net。算法固定：先把 MessageId 的低字节和高字节 XOR，
    /// 再依次 XOR 消息体的每个字节，结果只占低 8 位，写进 2 字节字段时高字节为 0。
    /// <para>
    /// 寿命与分配：纯计算，不分配。
    /// </para>
    /// </summary>
    public static class NetChecksum
    {
        /// <summary>
        /// 计算一帧的校验和。只覆盖 MessageId 和 Body，不覆盖 HeaderLength、BodyLength。
        /// </summary>
        /// <param name="messageId">协议号。</param>
        /// <param name="body">消息体，可为空。</param>
        /// <returns>0 到 255 的校验值。</returns>
        public static ushort Compute(ushort messageId, ReadOnlySpan<byte> body)
        {
            int value = (byte)messageId ^ (byte)(messageId >> 8);
            for (int i = 0; i < body.Length; i++)
            {
                value ^= body[i];
            }

            return (ushort)(value & 0xFF);
        }
    }
}
