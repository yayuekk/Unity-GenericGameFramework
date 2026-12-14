using System;
using GameFramework.Runtime.Host;
using GameFramework.Threading;

namespace GameFramework.Unity.Host
{
    /// <summary>
    /// Unity 主线程端口，位于 Unity 层。把构造时所在的线程当作 Unity 主线程，
    /// 用 Core 的 <see cref="MainThreadMailbox"/> 接收别的线程投递的命令，由 PlayerLoop 驱动每帧排空。
    /// Runtime 通过 <see cref="IMainThread"/> 只看见「判断线程」和「有界投递」两个能力。
    /// <para>
    /// 层：Unity 宿主实现。工作线程、网络 IO 线程把结果排进这里，下一帧在 Unity 主线程执行，
    /// 因此命令里可以安全操作 Unity API、Lua 和只在主拍读写的状态。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="UnityRuntimeBootstrap"/> 在启动期创建，属于启动期长生命分配；
    /// 底层队列在构造时一次分配，不扩容。关闭时先停生产线程，再 <see cref="Clear"/>。
    /// </para>
    /// <para>
    /// 线程：<see cref="TryPost"/> 可从任意线程调用，不阻塞、不分配；<see cref="Drain"/> 和
    /// <see cref="Clear"/> 只在 Unity 主线程调用，没有锁。
    /// </para>
    /// </summary>
    public sealed class UnityMainThread : IMainThread
    {
        /// <summary>主拍命令队列。构造时按容量一次分配，之后复用。</summary>
        private readonly MainThreadMailbox _mailbox;

        /// <summary>创建实例的线程 ID，之后不再变化。</summary>
        private readonly int _threadId;

        /// <summary>
        /// 创建主线程端口并预分配队列。构造属于启动期分配，必须在 Unity 主线程调用。
        /// </summary>
        /// <param name="capacity">排队命令上限，必须大于 0；实际容量向上取整到 2 的幂。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public UnityMainThread(int capacity = 256)
        {
            _threadId = Environment.CurrentManagedThreadId;
            _mailbox = new MainThreadMailbox(capacity);
        }

        /// <summary>当前线程是否就是创建时的 Unity 主线程。任意线程可调用，不分配。</summary>
        public bool IsMainThread
        {
            get { return Environment.CurrentManagedThreadId == _threadId; }
        }

        /// <summary>排队中的命令数量估算值，只用于诊断。</summary>
        public int PendingCount
        {
            get { return _mailbox.PendingCount; }
        }

        /// <summary>因队列已满而丢弃的命令累计次数。持续增长说明每帧排空量不够。</summary>
        public long DroppedCount
        {
            get { return _mailbox.DroppedCount; }
        }

        /// <summary>
        /// 把命令排进 Unity 主线程队列。任意线程可调用，不阻塞、不分配；队列满时返回 false。
        /// </summary>
        /// <param name="command">要执行的命令，不得为 null。入队后由队列持有到执行完。</param>
        /// <returns>被接纳返回 true；队列已满返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="command"/> 为 null。</exception>
        public bool TryPost(IMainThreadCommand command)
        {
            return _mailbox.Post(command);
        }

        /// <summary>
        /// 在 Unity 主线程排空最多指定数量的命令，按投递顺序执行；单条异常被隔离并写 Error 日志。
        /// 只在 PlayerLoop 驱动里调用，属于热路径，正常零分配。
        /// </summary>
        /// <param name="maxCommands">本次最多执行多少条，必须大于 0，用于限制单帧开销。</param>
        /// <returns>本次实际执行的命令数量。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCommands"/> 小于等于 0。</exception>
        public int Drain(int maxCommands)
        {
            return _mailbox.Drain(maxCommands);
        }

        /// <summary>
        /// 丢弃还在排队的命令，用于关闭阶段。只在生产线程已经停止后由主线程调用。
        /// </summary>
        /// <returns>实际丢弃的命令数量。这些命令不会执行。</returns>
        public int Clear()
        {
            return _mailbox.Clear();
        }
    }
}
