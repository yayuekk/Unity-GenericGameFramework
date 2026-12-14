using System;
using GameFramework.Async;
using GameFramework.Threading;

namespace GameFramework.Runtime.Async
{
    /// <summary>
    /// 异步模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器都通过本类型创建延迟、
    /// 组合等待、取消作用域和工作线程作业，不持有 <see cref="AsyncModule"/>，也不自己创建 <see cref="AsyncSystem"/>。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入；
    /// 每拍由组合根通过 <c>TickDriver</c> 调用模块的 <c>OnTick</c>，本类型不驱动异步，也不暴露 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，
    /// 不释放模块。所有成员只做一次转发，创建和取消是冷路径，每次调用的分配为零。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class AsyncService
    {
        /// <summary>已装入的异步服务。为 null 表示组合根还没初始化。</summary>
        private static IAsyncService? _service;

        /// <summary>是否已装入异步服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>尚未结束的延迟操作与组的数量。</summary>
        public static int PendingCount
        {
            get { return CurrentOrThrow.PendingCount; }
        }

        /// <summary>同时存在的操作与组的上限，由组合根在启动期确定，不扩容。</summary>
        public static int Capacity
        {
            get { return CurrentOrThrow.Capacity; }
        }

        /// <summary>创建一个取消作用域，也用作组合等待点。冷路径，不分配；容量满时返回 <see cref="AsyncGroup.Invalid"/>。</summary>
        /// <returns>组凭证。用完后调用 <see cref="CancelGroup"/> 归还槽位。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncGroup CreateGroup()
        {
            return CurrentOrThrow.CreateGroup();
        }

        /// <summary>取消组、组内全部子操作并归还组槽位。已挂的 <see cref="WhenAll"/> 回调不会执行。</summary>
        /// <param name="group">目标组。</param>
        /// <returns>真正取消了一个存在的组时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool CancelGroup(AsyncGroup group)
        {
            return CurrentOrThrow.CancelGroup(group);
        }

        /// <summary>创建按秒计算的延迟，到期时在主拍回调一次。冷路径，不分配。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="callback">完成回调，不得为 null。本类型不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle Delay(double seconds, IAsyncCallback callback)
        {
            return CurrentOrThrow.Delay(seconds, callback);
        }

        /// <summary>创建按秒计算的延迟并挂进组；组取消时操作一并取消。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="callback">完成回调，不得为 null。本类型不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle Delay(double seconds, IAsyncCallback callback, AsyncGroup group)
        {
            return CurrentOrThrow.Delay(seconds, callback, group);
        }

        /// <summary>创建按秒计算的延迟，用带操作凭证的委托接收完成回调。冷路径；委托本身由调用方创建。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">完成回调，不得为 null。本类型只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle Delay(double seconds, Action<AsyncHandle> handler)
        {
            return CurrentOrThrow.Delay(seconds, handler);
        }

        /// <summary>创建按秒计算的延迟，用无参委托接收完成回调。冷路径；委托本身由调用方创建。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="action">完成回调，不得为 null。本类型只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle Delay(double seconds, Action action)
        {
            return CurrentOrThrow.Delay(seconds, action);
        }

        /// <summary>创建按秒计算的延迟并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">完成回调，不得为 null。本类型只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle Delay(double seconds, Action<AsyncHandle> handler, AsyncGroup group)
        {
            return CurrentOrThrow.Delay(seconds, handler, group);
        }

        /// <summary>创建按秒计算的延迟并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="action">完成回调，不得为 null。本类型只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> 是负数、NaN 或无穷大。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle Delay(double seconds, Action action, AsyncGroup group)
        {
            return CurrentOrThrow.Delay(seconds, action, group);
        }

        /// <summary>创建按拍计算的延迟，经过指定拍数后在主拍回调一次；暂停时仍然推进帧数。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本类型不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle DelayFrames(int frames, IAsyncCallback callback)
        {
            return CurrentOrThrow.DelayFrames(frames, callback);
        }

        /// <summary>创建按拍计算的延迟并挂进组；组取消时操作一并取消。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本类型不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle DelayFrames(int frames, IAsyncCallback callback, AsyncGroup group)
        {
            return CurrentOrThrow.DelayFrames(frames, callback, group);
        }

        /// <summary>创建按拍计算的延迟，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本类型只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler)
        {
            return CurrentOrThrow.DelayFrames(frames, handler);
        }

        /// <summary>创建按拍计算的延迟，用无参委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本类型只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle DelayFrames(int frames, Action action)
        {
            return CurrentOrThrow.DelayFrames(frames, action);
        }

        /// <summary>创建按拍计算的延迟并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本类型只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler, AsyncGroup group)
        {
            return CurrentOrThrow.DelayFrames(frames, handler, group);
        }

        /// <summary>创建按拍计算的延迟并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本类型只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> 小于 1。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle DelayFrames(int frames, Action action, AsyncGroup group)
        {
            return CurrentOrThrow.DelayFrames(frames, action, group);
        }

        /// <summary>等待下一拍完成。</summary>
        /// <param name="callback">完成回调，不得为 null。本类型不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle NextFrame(IAsyncCallback callback)
        {
            return CurrentOrThrow.NextFrame(callback);
        }

        /// <summary>等待下一拍完成并挂进组。</summary>
        /// <param name="callback">完成回调，不得为 null。本类型不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle NextFrame(IAsyncCallback callback, AsyncGroup group)
        {
            return CurrentOrThrow.NextFrame(callback, group);
        }

        /// <summary>等待下一拍完成，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="handler">完成回调，不得为 null。本类型只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle NextFrame(Action<AsyncHandle> handler)
        {
            return CurrentOrThrow.NextFrame(handler);
        }

        /// <summary>等待下一拍完成，用无参委托接收完成回调。</summary>
        /// <param name="action">完成回调，不得为 null。本类型只保存引用。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle NextFrame(Action action)
        {
            return CurrentOrThrow.NextFrame(action);
        }

        /// <summary>等待下一拍完成并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="handler">完成回调，不得为 null。本类型只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="handler"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle NextFrame(Action<AsyncHandle> handler, AsyncGroup group)
        {
            return CurrentOrThrow.NextFrame(handler, group);
        }

        /// <summary>等待下一拍完成并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="action">完成回调，不得为 null。本类型只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写 Warning 日志。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="action"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle NextFrame(Action action, AsyncGroup group)
        {
            return CurrentOrThrow.NextFrame(action, group);
        }

        /// <summary>
        /// 把作业提交到工作线程，完成后在主拍回调一次。冷路径，不分配。本调用不等待作业结束。
        /// </summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。取消和异常都不会调用它。</param>
        /// <returns>操作凭证；模块已关闭或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback)
        {
            return CurrentOrThrow.RunOnWorker(job, callback);
        }

        /// <summary>把作业提交到工作线程并挂进组。冷路径，不分配。组取消时作业收到取消，主拍不回调。</summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组已结束或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, AsyncGroup group)
        {
            return CurrentOrThrow.RunOnWorker(job, callback, group);
        }

        /// <summary>
        /// 把作业按指定优先级提交到工作线程。冷路径，不分配。本调用不等待作业结束。
        /// </summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。取消和异常都不会调用它。</param>
        /// <param name="priority">全局队列优先级。</param>
        /// <returns>操作凭证；模块已关闭或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, TaskPriority priority)
        {
            return CurrentOrThrow.RunOnWorker(job, callback, priority);
        }

        /// <summary>把作业按指定优先级提交到工作线程并挂进组。冷路径，不分配。</summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <param name="priority">全局队列优先级。</param>
        /// <returns>操作凭证；组已结束或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="job"/> 或 <paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, AsyncGroup group, TaskPriority priority)
        {
            return CurrentOrThrow.RunOnWorker(job, callback, group, priority);
        }

        /// <summary>给组挂上「全部子操作进入终态」回调。子操作完成或被取消都算结束，只有第一次调用生效。</summary>
        /// <param name="group">目标组。</param>
        /// <param name="callback">完成回调，不得为 null。组被取消时不会回调。</param>
        /// <returns>回调挂上时返回 true；组无效或已经挂过回调返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool WhenAll(AsyncGroup group, IAsyncCallback callback)
        {
            return CurrentOrThrow.WhenAll(group, callback);
        }

        /// <summary>取消操作并立即归还槽位；取消的操作不会回调。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>真正取消了一个等待中的操作时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Cancel(AsyncHandle handle)
        {
            return CurrentOrThrow.Cancel(handle);
        }

        /// <summary>查询操作是否仍在等待。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>仍在等待时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool IsPending(AsyncHandle handle)
        {
            return CurrentOrThrow.IsPending(handle);
        }

        /// <summary>取消全部操作与组。用于场景切换或退出；在 Tick 或完成回调里调用返回 false，不改变状态。</summary>
        /// <returns>清空成功时返回 true；正在 Tick 中时返回 false。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Clear()
        {
            return CurrentOrThrow.Clear();
        }

        /// <summary>
        /// 装入异步服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">异步服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IAsyncService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("异步服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下异步服务。只由组合根在停止 Tick、取消全部异步操作之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检，
        /// 避免一个模块装上、另一个模块冲突时留下半装状态。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(IAsyncService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static IAsyncService CurrentOrThrow
        {
            get
            {
                IAsyncService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "异步服务未初始化：Runtime 组合根先调用 AsyncService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
