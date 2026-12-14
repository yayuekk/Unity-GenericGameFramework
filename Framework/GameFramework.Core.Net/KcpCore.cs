using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace GameFramework.Net
{
    /// <summary>
    /// 自研 KCP 协议核心，位于 Core.Net。在 UDP 之上提供可靠、有序、分片重组和窗口控制，
    /// 不引用 kcp2k 或其它第三方移植，只使用 BCL。
    /// <para>
    /// 层：Core.Net 的算法原语。它不知道 Socket、线程和业务；输出交给 <see cref="IKcpOutput"/>，
    /// 上层用 <see cref="KcpChannel"/> 接入 UDP，服务器也可以直接复用本类型。
    /// </para>
    /// <para>
    /// 寿命与分配：发送队列、接收队列、重传窗口、ACK 数组、段对象池和输出缓冲在构造时一次分配，
    /// 属于启动期长生命。段对象复用；消息体段在进入重传队列时从 <see cref="ArrayPool{T}.Shared"/> 借入，
    /// 被确认或释放时归还。正常收发不分配，窗口突发时可能向数组池借更大的缓冲。
    /// </para>
    /// <para>
    /// 线程：本类型不是线程安全的。调用方必须用同一把锁包住 <see cref="Send"/>、<see cref="Input"/>、
    /// <see cref="Update"/>、<see cref="PeekSize"/> 和 <see cref="Receive"/>；<see cref="KcpChannel"/> 已这样做。
    /// </para>
    /// </summary>
    public sealed class KcpCore : IDisposable
    {
        /// <summary>KCP 段头长度。</summary>
        public const int Overhead = 24;

        /// <summary>PUSH 命令字。</summary>
        private const byte CmdPush = 81;

        /// <summary>ACK 命令字。</summary>
        private const byte CmdAck = 82;

        /// <summary>窗口探测命令字。</summary>
        private const byte CmdWask = 83;

        /// <summary>窗口回应命令字。</summary>
        private const byte CmdWins = 84;

        /// <summary>请求探测对端窗口。</summary>
        private const byte AskSend = 1;

        /// <summary>回应窗口探测。</summary>
        private const byte AskTell = 2;

        /// <summary>默认发送窗口，单位是段。</summary>
        private const int WndSnd = 32;

        /// <summary>默认接收窗口，单位是段。</summary>
        private const int WndRcv = 128;

        /// <summary>默认 MTU。</summary>
        private const int MtuDef = 1400;

        /// <summary>默认刷新间隔，毫秒。</summary>
        private const int IntervalDef = 100;

        /// <summary>最大重传次数，超过判定连接已死。</summary>
        private const int DeadLink = 20;

        /// <summary>慢启动初始阈值。</summary>
        private const int ThreshInit = 2;

        /// <summary>慢启动最小阈值。</summary>
        private const int ThreshMin = 2;

        /// <summary>窗口探测初始等待，毫秒。</summary>
        private const int ProbeInit = 7000;

        /// <summary>窗口探测最大等待，毫秒。</summary>
        private const int ProbeLimit = 120000;

        /// <summary>快速重传默认跳过的 ACK 数。</summary>
        private const int FastAckLimit = 5;

        /// <summary>不启用 nodelay 时的最小重传超时，毫秒。</summary>
        private const int RtoMin = 100;

        /// <summary>启用 nodelay 时的最小重传超时，毫秒。</summary>
        private const int RtoNdl = 30;

        /// <summary>初始重传超时，毫秒。</summary>
        private const int RtoDef = 200;

        /// <summary>最大重传超时，毫秒。</summary>
        private const int RtoMax = 60000;

        /// <summary>段对象池上限，超过后释放多余对象。</summary>
        private const int MaxSegmentPool = 512;

        /// <summary>输出端口，由调用方注入。</summary>
        private readonly IKcpOutput _output;

        /// <summary>发送队列：业务提交、尚未进入重传窗口的段。</summary>
        private readonly KcpSegmentList _sndQueue;

        /// <summary>接收队列：已经按序列号排好、等待应用读取的段。</summary>
        private readonly KcpSegmentList _rcvQueue;

        /// <summary>发送重传窗口。</summary>
        private readonly KcpSegmentList _sndBuf;

        /// <summary>接收重排窗口。</summary>
        private readonly KcpSegmentList _rcvBuf;

        /// <summary>待发送 ACK 队列。</summary>
        private readonly KcpAckList _acks;

        /// <summary>段对象空闲栈。</summary>
        private readonly Stack<KcpSegment> _segmentPool;

        /// <summary>当前 MTU。</summary>
        private int _mtu;

        /// <summary>单个段的最大消息体长度。</summary>
        private int _mss;

        /// <summary>输出缓冲，从数组池借入，容量至少为 MTU。</summary>
        private byte[] _outputBuffer;

        /// <summary>会话编号，收发两端必须一致。</summary>
        private readonly uint _conv;

        /// <summary>发送窗口，单位是段。</summary>
        private uint _sndWnd;

        /// <summary>接收窗口，单位是段。</summary>
        private uint _rcvWnd;

        /// <summary>对端通告的接收窗口。</summary>
        private uint _rmtWnd;

        /// <summary>最小未确认序列号。</summary>
        private uint _sndUna;

        /// <summary>下一个发送序列号。</summary>
        private uint _sndNxt;

        /// <summary>下一个期望接收的序列号。</summary>
        private uint _rcvNxt;

        /// <summary>最近一次收到的时间戳。</summary>
        private uint _tsRecent;

        /// <summary>慢启动阈值。</summary>
        private uint _ssthresh;

        /// <summary>拥塞窗口。</summary>
        private uint _cwnd;

        /// <summary>窗口探测状态位。</summary>
        private byte _probe;

        /// <summary>下一次窗口探测时刻。</summary>
        private uint _tsProbe;

        /// <summary>当前窗口探测等待间隔。</summary>
        private uint _probeWait;

        /// <summary>最近一次 Update 的毫秒时间。</summary>
        private uint _current;

        /// <summary>刷新间隔，毫秒。</summary>
        private uint _interval;

        /// <summary>下一次刷新时刻。</summary>
        private uint _tsFlush;

        /// <summary>是否已经完成第一次 Update。</summary>
        private uint _updated;

        /// <summary>是否启用 nodelay。</summary>
        private bool _nodelay;

        /// <summary>是否忽略拥塞窗口。</summary>
        private bool _nocwnd;

        /// <summary>快速重传阈值，0 表示关闭。</summary>
        private int _fastResend;

        /// <summary>快速重传次数上限。</summary>
        private int _fastLimit;

        /// <summary>平滑 RTT，毫秒。</summary>
        private int _rxSrtt;

        /// <summary>RTT 偏差，毫秒。</summary>
        private int _rxRttval;

        /// <summary>当前重传超时，毫秒。</summary>
        private int _rxRto;

        /// <summary>最小重传超时，毫秒。</summary>
        private int _rxMinrto;

        /// <summary>连接状态，小于 0 表示已经判定死亡。</summary>
        private int _state;

        /// <summary>是否已经释放。</summary>
        private bool _disposed;

        /// <summary>
        /// 创建 KCP 会话并一次分配队列、ACK 表和输出缓冲。构造属于启动期分配。
        /// </summary>
        /// <param name="conv">会话编号，收发两端必须一致。</param>
        /// <param name="output">输出端口，不得为 null。核心不释放它。</param>
        /// <param name="mtu">MTU，必须大于等于 50，默认 1400。</param>
        /// <exception cref="ArgumentNullException"><paramref name="output"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="mtu"/> 小于 50。</exception>
        public KcpCore(uint conv, IKcpOutput output, int mtu = MtuDef)
        {
            if (output == null)
            {
                throw new ArgumentNullException(nameof(output));
            }

            if (mtu < 50)
            {
                throw new ArgumentOutOfRangeException(nameof(mtu), "KCP 的 MTU 至少要有 50 字节。");
            }

            _conv = conv;
            _output = output;
            _sndQueue = new KcpSegmentList();
            _rcvQueue = new KcpSegmentList();
            _sndBuf = new KcpSegmentList();
            _rcvBuf = new KcpSegmentList();
            _acks = new KcpAckList();
            _segmentPool = new Stack<KcpSegment>(MaxSegmentPool);
            _sndWnd = WndSnd;
            _rcvWnd = WndRcv;
            _rmtWnd = WndRcv;
            _ssthresh = ThreshInit;
            _rxMinrto = RtoMin;
            _rxRto = RtoDef;
            _interval = IntervalDef;
            _fastLimit = FastAckLimit;
            _fastResend = 0;
            _mtu = mtu;
            _mss = mtu - Overhead;
            _outputBuffer = ArrayPool<byte>.Shared.Rent(_mtu);
        }

        /// <summary>会话编号。</summary>
        public uint Conv
        {
            get { return _conv; }
        }

        /// <summary>当前 MTU。</summary>
        public int Mtu
        {
            get { return _mtu; }
        }

        /// <summary>单个段的最大消息体长度。</summary>
        public int Mss
        {
            get { return _mss; }
        }

        /// <summary>当前刷新间隔，毫秒。</summary>
        public uint Interval
        {
            get { return _interval; }
        }

        /// <summary>下一个发送序列号。</summary>
        public uint SendNext
        {
            get { return _sndNxt; }
        }

        /// <summary>最小未确认序列号。</summary>
        public uint SendUna
        {
            get { return _sndUna; }
        }

        /// <summary>下一个期望接收的序列号。</summary>
        public uint ReceiveNext
        {
            get { return _rcvNxt; }
        }

        /// <summary>已经重传太多次，连接可以判定为死亡。</summary>
        public bool IsDeadLink
        {
            get { return _state < 0; }
        }

        /// <summary>发送队列加重传窗口里的段数量。</summary>
        public int WaitSend
        {
            get { return _sndQueue.Count + _sndBuf.Count; }
        }

        /// <summary>接收队列里的段数量。</summary>
        public int WaitReceive
        {
            get { return _rcvQueue.Count; }
        }

        /// <summary>
        /// 设置 nodelay、刷新间隔、快速重传阈值和是否忽略拥塞窗口。默认值适合游戏：
        /// <c>SetNoDelay(1, 10, 2, true)</c>。
        /// </summary>
        /// <param name="nodelay">1 启用 nodelay，0 关闭。</param>
        /// <param name="interval">内部刷新间隔，毫秒，必须大于 0。</param>
        /// <param name="resend">快速重传阈值，0 表示关闭；大于 0 时跳过的 ACK 数达到该值就重传。</param>
        /// <param name="noCongestionControl">true 表示忽略拥塞窗口。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> 小于等于 0，或 <paramref name="resend"/> 为负数。</exception>
        public void SetNoDelay(int nodelay, int interval, int resend, bool noCongestionControl)
        {
            if (interval <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(interval), "KCP 刷新间隔必须大于 0。");
            }

            if (resend < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(resend), "KCP 快速重传阈值不能为负数。");
            }

            _nodelay = nodelay != 0;
            _rxMinrto = _nodelay ? RtoNdl : RtoMin;
            _interval = (uint)interval;
            _fastResend = resend;
            _nocwnd = noCongestionControl;
        }

        /// <summary>设置发送窗口和接收窗口，单位是段，必须大于 0。</summary>
        /// <param name="sendWindow">发送窗口。</param>
        /// <param name="receiveWindow">接收窗口。</param>
        /// <exception cref="ArgumentOutOfRangeException">任一窗口小于等于 0。</exception>
        public void SetWindowSize(int sendWindow, int receiveWindow)
        {
            if (sendWindow <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sendWindow), "KCP 发送窗口必须大于 0。");
            }

            if (receiveWindow <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(receiveWindow), "KCP 接收窗口必须大于 0。");
            }

            _sndWnd = (uint)sendWindow;
            _rcvWnd = (uint)receiveWindow;
        }

        /// <summary>设置刷新间隔，毫秒，必须大于 0。</summary>
        /// <param name="interval">新的刷新间隔。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> 小于等于 0。</exception>
        public void SetInterval(int interval)
        {
            if (interval <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(interval), "KCP 刷新间隔必须大于 0。");
            }

            _interval = (uint)interval;
        }

        /// <summary>
        /// 设置 MTU。已经排队的段按旧 MSS 分片，不会重新分片；运行期一般只在连接建立前调用。
        /// </summary>
        /// <param name="mtu">新的 MTU，必须大于等于 50。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="mtu"/> 小于 50。</exception>
        public void SetMtu(int mtu)
        {
            if (mtu < 50)
            {
                throw new ArgumentOutOfRangeException(nameof(mtu), "KCP 的 MTU 至少要有 50 字节。");
            }

            _mtu = mtu;
            _mss = mtu - Overhead;
            if (_outputBuffer.Length < _mtu)
            {
                byte[] previous = _outputBuffer;
                _outputBuffer = ArrayPool<byte>.Shared.Rent(_mtu);
                ArrayPool<byte>.Shared.Return(previous);
            }
        }

        /// <summary>
        /// 提交一条完整消息。消息会被按 MSS 分成多段，段放进发送队列，下一次
        /// <see cref="Update"/> 刷新时才真正发出。调用返回后调用方可以释放自己的缓冲。
        /// </summary>
        /// <param name="data">消息体，不得为空，长度不能超过 255 个段。</param>
        /// <returns>0 表示成功；-1 表示空消息；-2 表示超过 255 个段。</returns>
        public int Send(ReadOnlySpan<byte> data)
        {
            if (_disposed)
            {
                return -1;
            }

            if (data.IsEmpty)
            {
                return -1;
            }

            int count = (data.Length + _mss - 1) / _mss;
            if (count > 255)
            {
                return -2;
            }

            for (int i = 0; i < count; i++)
            {
                int offset = i * _mss;
                int length = Math.Min(_mss, data.Length - offset);
                KcpSegment segment = RentSegment();
                segment.Frg = (byte)(count - i - 1);
                segment.Data = ArrayPool<byte>.Shared.Rent(length);
                data.Slice(offset, length).CopyTo(segment.Data);
                segment.Len = length;
                _sndQueue.PushBack(segment);
            }

            return 0;
        }

        /// <summary>
        /// 喂入一个 UDP 数据报，解析里面的全部 KCP 段：处理 ACK、接收窗口、快速重传标记和重排。
        /// 同一时刻至少每 <see cref="Interval"/> 毫秒配合调用一次 <see cref="Update"/>。
        /// </summary>
        /// <param name="data">UDP 数据报内容，调用方保留所有权。</param>
        /// <returns>0 表示成功；-1 表示会话号不匹配或数据太短；-2 表示长度截断；-3 表示命令字非法。</returns>
        public int Input(ReadOnlySpan<byte> data)
        {
            if (_disposed)
            {
                return -1;
            }

            int remaining = data.Length;
            if (remaining < Overhead)
            {
                return -1;
            }

            int offset = 0;
            while (remaining >= Overhead)
            {
                uint conv = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
                if (conv != _conv)
                {
                    return -1;
                }

                byte cmd = data[offset + 4];
                byte frg = data[offset + 5];
                ushort wnd = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset + 6, 2));
                uint ts = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset + 8, 4));
                uint sn = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset + 12, 4));
                uint una = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset + 16, 4));
                uint bodyLength = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset + 20, 4));

                offset += Overhead;
                remaining -= Overhead;
                if (bodyLength > int.MaxValue || remaining < (int)bodyLength)
                {
                    return -2;
                }

                if (cmd != CmdPush && cmd != CmdAck && cmd != CmdWask && cmd != CmdWins)
                {
                    return -3;
                }

                _rmtWnd = wnd;
                ParseUna(una);
                ShrinkBuf();

                if (cmd == CmdAck)
                {
                    int rtt = TimeDiff(_current, ts);
                    if (rtt >= 0)
                    {
                        UpdateAck(rtt);
                    }

                    ParseFastAck(sn, ts);
                }
                else if (cmd == CmdPush)
                {
                    ReceivePush(sn, ts, frg, data.Slice(offset, (int)bodyLength));
                }
                else if (cmd == CmdWask)
                {
                    _probe |= AskTell;
                }

                offset += (int)bodyLength;
                remaining -= (int)bodyLength;
            }

            while (_rcvBuf.Head != null)
            {
                KcpSegment segment = _rcvBuf.Head;
                if (segment.Sn != _rcvNxt)
                {
                    break;
                }

                _rcvBuf.Remove(segment);
                _rcvQueue.PushBack(segment);
                _rcvNxt++;
            }

            return 0;
        }

        /// <summary>
        /// 计算下一条完整消息的长度。返回 -1 表示还没有完整消息。
        /// </summary>
        /// <returns>消息字节数；还没有完整消息时返回 -1。</returns>
        public int PeekSize()
        {
            KcpSegment? first = _rcvQueue.Head;
            if (first == null)
            {
                return -1;
            }

            if (first.Frg == 0)
            {
                return first.Len;
            }

            if (_rcvQueue.Count < first.Frg + 1)
            {
                return -1;
            }

            int length = 0;
            for (KcpSegment? segment = first; segment != null; segment = segment.Next)
            {
                length += segment.Len;
                if (segment.Frg == 0)
                {
                    return length;
                }
            }

            return -1;
        }

        /// <summary>
        /// 取出一条完整消息，按分片顺序写入目标缓冲。必须先调用 <see cref="PeekSize"/> 确认有完整消息，
        /// 且目标缓冲不小于返回长度。
        /// </summary>
        /// <param name="destination">目标缓冲，调用方持有。</param>
        /// <returns>实际写入字节数；没有完整消息返回 -1；目标缓冲太小返回 -3。</returns>
        public int Receive(Span<byte> destination)
        {
            int size = PeekSize();
            if (size < 0)
            {
                return -1;
            }

            if (destination.Length < size)
            {
                return -3;
            }

            int offset = 0;
            while (_rcvQueue.Head != null)
            {
                KcpSegment segment = _rcvQueue.PopFront()!;
                if (segment.Len > 0)
                {
                    new ReadOnlySpan<byte>(segment.Data, 0, segment.Len)
                        .CopyTo(destination.Slice(offset, segment.Len));
                    offset += segment.Len;
                }

                int fragment = segment.Frg;
                ReleaseSegment(segment);
                if (fragment == 0)
                {
                    break;
                }
            }

            return offset;
        }

        /// <summary>
        /// 按当前毫秒时间刷新一次：发送新段、重传超时段、发送 ACK 和窗口探测。
        /// 调用方应每隔 <see cref="Interval"/> 毫秒调用一次，时间使用单调毫秒。
        /// </summary>
        /// <param name="current">当前毫秒时间，允许回绕。</param>
        public void Update(uint current)
        {
            if (_disposed)
            {
                return;
            }

            _current = current;
            if (_updated == 0)
            {
                _updated = 1;
                _tsFlush = current;
            }

            int difference = TimeDiff(current, _tsFlush);
            if (difference >= 10000 || difference < -10000)
            {
                _tsFlush = current;
                difference = 0;
            }

            if (difference < 0)
            {
                return;
            }

            _tsFlush += _interval;
            if (TimeDiff(current, _tsFlush) >= 0)
            {
                _tsFlush = current + _interval;
            }

            Flush();
        }

        /// <summary>
        /// 释放全部段、消息体缓冲和输出缓冲。重复调用是空操作。释放后接口不再接受数据和刷新。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ReleaseList(_sndQueue);
            ReleaseList(_rcvQueue);
            ReleaseList(_sndBuf);
            ReleaseList(_rcvBuf);
            _acks.Clear();
            while (_segmentPool.Count > 0)
            {
                _segmentPool.Pop().Reset();
            }

            byte[] output = _outputBuffer;
            _outputBuffer = Array.Empty<byte>();
            if (output.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(output);
            }
        }

        /// <summary>处理一个 PUSH 段：在接收窗口内就复制消息体并按序列号插入重排窗口。</summary>
        /// <param name="sn">段序列号。</param>
        /// <param name="ts">发送时刻。</param>
        /// <param name="frg">剩余分片数。</param>
        /// <param name="body">消息体，调用方持有。</param>
        private void ReceivePush(uint sn, uint ts, byte frg, ReadOnlySpan<byte> body)
        {
            if (TimeDiff(sn, _rcvNxt) < 0 || TimeDiff(sn, _rcvNxt + _rcvWnd) >= 0)
            {
                return;
            }

            KcpSegment segment = RentSegment();
            segment.Sn = sn;
            segment.Ts = ts;
            segment.Frg = frg;
            segment.Len = body.Length;
            if (!body.IsEmpty)
            {
                segment.Data = ArrayPool<byte>.Shared.Rent(body.Length);
                body.CopyTo(segment.Data);
            }

            if (!_rcvBuf.InsertOrdered(segment))
            {
                ReleaseSegment(segment);
            }

            if (ts >= _tsRecent)
            {
                _tsRecent = ts;
            }

            _acks.Push(sn, ts);
        }

        /// <summary>更新平滑 RTT、偏差和重传超时。只在收到合法 ACK 时调用。</summary>
        /// <param name="rtt">本次采样到的往返毫秒数。</param>
        private void UpdateAck(int rtt)
        {
            if (rtt < 0)
            {
                rtt = 0;
            }

            if (_rxSrtt == 0)
            {
                _rxSrtt = rtt;
                _rxRttval = rtt / 2;
            }
            else
            {
                int delta = rtt - _rxSrtt;
                if (delta < 0)
                {
                    delta = -delta;
                }

                _rxRttval = (3 * _rxRttval + delta) / 4;
                _rxSrtt = (7 * _rxSrtt + rtt) / 8;
            }

            if (_rxSrtt < 1)
            {
                _rxSrtt = 1;
            }

            int rto = _rxSrtt + Math.Max((int)_interval, _rxRttval * 4);
            if (rto > RtoMax)
            {
                rto = RtoMax;
            }

            if (rto < _rxMinrto)
            {
                rto = _rxMinrto;
            }

            if (rto < RtoMin)
            {
                rto = RtoMin;
            }

            _rxRto = rto;
        }

        /// <summary>把 ACK 的序列号之后的所有已发送段计入快速重传标记。</summary>
        /// <param name="sn">被确认的序列号。</param>
        /// <param name="ts">ACK 携带的发送时刻。</param>
        private void ParseFastAck(uint sn, uint ts)
        {
            for (KcpSegment? segment = _sndBuf.Head; segment != null; segment = segment.Next)
            {
                if (TimeDiff(segment.Sn, sn) >= 0)
                {
                    break;
                }

                if (TimeDiff(segment.Ts, ts) < 0)
                {
                    segment.FastAck++;
                }
            }
        }

        /// <summary>从重传窗口头部移除已经确认的段，并归还段对象和数据缓冲。</summary>
        /// <param name="una">对端通告的最小未确认序列号。</param>
        private void ParseUna(uint una)
        {
            while (_sndBuf.Head != null)
            {
                KcpSegment segment = _sndBuf.Head;
                if (TimeDiff(una, segment.Sn) <= 0)
                {
                    break;
                }

                _sndBuf.Remove(segment);
                ReleaseSegment(segment);
            }
        }

        /// <summary>让最小未确认序列号跟重传窗口同步。</summary>
        private void ShrinkBuf()
        {
            _sndUna = _sndBuf.Head != null ? _sndBuf.Head.Sn : _sndNxt;
        }

        /// <summary>
        /// 一次完整刷新：先发 ACK 和窗口探测，再把发送队列移进重传窗口，最后发送新段、超时段
        /// 和快速重传段，并更新拥塞窗口。
        /// </summary>
        private void Flush()
        {
            int size = 0;

            for (int i = 0; i < _acks.Count; i++)
            {
                if (size + Overhead > _mtu)
                {
                    Output(size);
                    size = 0;
                }

                size = EncodeSegment(
                    size,
                    CmdAck,
                    0,
                    WndUnused(),
                    _acks.TsAt(i),
                    _acks.SnAt(i),
                    _rcvNxt,
                    0);
            }

            if (_rmtWnd == 0)
            {
                if (_probeWait == 0)
                {
                    _probeWait = ProbeInit;
                    _tsProbe = _current + _probeWait;
                }
                else
                {
                    _probeWait += _probeWait / 2;
                    if (_probeWait > ProbeLimit)
                    {
                        _probeWait = ProbeLimit;
                    }

                    _tsProbe = _current + _probeWait;
                }

                _probe |= AskTell;
            }
            else
            {
                _tsProbe = 0;
                _probeWait = 0;
            }

            if ((_probe & AskSend) != 0)
            {
                if (size + Overhead > _mtu)
                {
                    Output(size);
                    size = 0;
                }

                size = EncodeSegment(size, CmdWask, 0, WndUnused(), _current, _rcvNxt, _sndUna, 0);
            }

            if ((_probe & AskTell) != 0)
            {
                if (size + Overhead > _mtu)
                {
                    Output(size);
                    size = 0;
                }

                size = EncodeSegment(size, CmdWins, 0, WndUnused(), _current, _rcvNxt, _sndUna, 0);
            }

            _probe = 0;

            int count = _sndBuf.Count;
            while (TimeDiff(_sndNxt, _sndUna + _sndWnd) < 0 &&
                   _sndQueue.Head != null &&
                   count < (int)_rcvWnd)
            {
                KcpSegment segment = _sndQueue.PopFront()!;
                segment.Conv = _conv;
                segment.Cmd = CmdPush;
                segment.Wnd = WndUnused();
                segment.Ts = _current;
                segment.Sn = _sndNxt++;
                segment.Una = _rcvNxt;
                segment.ResendTs = _current;
                segment.Rto = _rxRto;
                segment.FastAck = 0;
                segment.Xmit = 0;
                _sndBuf.PushBack(segment);
                count++;
            }

            bool lost = false;
            bool changed = false;
            int resent = _fastResend > 0 ? _fastResend : int.MaxValue;
            KcpSegment? current = _sndBuf.Head;
            while (current != null)
            {
                KcpSegment? next = current.Next;
                bool needsend = false;
                if (current.Xmit == 0)
                {
                    needsend = true;
                    current.Xmit++;
                    current.Rto = _rxRto;
                    current.ResendTs = _current + (uint)current.Rto;
                    lost = true;
                }
                else if (current.FastAck >= resent)
                {
                    if (current.Xmit <= _fastLimit)
                    {
                        needsend = true;
                        current.Xmit++;
                        current.FastAck = 0;
                        current.ResendTs = _current + (uint)current.Rto;
                        changed = true;
                    }
                }
                else if (TimeDiff(current.ResendTs, _current) <= 0)
                {
                    needsend = true;
                    current.Xmit++;
                    current.Rto += Math.Max(current.Rto, _rxRto) / 2;
                    current.ResendTs = _current + (uint)current.Rto;
                    lost = true;
                }

                if (needsend)
                {
                    int needed = Overhead + current.Len;
                    if (size + needed > _mtu)
                    {
                        Output(size);
                        size = 0;
                    }

                    current.Ts = _current;
                    current.Wnd = WndUnused();
                    current.Una = _rcvNxt;
                    if (current.Xmit >= DeadLink)
                    {
                        _state = -1;
                    }

                    size = EncodeSegment(
                        size,
                        CmdPush,
                        current.Frg,
                        current.Wnd,
                        current.Ts,
                        current.Sn,
                        current.Una,
                        current.Len);
                    if (current.Len > 0 && current.Data != null)
                    {
                        Buffer.BlockCopy(current.Data, 0, _outputBuffer, size, current.Len);
                        size += current.Len;
                    }
                }

                current = next;
            }

            if (size > 0)
            {
                Output(size);
            }

            if (!_nocwnd)
            {
                if (changed)
                {
                    uint inflight = _sndNxt - _sndUna;
                    _ssthresh = inflight / 2;
                    if (_ssthresh < ThreshMin)
                    {
                        _ssthresh = ThreshMin;
                    }

                    _cwnd = _ssthresh + (uint)resent;
                }

                if (lost)
                {
                    _ssthresh = _cwnd / 2;
                    if (_ssthresh < ThreshMin)
                    {
                        _ssthresh = ThreshMin;
                    }

                    _cwnd = 1;
                }

                if (_cwnd < 1)
                {
                    _cwnd = 1;
                }
            }

            _acks.Clear();
        }

        /// <summary>把一个段头编码到输出缓冲并返回新的写入位置。</summary>
        /// <param name="offset">当前写入位置。</param>
        /// <param name="cmd">命令字。</param>
        /// <param name="frg">分片序号。</param>
        /// <param name="wnd">接收窗口剩余。</param>
        /// <param name="ts">发送时刻。</param>
        /// <param name="sn">序列号。</param>
        /// <param name="una">最小未确认序列号。</param>
        /// <param name="length">消息体长度。</param>
        /// <returns>编码后的写入位置。</returns>
        private int EncodeSegment(
            int offset,
            byte cmd,
            byte frg,
            ushort wnd,
            uint ts,
            uint sn,
            uint una,
            int length)
        {
            Span<byte> target = new Span<byte>(_outputBuffer, offset, Overhead);
            BinaryPrimitives.WriteUInt32LittleEndian(target, _conv);
            target[4] = cmd;
            target[5] = frg;
            BinaryPrimitives.WriteUInt16LittleEndian(target.Slice(6, 2), wnd);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(8, 4), ts);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(12, 4), sn);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(16, 4), una);
            BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(20, 4), (uint)length);
            return offset + Overhead;
        }

        /// <summary>把输出缓冲里的数据报交给输出端口。</summary>
        /// <param name="length">数据报字节数。</param>
        private void Output(int length)
        {
            if (length <= 0)
            {
                return;
            }

            _output.OnKcpOutput(_outputBuffer, 0, length);
        }

        /// <summary>计算通告给对端的接收窗口剩余量。</summary>
        /// <returns>剩余段数，最小 0。</returns>
        private ushort WndUnused()
        {
            int unused = (int)_rcvWnd - _rcvQueue.Count;
            return unused <= 0 ? (ushort)0 : (ushort)unused;
        }

        /// <summary>计算两个毫秒时间点的差，允许回绕。</summary>
        /// <param name="later">较晚的时间。</param>
        /// <param name="earlier">较早的时间。</param>
        /// <returns>毫秒差。</returns>
        private static int TimeDiff(uint later, uint earlier)
        {
            return (int)(later - earlier);
        }

        /// <summary>从空闲栈取一个段对象；栈空时创建一个。</summary>
        /// <returns>已经清空的段对象。</returns>
        private KcpSegment RentSegment()
        {
            if (_segmentPool.Count > 0)
            {
                return _segmentPool.Pop();
            }

            return new KcpSegment();
        }

        /// <summary>归还段对象：先归还消息体缓冲，再清空并放回空闲栈。</summary>
        /// <param name="segment">要归还的段，不得为 null。</param>
        private void ReleaseSegment(KcpSegment segment)
        {
            byte[]? data = segment.Data;
            segment.Reset();
            if (data != null)
            {
                ArrayPool<byte>.Shared.Return(data);
            }

            if (_segmentPool.Count < MaxSegmentPool)
            {
                _segmentPool.Push(segment);
            }
        }

        /// <summary>清空一个链表并归还全部段。</summary>
        /// <param name="list">要清空的链表，不得为 null。</param>
        private void ReleaseList(KcpSegmentList list)
        {
            KcpSegment? segment = list.PopFront();
            while (segment != null)
            {
                ReleaseSegment(segment);
                segment = list.PopFront();
            }
        }
    }
}
