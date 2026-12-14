namespace GameFramework.Net
{
    /// <summary>
    /// KCP 待发送 ACK 队列，位于 Core.Net。记录序列号和收到时刻，下一次 Flush 时批量编码。
    /// 容量固定，满了以后丢弃新 ACK，依靠对端重传恢复。
    /// <para>
    /// 寿命与分配：两个固定数组在构造时一次分配，属于启动期长生命；入队和清空不分配。
    /// </para>
    /// </summary>
    internal sealed class KcpAckList
    {
        /// <summary>固定容量，默认 512，足够覆盖 128 的接收窗口在多个数据报里的累积。</summary>
        internal const int Capacity = 512;

        /// <summary>确认的序列号。</summary>
        private readonly uint[] _sn;

        /// <summary>收到该段时的毫秒时间。</summary>
        private readonly uint[] _ts;

        /// <summary>当前有效条目数。</summary>
        private int _count;

        /// <summary>创建固定容量的 ACK 队列。构造属于启动期分配。</summary>
        internal KcpAckList()
        {
            _sn = new uint[Capacity];
            _ts = new uint[Capacity];
        }

        /// <summary>当前条目数。</summary>
        internal int Count
        {
            get { return _count; }
        }

        /// <summary>读取指定下标的序列号。</summary>
        /// <param name="index">下标，必须小于 <see cref="Count"/>。</param>
        /// <returns>序列号。</returns>
        internal uint SnAt(int index)
        {
            return _sn[index];
        }

        /// <summary>读取指定下标的收到时刻。</summary>
        /// <param name="index">下标，必须小于 <see cref="Count"/>。</param>
        /// <returns>毫秒时间。</returns>
        internal uint TsAt(int index)
        {
            return _ts[index];
        }

        /// <summary>追加一个 ACK；队列已满时忽略，返回 false。</summary>
        /// <param name="sn">确认的序列号。</param>
        /// <param name="ts">收到该段时的毫秒时间。</param>
        /// <returns>入队成功返回 true。</returns>
        internal bool Push(uint sn, uint ts)
        {
            if (_count >= Capacity)
            {
                return false;
            }

            _sn[_count] = sn;
            _ts[_count] = ts;
            _count++;
            return true;
        }

        /// <summary>清空全部条目。</summary>
        internal void Clear()
        {
            _count = 0;
        }
    }
}
