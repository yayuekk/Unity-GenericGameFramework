using System;
using GameFramework.Logging;
using GameFramework.Threading;

namespace GameFramework.Async
{
    /// <summary>
    /// 可被 Tick 推进的异步操作原语，位于 Core。负责延迟、下一拍等待、组合等待和取消作用域；
    /// 每个主拍由 Runtime 或宿主调用一次 <see cref="Tick(double)"/>，完成回调在主拍按派发顺序执行。
    /// 延迟的完成回调有三种注册方式，时间、取消和组语义完全一致：<see cref="IAsyncCallback"/> 接口、
    /// 带操作凭证的委托、无参委托。
    /// <para>
    /// 层：本类型不创建线程、不使用 <c>System.Threading.Tasks</c>、不引用引擎。IO 线程拿到结果后，
    /// 由后续的 Core.Threading 主线程邮筒投回，本类型只处理已经在主拍上的完成。
    /// </para>
    /// <para>
    /// 寿命与分配：槽位表、空闲栈、活跃扫描表、派发队列都在构造时按容量一次分配，之后不扩容；
    /// 操作与组共用同一张槽位表，取消或完成后槽位进入空闲栈复用。创建、取消、查询是冷路径，
    /// 委托直接存在槽位里，系统不为它包适配对象；委托本身由调用方创建，反复提交请缓存到字段。
    /// Tick 的热路径只有字段读写、数值比较和数组顺序遍历，正常路径零分配；只有容量满、完成队列满和回调抛异常才写日志。
    /// </para>
    /// <para>
    /// 一拍分两阶段，和 <c>TimerSystem</c> 一致：先扫描等待中的延迟并把到期的放进派发队列，扫描期间不执行用户代码；
    /// 再按队列顺序派发。派发里取消、创建操作、给组挂回调都是安全的，被取消的到期项会被跳过，
    /// 新建的操作最早下一拍完成。嵌套调用 <see cref="Tick(double)"/> 直接返回。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。回调里抛出的异常被捕获并写 Error 日志，同拍其它回调继续执行。
    /// </para>
    /// </summary>
    public sealed class AsyncSystem
    {
        /// <summary>槽位首次创建时的版本号。0 留给默认凭证，表示无效。</summary>
        private const int InitialVersion = 1;

        /// <summary>槽位表，操作与组共用。构造时按容量一次分配，之后不扩容。</summary>
        private readonly Slot[] _slots;

        /// <summary>空闲槽位索引栈。构造时一次分配，创建和归还只移动栈顶。</summary>
        private readonly int[] _freeSlots;

        /// <summary>活跃扫描表，只含等待中的延迟操作槽位索引。每拍按顺序遍历这张表，组不进扫描表。</summary>
        private readonly int[] _scanIndices;

        /// <summary>派发队列，保存本拍要回调的槽位索引和版本号。构造时按容量的两倍一次分配。</summary>
        private readonly DispatchEntry[] _dispatch;

        /// <summary>空闲槽位数量，即 <see cref="_freeSlots"/> 的有效长度。</summary>
        private int _freeCount;

        /// <summary>尚未结束的操作和组的数量，对应公开属性 <see cref="PendingCount"/>。</summary>
        private int _aliveCount;

        /// <summary><see cref="_scanIndices"/> 的有效长度，等于等待中的延迟操作数量。</summary>
        private int _scanCount;

        /// <summary>派发队列的读取位置。派发阶段推进，队列排空或 <see cref="Clear"/> 时归零。</summary>
        private int _dispatchHead;

        /// <summary>派发队列的写入位置。扫描和回调里追加完成项时推进。</summary>
        private int _dispatchTail;

        /// <summary>是否正在 <see cref="Tick(double)"/> 中。嵌套调用直接返回，避免同一拍排队两遍。</summary>
        private bool _isTicking;

        /// <summary>
        /// 创建异步系统并按容量预分配槽位、空闲栈、扫描表和派发队列。构造属于启动期分配，之后 Tick 不再分配。
        /// </summary>
        /// <param name="capacity">同时存在的操作与组的上限，必须大于 0。创建后不扩容。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public AsyncSystem(int capacity = 64)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "异步操作容量必须大于 0。");
            }

            _slots = new Slot[capacity];
            _freeSlots = new int[capacity];
            _scanIndices = new int[capacity];
            _dispatch = new DispatchEntry[capacity * 2];

            for (int i = 0; i < capacity; i++)
            {
                ref Slot slot = ref _slots[i];
                slot.Version = InitialVersion;
                slot.Kind = OperationKind.Free;
                slot.ParentGroup = -1;
                slot.FirstChild = -1;
                slot.NextSibling = -1;
                slot.PrevSibling = -1;
                slot.ScanIndex = -1;
                _freeSlots[i] = capacity - 1 - i;
            }

            _freeCount = capacity;
        }

        /// <summary>同时存在的操作与组的上限，构造时确定。</summary>
        public int Capacity
        {
            get { return _slots.Length; }
        }

        /// <summary>尚未结束的延迟操作与组的数量，取消或完成后减少。</summary>
        public int PendingCount
        {
            get { return _aliveCount; }
        }

        /// <summary>
        /// 创建一个取消作用域，也用作组合等待点。属于冷路径，不分配；容量满时返回
        /// <see cref="AsyncGroup.Invalid"/> 并写 Warning 日志。
        /// </summary>
        /// <returns>组凭证。用完后调用 <see cref="CancelGroup"/> 归还槽位。</returns>
        public AsyncGroup CreateGroup()
        {
            int index = AllocateSlot(OperationKind.Group);
            if (index < 0)
            {
                return AsyncGroup.Invalid;
            }

            return new AsyncGroup(this, index, _slots[index].Version);
        }

        /// <summary>
        /// 创建按秒计算的延迟，到期时在主拍回调一次。属于冷路径，不分配；
        /// 延迟期间槽位被占用，完成或取消后归还。
        /// </summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。0 表示下一拍完成，负数、NaN 和无穷大抛出异常。</param>
        /// <param name="callback">完成回调，不得为 null。本系统不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        public AsyncHandle Delay(double seconds, IAsyncCallback callback)
        {
            return CreateTimed(seconds, callback, default, OperationKind.DelaySeconds, false, nameof(seconds));
        }

        /// <summary>
        /// 创建按秒计算的延迟并把操作挂进组。组取消时操作一并取消；组无效或已释放时不创建操作。
        /// </summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="callback">完成回调，不得为 null。本系统不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        public AsyncHandle Delay(double seconds, IAsyncCallback callback, AsyncGroup group)
        {
            return CreateTimed(seconds, callback, group, OperationKind.DelaySeconds, true, nameof(seconds));
        }

        /// <summary>
        /// 创建按秒计算的延迟，用带操作凭证的委托接收完成回调。属于冷路径：槽位复用，本方法不分配，
        /// 但调用方传入的方法组或 lambda 在 C# 9 里会各自分配一个委托对象，反复提交时请把委托缓存到字段。
        /// <para>
        /// 委托在创建时按值保存。多播委托（包括把 <c>event</c> 的调用列表整体取出）按注册顺序调用，
        /// 之后对原委托 <c>+=</c> 不影响已经创建的延迟；某个目标抛异常时，它后面的目标本次不再执行。
        /// </para>
        /// </summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。0 表示下一拍完成。</param>
        /// <param name="handler">完成回调，不得为 null。本系统只保存引用，完成后可由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        public AsyncHandle Delay(double seconds, Action<AsyncHandle> handler)
        {
            return CreateTimed(seconds, handler, default, OperationKind.DelaySeconds, false, nameof(seconds));
        }

        /// <summary>创建按秒计算的延迟，用无参委托接收完成回调。属于冷路径，委托由调用方创建。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。0 表示下一拍完成。</param>
        /// <param name="action">完成回调，不得为 null。本系统只保存引用，完成后可由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        public AsyncHandle Delay(double seconds, Action action)
        {
            return CreateTimed(seconds, action, default, OperationKind.DelaySeconds, false, nameof(seconds));
        }

        /// <summary>创建按秒计算的延迟并挂进组，用带操作凭证的委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">完成回调，不得为 null。本系统只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        public AsyncHandle Delay(double seconds, Action<AsyncHandle> handler, AsyncGroup group)
        {
            return CreateTimed(seconds, handler, group, OperationKind.DelaySeconds, true, nameof(seconds));
        }

        /// <summary>创建按秒计算的延迟并挂进组，用无参委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="action">完成回调，不得为 null。本系统只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        public AsyncHandle Delay(double seconds, Action action, AsyncGroup group)
        {
            return CreateTimed(seconds, action, group, OperationKind.DelaySeconds, true, nameof(seconds));
        }

        /// <summary>
        /// 创建按帧计算的延迟，经过指定拍数后在主拍回调一次。暂停时增量传 0 也照样推进帧数。
        /// </summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本系统不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        public AsyncHandle DelayFrames(int frames, IAsyncCallback callback)
        {
            return CreateTimed(frames, callback, default, OperationKind.DelayFrames, false, nameof(frames));
        }

        /// <summary>
        /// 创建按帧计算的延迟并把操作挂进组。组取消时操作一并取消；组无效或已释放时不创建操作。
        /// </summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本系统不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        public AsyncHandle DelayFrames(int frames, IAsyncCallback callback, AsyncGroup group)
        {
            return CreateTimed(frames, callback, group, OperationKind.DelayFrames, true, nameof(frames));
        }

        /// <summary>
        /// 创建按帧计算的延迟，用带操作凭证的委托接收完成回调。属于冷路径：槽位复用，本方法不分配，
        /// 委托本身由调用方创建。
        /// </summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本系统只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        public AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler)
        {
            return CreateTimed(frames, handler, default, OperationKind.DelayFrames, false, nameof(frames));
        }

        /// <summary>创建按帧计算的延迟，用无参委托接收完成回调。属于冷路径，委托由调用方创建。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本系统只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        public AsyncHandle DelayFrames(int frames, Action action)
        {
            return CreateTimed(frames, action, default, OperationKind.DelayFrames, false, nameof(frames));
        }

        /// <summary>创建按帧计算的延迟并挂进组，用带操作凭证的委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本系统只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        public AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler, AsyncGroup group)
        {
            return CreateTimed(frames, handler, group, OperationKind.DelayFrames, true, nameof(frames));
        }

        /// <summary>创建按帧计算的延迟并挂进组，用无参委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本系统只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        public AsyncHandle DelayFrames(int frames, Action action, AsyncGroup group)
        {
            return CreateTimed(frames, action, group, OperationKind.DelayFrames, true, nameof(frames));
        }

        /// <summary>创建等待下一拍完成的延迟，等价于 <see cref="DelayFrames(int, IAsyncCallback)"/> 传 1。</summary>
        /// <param name="callback">完成回调，不得为 null。本系统不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        public AsyncHandle NextFrame(IAsyncCallback callback)
        {
            return CreateTimed(1d, callback, default, OperationKind.DelayFrames, false, nameof(callback));
        }

        /// <summary>创建等待下一拍完成的延迟并把操作挂进组。</summary>
        /// <param name="callback">完成回调，不得为 null。本系统不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        public AsyncHandle NextFrame(IAsyncCallback callback, AsyncGroup group)
        {
            return CreateTimed(1d, callback, group, OperationKind.DelayFrames, true, nameof(callback));
        }

        /// <summary>等待下一拍完成，用带操作凭证的委托接收完成回调。属于冷路径，委托由调用方创建。</summary>
        /// <param name="handler">完成回调，不得为 null。本系统只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        public AsyncHandle NextFrame(Action<AsyncHandle> handler)
        {
            return CreateTimed(1d, handler, default, OperationKind.DelayFrames, false, nameof(handler));
        }

        /// <summary>等待下一拍完成，用无参委托接收完成回调。属于冷路径，委托由调用方创建。</summary>
        /// <param name="action">完成回调，不得为 null。本系统只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        public AsyncHandle NextFrame(Action action)
        {
            return CreateTimed(1d, action, default, OperationKind.DelayFrames, false, nameof(action));
        }

        /// <summary>等待下一拍完成并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="handler">完成回调，不得为 null。本系统只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        public AsyncHandle NextFrame(Action<AsyncHandle> handler, AsyncGroup group)
        {
            return CreateTimed(1d, handler, group, OperationKind.DelayFrames, true, nameof(handler));
        }

        /// <summary>等待下一拍完成并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="action">完成回调，不得为 null。本系统只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        public AsyncHandle NextFrame(Action action, AsyncGroup group)
        {
            return CreateTimed(1d, action, group, OperationKind.DelayFrames, true, nameof(action));
        }

        /// <summary>
        /// 给组挂上「全部子操作进入终态」回调。子操作完成或被取消都算结束。
        /// 只有第一次调用生效；组不存在或已经挂过回调时返回 false，不写日志。
        /// 组内此刻没有子操作时，回调在下一拍派发阶段执行；之后同一拍内再挂子操作会让本次完成作废。
        /// </summary>
        /// <param name="group">目标组，不得为默认凭证。</param>
        /// <param name="callback">完成回调，不得为 null。组被取消时不会回调。</param>
        /// <returns>回调挂上时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        public bool WhenAll(AsyncGroup group, IAsyncCallback callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (!IsGroupAlive(group))
            {
                return false;
            }

            ref Slot slot = ref _slots[group.Index];
            if (slot.Callback != null)
            {
                return false;
            }

            slot.Callback = callback;
            if (slot.ChildCount == 0)
            {
                Enqueue(group.Index, slot.Version);
            }

            return true;
        }

        /// <summary>
        /// 取消操作并立即归还槽位，取消的操作不会回调。操作为组时等同于 <see cref="CancelGroup"/>。
        /// </summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>真正取消了一个等待中的操作时返回 true；完成、已取消或凭证无效返回 false。</returns>
        public bool Cancel(AsyncHandle handle)
        {
            if (!TryGetIndex(handle, out int index))
            {
                return false;
            }

            if (_slots[index].Kind == OperationKind.Group)
            {
                return CancelGroupInternal(index);
            }

            TerminateSlot(index, true);
            return true;
        }

        /// <summary>
        /// 取消组、组内全部子操作，并归还组槽位。已挂的 <see cref="WhenAll"/> 回调不会执行。
        /// 子操作直接结束，不回调、不写日志。
        /// </summary>
        /// <param name="group">目标组。</param>
        /// <returns>真正取消了一个存在的组时返回 true；组已释放或凭证无效返回 false。</returns>
        public bool CancelGroup(AsyncGroup group)
        {
            return IsGroupAlive(group) && CancelGroupInternal(group.Index);
        }

        /// <summary>
        /// 登记一个工作线程作业对应的主拍槽位。槽位不进扫描表，时间不推进它；
        /// 工作完成后由 <see cref="TryCompleteWorker"/> 放进派发队列，再由本拍或下一拍的
        /// <see cref="Tick(double)"/> 回调。取消和组取消会调用 <paramref name="cancellation"/> 的
        /// <see cref="CancellationSource.Cancel"/>，让工作线程上的循环能看见。
        /// </summary>
        /// <param name="callback">完成回调，不得为 null。本系统不持有它的所有权。</param>
        /// <param name="group">要挂入的组；<paramref name="hasGroup"/> 为 false 或凭证无效时不挂。</param>
        /// <param name="hasGroup">true 表示调用方传入了组参数。</param>
        /// <param name="cancellation">协作式取消源，不得为 null。成功结束时不调用 Cancel，取消路径会调用。</param>
        /// <returns>操作凭证；组已结束或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 或 <paramref name="cancellation"/> 为 null。</exception>
        internal AsyncHandle BeginWorker(IAsyncCallback callback, AsyncGroup group, bool hasGroup, CancellationSource cancellation)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (cancellation == null)
            {
                throw new ArgumentNullException(nameof(cancellation));
            }

            if (hasGroup && group.Owner != null && !IsGroupAlive(group))
            {
                this.Warning("异步操作组已结束，新的工作项被忽略。");
                return AsyncHandle.Invalid;
            }

            int index = AllocateSlot(OperationKind.Worker);
            if (index < 0)
            {
                return AsyncHandle.Invalid;
            }

            ref Slot slot = ref _slots[index];
            slot.Callback = callback;
            slot.Cancellation = cancellation;
            if (group.Owner != null)
            {
                AttachChild(group.Index, index);
            }

            return new AsyncHandle(this, index, slot.Version);
        }

        /// <summary>
        /// 把一个仍在等待的工作项放进派发队列。只在主拍调用。作业已取消或凭证过期时返回 false，
        /// 不写日志。真正的回调发生在随后的 <see cref="Tick(double)"/> 派发阶段。
        /// </summary>
        /// <param name="handle">工作项凭证。</param>
        /// <returns>放进派发队列时返回 true。</returns>
        internal bool TryCompleteWorker(AsyncHandle handle)
        {
            if (!TryGetIndex(handle, out int index))
            {
                return false;
            }

            if (_slots[index].Kind != OperationKind.Worker)
            {
                return false;
            }

            Enqueue(index, _slots[index].Version);
            return true;
        }

        /// <summary>查询操作是否仍在等待。完成、取消或凭证属于别的系统时返回 false。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>槽位仍然存在且版本匹配时返回 true。</returns>
        public bool IsPending(AsyncHandle handle)
        {
            return TryGetIndex(handle, out _);
        }

        /// <summary>
        /// 推进一拍：先扫描等待中的延迟，把到期的放进派发队列；再按队列顺序回调。
        /// <para>
        /// 热路径。按秒延迟只在增量是有限正数时累计，按帧延迟每拍固定减 1；嵌套调用直接返回。
        /// 回调抛出的异常被捕获并写 Error 日志，其它到期项继续回调。
        /// </para>
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的游戏时间增量，单位为秒。宿主暂停时传 0。</param>
        public void Tick(double deltaSeconds)
        {
            if (_isTicking)
            {
                return;
            }

            _isTicking = true;
            try
            {
                Scan(deltaSeconds);
                Dispatch();
            }
            finally
            {
                _isTicking = false;
            }
        }

        /// <summary>
        /// 取消全部操作和组并重新初始化空闲栈。用于场景切换或模块关闭，属于冷路径。
        /// 在 <see cref="Tick(double)"/> 或完成回调里调用会返回 false，不改变任何状态。
        /// </summary>
        /// <returns>清空成功时返回 true；正在 Tick 中时返回 false。</returns>
        public bool Clear()
        {
            if (_isTicking)
            {
                return false;
            }

            for (int i = 0; i < _slots.Length; i++)
            {
                ref Slot slot = ref _slots[i];
                CancellationSource? cancellation = slot.Cancellation;
                slot.Cancellation = null;
                if (cancellation != null)
                {
                    cancellation.Cancel();
                }

                slot.Callback = null;
                slot.Handler = null;
                slot.SimpleAction = null;
                slot.Kind = OperationKind.Free;
                slot.Remaining = 0d;
                slot.ParentGroup = -1;
                slot.FirstChild = -1;
                slot.NextSibling = -1;
                slot.PrevSibling = -1;
                slot.ChildCount = 0;
                slot.ScanIndex = -1;
                slot.Queued = false;
                slot.Version++;
                _freeSlots[i] = _slots.Length - 1 - i;
            }

            _freeCount = _slots.Length;
            _scanCount = 0;
            _aliveCount = 0;
            _dispatchHead = 0;
            _dispatchTail = 0;
            return true;
        }

        /// <summary>
        /// 接口回调版本：校验回调后分配槽位，把回调写进 <see cref="Slot.Callback"/>。
        /// 参数校验顺序是回调、时间或帧数、组，最后才取槽位，失败时不留半创建状态。
        /// </summary>
        /// <param name="amount">按秒操作是秒数，按帧操作是帧数。</param>
        /// <param name="callback">完成回调，不得为 null。</param>
        /// <param name="group">目标组；<paramref name="hasGroup"/> 为 false 时忽略。</param>
        /// <param name="kind">延迟类型。</param>
        /// <param name="hasGroup">true 表示调用方指定了一个组，需要校验。</param>
        /// <param name="parameterName">调用方公开方法的参数名，用于异常信息。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        private AsyncHandle CreateTimed(
            double amount,
            IAsyncCallback callback,
            AsyncGroup group,
            OperationKind kind,
            bool hasGroup,
            string parameterName)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            int index = CreateTimedSlot(amount, group, kind, hasGroup, parameterName);
            if (index < 0)
            {
                return AsyncHandle.Invalid;
            }

            _slots[index].Callback = callback;
            return new AsyncHandle(this, index, _slots[index].Version);
        }

        /// <summary>
        /// 带凭证的委托回调版本：校验委托后分配槽位，把委托写进 <see cref="Slot.Handler"/>。
        /// </summary>
        /// <param name="amount">按秒操作是秒数，按帧操作是帧数。</param>
        /// <param name="handler">完成回调，不得为 null。</param>
        /// <param name="group">目标组；<paramref name="hasGroup"/> 为 false 时忽略。</param>
        /// <param name="kind">延迟类型。</param>
        /// <param name="hasGroup">true 表示调用方指定了一个组，需要校验。</param>
        /// <param name="parameterName">调用方公开方法的参数名，用于异常信息。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        private AsyncHandle CreateTimed(
            double amount,
            Action<AsyncHandle> handler,
            AsyncGroup group,
            OperationKind kind,
            bool hasGroup,
            string parameterName)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            int index = CreateTimedSlot(amount, group, kind, hasGroup, parameterName);
            if (index < 0)
            {
                return AsyncHandle.Invalid;
            }

            _slots[index].Handler = handler;
            return new AsyncHandle(this, index, _slots[index].Version);
        }

        /// <summary>
        /// 无参委托回调版本：校验委托后分配槽位，把委托写进 <see cref="Slot.SimpleAction"/>。
        /// </summary>
        /// <param name="amount">按秒操作是秒数，按帧操作是帧数。</param>
        /// <param name="action">完成回调，不得为 null。</param>
        /// <param name="group">目标组；<paramref name="hasGroup"/> 为 false 时忽略。</param>
        /// <param name="kind">延迟类型。</param>
        /// <param name="hasGroup">true 表示调用方指定了一个组，需要校验。</param>
        /// <param name="parameterName">调用方公开方法的参数名，用于异常信息。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        private AsyncHandle CreateTimed(
            double amount,
            Action action,
            AsyncGroup group,
            OperationKind kind,
            bool hasGroup,
            string parameterName)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            int index = CreateTimedSlot(amount, group, kind, hasGroup, parameterName);
            if (index < 0)
            {
                return AsyncHandle.Invalid;
            }

            _slots[index].SimpleAction = action;
            return new AsyncHandle(this, index, _slots[index].Version);
        }

        /// <summary>
        /// 三个 <c>CreateTimed</c> 重载共用的槽位分配：校验时间或帧数、校验组，再从空闲栈取槽位挂到扫描表，
        /// 需要时挂进组。回调字段保持 null 由调用方填入。
        /// </summary>
        /// <param name="amount">按秒操作是秒数，按帧操作是帧数。</param>
        /// <param name="group">目标组；<paramref name="hasGroup"/> 为 false 时忽略。</param>
        /// <param name="kind">延迟类型。</param>
        /// <param name="hasGroup">true 表示调用方指定了一个组，需要校验。</param>
        /// <param name="parameterName">调用方公开方法的参数名，用于异常信息。</param>
        /// <returns>已挂到扫描表的槽位索引；组无效或容量满时返回 -1。</returns>
        /// <exception cref="ArgumentOutOfRangeException">秒数为负数、NaN、无穷大，或帧数小于 1。</exception>
        private int CreateTimedSlot(
            double amount,
            AsyncGroup group,
            OperationKind kind,
            bool hasGroup,
            string parameterName)
        {
            if (kind == OperationKind.DelaySeconds)
            {
                if (double.IsNaN(amount) || double.IsInfinity(amount) || amount < 0d)
                {
                    throw new ArgumentOutOfRangeException(parameterName, "延迟秒数必须是有限的非负数。");
                }
            }
            else if (amount < 1d)
            {
                throw new ArgumentOutOfRangeException(parameterName, "延迟帧数必须大于 0。");
            }

            if (hasGroup && group.Owner != null && !IsGroupAlive(group))
            {
                this.Warning("异步操作组已结束，新的延迟操作被忽略。");
                return -1;
            }

            int index = AllocateSlot(kind);
            if (index < 0)
            {
                return -1;
            }

            _slots[index].Remaining = amount;
            AddToScan(index);

            if (group.Owner != null)
            {
                AttachChild(group.Index, index);
            }

            return index;
        }

        /// <summary>从空闲栈取一个槽位并初始化成指定类型。</summary>
        /// <param name="kind">操作类型。</param>
        /// <returns>槽位索引；空闲栈为空时写 Warning 日志并返回 -1。</returns>
        private int AllocateSlot(OperationKind kind)
        {
            if (_freeCount == 0)
            {
                this.Warning("异步操作容量已满，新的操作被忽略。");
                return -1;
            }

            int index = _freeSlots[--_freeCount];
            ref Slot slot = ref _slots[index];
            slot.Callback = null;
            slot.Handler = null;
            slot.SimpleAction = null;
            slot.Cancellation = null;
            slot.Kind = kind;
            slot.Remaining = 0d;
            slot.ParentGroup = -1;
            slot.FirstChild = -1;
            slot.NextSibling = -1;
            slot.PrevSibling = -1;
            slot.ChildCount = 0;
            slot.ScanIndex = -1;
            slot.Queued = false;
            _aliveCount++;
            return index;
        }

        /// <summary>把延迟操作挂到扫描表末尾。组不进扫描表。</summary>
        /// <param name="index">槽位索引，必须是非组的活跃槽位。</param>
        private void AddToScan(int index)
        {
            ref Slot slot = ref _slots[index];
            slot.ScanIndex = _scanCount;
            _scanIndices[_scanCount++] = index;
        }

        /// <summary>
        /// 把槽位从扫描表移除，并把表尾元素换到空出的位置，保持 0.._scanCount-1 连续。
        /// 只在没有遍历扫描表时调用。
        /// </summary>
        /// <param name="index">槽位索引，必须仍在扫描表中。</param>
        private void RemoveFromScan(int index)
        {
            ref Slot slot = ref _slots[index];
            int position = slot.ScanIndex;
            if (position < 0)
            {
                return;
            }

            int last = --_scanCount;
            if (position != last)
            {
                int moved = _scanIndices[last];
                _scanIndices[position] = moved;
                _slots[moved].ScanIndex = position;
            }

            slot.ScanIndex = -1;
        }

        /// <summary>把子操作挂到组的孩子链头部。</summary>
        /// <param name="groupIndex">组槽位索引，必须是一个存在的组。</param>
        /// <param name="childIndex">子操作槽位索引，必须没有父组。</param>
        private void AttachChild(int groupIndex, int childIndex)
        {
            ref Slot group = ref _slots[groupIndex];
            ref Slot child = ref _slots[childIndex];
            child.ParentGroup = groupIndex;
            child.PrevSibling = -1;
            child.NextSibling = group.FirstChild;
            if (group.FirstChild >= 0)
            {
                _slots[group.FirstChild].PrevSibling = childIndex;
            }

            group.FirstChild = childIndex;
            group.ChildCount++;
        }

        /// <summary>
        /// 结束一个槽位：从扫描表和父组孩子链上摘除、让版本自增使旧凭证失效、归还空闲栈，
        /// 再通知父组。组自己结束时孩子链必须已经为空。
        /// </summary>
        /// <param name="index">要结束的槽位索引。</param>
        /// <param name="cancelWork">true 表示这是取消路径，需要通知工作线程上的取消源；正常完成传 false。</param>
        private void TerminateSlot(int index, bool cancelWork)
        {
            ref Slot slot = ref _slots[index];
            CancellationSource? cancellation = slot.Cancellation;
            slot.Cancellation = null;
            if (cancelWork && cancellation != null)
            {
                cancellation.Cancel();
            }

            int parent = slot.ParentGroup;
            int previous = slot.PrevSibling;
            int next = slot.NextSibling;

            if (slot.ScanIndex >= 0)
            {
                RemoveFromScan(index);
            }

            if (parent >= 0)
            {
                ref Slot parentSlot = ref _slots[parent];
                if (previous >= 0)
                {
                    _slots[previous].NextSibling = next;
                }
                else
                {
                    parentSlot.FirstChild = next;
                }

                if (next >= 0)
                {
                    _slots[next].PrevSibling = previous;
                }

                if (parentSlot.ChildCount > 0)
                {
                    parentSlot.ChildCount--;
                }
            }

            slot.Callback = null;
            slot.Handler = null;
            slot.SimpleAction = null;
            slot.Kind = OperationKind.Free;
            slot.Remaining = 0d;
            slot.ParentGroup = -1;
            slot.FirstChild = -1;
            slot.NextSibling = -1;
            slot.PrevSibling = -1;
            slot.ChildCount = 0;
            slot.ScanIndex = -1;
            slot.Queued = false;
            slot.Version++;
            _freeSlots[_freeCount++] = index;
            _aliveCount--;

            if (parent >= 0)
            {
                OnChildTerminated(parent);
            }
        }

        /// <summary>
        /// 子操作结束后检查父组：没有待完成子操作且挂了回调时，把组放进派发队列。
        /// 组被取消时回调已经清空，因此这里不会把取消的组重新排进队列。
        /// </summary>
        /// <param name="groupIndex">父组槽位索引。</param>
        private void OnChildTerminated(int groupIndex)
        {
            ref Slot group = ref _slots[groupIndex];
            if (group.Kind != OperationKind.Group || group.ChildCount != 0 || group.Callback == null)
            {
                return;
            }

            Enqueue(groupIndex, group.Version);
        }

        /// <summary>
        /// 取消组：先清空完成回调，再逐个结束子操作，最后归还组槽位。
        /// 子操作结束时看到回调为空，不会把组重新排进派发队列。
        /// </summary>
        /// <param name="index">组槽位索引，调用方已经确认它是一个存在的组。</param>
        /// <returns>总是返回 true。</returns>
        private bool CancelGroupInternal(int index)
        {
            ref Slot group = ref _slots[index];
            if (group.Kind != OperationKind.Group)
            {
                return false;
            }

            group.Callback = null;
            while (group.FirstChild >= 0)
            {
                TerminateSlot(group.FirstChild, true);
            }

            TerminateSlot(index, true);
            return true;
        }

        /// <summary>
        /// 扫描阶段：遍历等待中的延迟，累计时间或帧数，把到期的放进派发队列。此方法内不执行任何用户代码，
        /// 因此扫描期间扫描表不会变化。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量。非有限正数时按秒延迟不累计，按帧延迟仍然推进。</param>
        private void Scan(double deltaSeconds)
        {
            bool advanceSeconds = deltaSeconds > 0d && !double.IsInfinity(deltaSeconds);
            for (int i = 0; i < _scanCount; i++)
            {
                int index = _scanIndices[i];
                ref Slot slot = ref _slots[index];
                if (slot.Kind == OperationKind.DelaySeconds)
                {
                    if (!advanceSeconds)
                    {
                        continue;
                    }

                    slot.Remaining -= deltaSeconds;
                }
                else
                {
                    slot.Remaining -= 1d;
                }

                if (slot.Remaining <= 0d)
                {
                    Enqueue(index, slot.Version);
                }
            }
        }

        /// <summary>
        /// 派发阶段：按队列顺序结束到期槽位并回调。回调可能取消同拍其它到期项、创建新操作、
        /// 给组挂回调；被取消的到期项在这里按版本跳过，新建操作最早下一拍完成。
        /// </summary>
        private void Dispatch()
        {
            while (_dispatchHead < _dispatchTail)
            {
                DispatchEntry entry = _dispatch[_dispatchHead++];
                int index = entry.Index;
                if ((uint)index >= (uint)_slots.Length)
                {
                    continue;
                }

                ref Slot slot = ref _slots[index];
                if (slot.Kind == OperationKind.Free || slot.Version != entry.Version || !slot.Queued)
                {
                    // 已经取消，或槽位被复用。
                    continue;
                }

                slot.Queued = false;

                if (slot.Kind == OperationKind.Group)
                {
                    // 排队后同一拍又挂了子操作，本次完成作废，子操作结束后会重新排队。
                    if (slot.ChildCount != 0 || slot.Callback == null)
                    {
                        continue;
                    }
                }

                IAsyncCallback? callback = slot.Callback;
                Action<AsyncHandle>? handler = slot.Handler;
                Action? action = slot.SimpleAction;
                AsyncHandle handle = new AsyncHandle(this, index, slot.Version);

                // 先归还槽位再回调：回调里看到的凭证已经失效，槽位也可以立刻被新操作复用。
                // 正常完成不把取消源标成已取消，作业如果还持有令牌，不会在回调期间突然变成取消。
                TerminateSlot(index, false);
                try
                {
                    if (callback != null)
                    {
                        callback.OnCompleted(handle);
                    }
                    else if (handler != null)
                    {
                        handler(handle);
                    }
                    else if (action != null)
                    {
                        action();
                    }
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                }
            }

            _dispatchHead = 0;
            _dispatchTail = 0;
        }

        /// <summary>
        /// 把一个槽位放进派发队列。同一个槽位在派发前只排一次；队列尾部满时先把已派发部分移到头部，
        /// 仍然满则写 Warning 并放弃本次完成。
        /// </summary>
        /// <param name="index">槽位索引。</param>
        /// <param name="version">入队时的槽位版本号，派发时用来跳过已复用的槽位。</param>
        private void Enqueue(int index, int version)
        {
            ref Slot slot = ref _slots[index];
            if (slot.Queued)
            {
                return;
            }

            if (_dispatchTail == _dispatch.Length)
            {
                CompactDispatch();
                if (_dispatchTail == _dispatch.Length)
                {
                    this.Warning("异步完成队列已满，本次完成被丢弃。");
                    return;
                }
            }

            slot.Queued = true;
            _dispatch[_dispatchTail++] = new DispatchEntry(index, version);
        }

        /// <summary>
        /// 把派发队列里尚未派发的部分移到数组头部，腾出尾部空间。只在派发队列尾部已满时调用。
        /// </summary>
        private void CompactDispatch()
        {
            if (_dispatchHead == 0)
            {
                return;
            }

            int count = _dispatchTail - _dispatchHead;
            if (count > 0)
            {
                Array.Copy(_dispatch, _dispatchHead, _dispatch, 0, count);
            }

            _dispatchHead = 0;
            _dispatchTail = count;
        }

        /// <summary>校验操作凭证并把槽位索引带出。所属系统、索引、状态或版本不匹配时返回 false。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <param name="index">有效时写入槽位索引，否则为 -1。</param>
        /// <returns>凭证指向一个当前存在的操作或组时返回 true。</returns>
        private bool TryGetIndex(AsyncHandle handle, out int index)
        {
            index = -1;
            if (!ReferenceEquals(handle.Owner, this))
            {
                return false;
            }

            int candidate = handle.Index;
            if ((uint)candidate >= (uint)_slots.Length)
            {
                return false;
            }

            ref Slot slot = ref _slots[candidate];
            if (slot.Kind == OperationKind.Free || slot.Version != handle.Version)
            {
                return false;
            }

            index = candidate;
            return true;
        }

        /// <summary>校验组凭证：所属系统、索引、类型和版本都匹配时返回 true。</summary>
        /// <param name="group">组凭证。</param>
        /// <returns>凭证仍指向一个存在的组时返回 true。</returns>
        internal bool IsGroupAlive(AsyncGroup group)
        {
            if (!ReferenceEquals(group.Owner, this))
            {
                return false;
            }

            int candidate = group.Index;
            if ((uint)candidate >= (uint)_slots.Length)
            {
                return false;
            }

            ref Slot slot = ref _slots[candidate];
            return slot.Kind == OperationKind.Group && slot.Version == group.Version;
        }

        /// <summary>读取组的待完成子操作数量。组已释放时返回 0。</summary>
        /// <param name="group">组凭证。</param>
        /// <returns>子操作数量；组无效时为 0。</returns>
        internal int GetPendingChildCount(AsyncGroup group)
        {
            return IsGroupAlive(group) ? _slots[group.Index].ChildCount : 0;
        }

        /// <summary>槽位类型。</summary>
        private enum OperationKind
        {
            /// <summary>槽位空闲，可以被下一次创建取出复用。</summary>
            Free = 0,

            /// <summary>按秒计算的延迟。</summary>
            DelaySeconds = 1,

            /// <summary>按拍计算的延迟。</summary>
            DelayFrames = 2,

            /// <summary>取消作用域与组合等待点。</summary>
            Group = 3,

            /// <summary>工作线程作业。不进扫描表，完成后由外部放进派发队列。</summary>
            Worker = 4,
        }

        /// <summary>
        /// 一个操作或组槽位。整个数组在构造时一次分配，槽位复用时只重置字段，不为单个操作分配对象。
        /// 三种完成回调字段互斥，延迟和工作项只设置其中一个；组只用 <see cref="Callback"/> 接 <c>WhenAll</c>。
        /// </summary>
        private struct Slot
        {
            /// <summary>接口回调。空闲时为 null；用委托创建延迟时也是 null；组在挂 WhenAll 之前为 null。</summary>
            public IAsyncCallback? Callback;

            /// <summary>带操作凭证的委托回调。空闲、接口回调和无参委托时为 null。</summary>
            public Action<AsyncHandle>? Handler;

            /// <summary>无参委托回调。空闲、接口回调和两参委托时为 null。</summary>
            public Action? SimpleAction;

            /// <summary>工作项的取消源。只有 <see cref="OperationKind.Worker"/> 使用，结束时置空。</summary>
            public CancellationSource? Cancellation;

            /// <summary>槽位类型，决定扫描和结束方式。</summary>
            public OperationKind Kind;

            /// <summary>剩余秒数或剩余拍数，按秒和按帧的延迟各用一种含义。</summary>
            public double Remaining;

            /// <summary>父组槽位索引；不属于任何组时为 -1。</summary>
            public int ParentGroup;

            /// <summary>组的孩子链头索引；非组或没有子操作时为 -1。</summary>
            public int FirstChild;

            /// <summary>孩子链上的下一个兄弟索引；没有时为 -1。</summary>
            public int NextSibling;

            /// <summary>孩子链上的上一个兄弟索引；没有时为 -1。</summary>
            public int PrevSibling;

            /// <summary>组内待完成的子操作数量。子操作不管完成还是取消都会减一。</summary>
            public int ChildCount;

            /// <summary>槽位在活跃扫描表中的位置；不参与扫描时为 -1。用于 O(1) 移除。</summary>
            public int ScanIndex;

            /// <summary>是否已经在派发队列里。保证同一个槽位在派发前只排一次。</summary>
            public bool Queued;

            /// <summary>槽位版本号。每次释放时自增，用来让旧凭证失效。</summary>
            public int Version;
        }

        /// <summary>派发队列项，记录槽位索引和入队时的版本号。</summary>
        private readonly struct DispatchEntry
        {
            /// <summary>槽位索引。</summary>
            public readonly int Index;

            /// <summary>入队时的槽位版本号。</summary>
            public readonly int Version;

            /// <summary>创建派发队列项。</summary>
            /// <param name="index">槽位索引。</param>
            /// <param name="version">入队时的槽位版本号。</param>
            public DispatchEntry(int index, int version)
            {
                Index = index;
                Version = version;
            }
        }
    }
}
