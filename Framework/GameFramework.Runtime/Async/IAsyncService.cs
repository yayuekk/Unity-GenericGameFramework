using System;
using GameFramework.Async;
using GameFramework.Threading;

namespace GameFramework.Runtime.Async
{
    /// <summary>
    /// 异步模块接口，位于 Runtime。上层（Unity、XLua、Lua、服务器）只依赖本接口，
    /// 通过静态类 <see cref="AsyncService"/> 取用，不创建 <see cref="AsyncSystem"/>，也不自己驱动。
    /// <para>
    /// 能力范围：延迟、下一拍、组合等待、取消作用域，以及 <see cref="RunOnWorker(IWorkerJob, IAsyncCallback)"/> 把作业交给工作线程。
    /// 延迟只在主拍推进。工作项在工作线程上执行，完成回调仍回到主拍。调用本接口不会等待工作线程。
    /// </para>
    /// <para>
    /// 延迟和下一拍的完成回调有三种注册方式，时间、取消和组语义完全一致：
    /// <see cref="IAsyncCallback"/> 接口、带操作凭证的委托、无参委托。工作线程作业的回调仍只收
    /// <see cref="IAsyncCallback"/>。委托在创建时按值保存，多播委托（事件）按注册顺序调用；
    /// 委托本身由调用方创建，反复提交请缓存到字段。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁；<c>Tick</c> 不进本接口，由组合根驱动。
    /// </para>
    /// </summary>
    public interface IAsyncService
    {
        /// <summary>尚未结束的延迟操作与组的数量。</summary>
        int PendingCount { get; }

        /// <summary>同时存在的操作与组的上限，由组合根在启动期确定，不扩容。</summary>
        int Capacity { get; }

        /// <summary>创建一个取消作用域，也用作组合等待点。容量满时返回 <see cref="AsyncGroup.Invalid"/>。</summary>
        /// <returns>组凭证。用完后调用 <see cref="CancelGroup"/> 归还槽位。</returns>
        AsyncGroup CreateGroup();

        /// <summary>取消组、组内全部子操作并归还组槽位。已挂的 <see cref="WhenAll"/> 回调不会执行。</summary>
        /// <param name="group">目标组。</param>
        /// <returns>真正取消了一个存在的组时返回 true。</returns>
        bool CancelGroup(AsyncGroup group);

        /// <summary>创建按秒计算的延迟，到期时在主拍回调一次。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="callback">完成回调，不得为 null。本接口不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle Delay(double seconds, IAsyncCallback callback);

        /// <summary>创建按秒计算的延迟并挂进组；组取消时操作一并取消。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="callback">完成回调，不得为 null。本接口不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle Delay(double seconds, IAsyncCallback callback, AsyncGroup group);

        /// <summary>
        /// 创建按秒计算的延迟，用带操作凭证的委托接收完成回调；等同于接口重载的委托版本。
        /// 委托在创建时按值保存，多播委托按注册顺序调用，之后再对原委托 <c>+=</c> 不影响已创建的延迟。
        /// </summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">完成回调，不得为 null。本接口只保存引用，完成后由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle Delay(double seconds, Action<AsyncHandle> handler);

        /// <summary>创建按秒计算的延迟，用无参委托接收完成回调。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="action">完成回调，不得为 null。本接口只保存引用，完成后由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle Delay(double seconds, Action action);

        /// <summary>创建按秒计算的延迟并挂进组，用带操作凭证的委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">完成回调，不得为 null。本接口只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle Delay(double seconds, Action<AsyncHandle> handler, AsyncGroup group);

        /// <summary>创建按秒计算的延迟并挂进组，用无参委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="action">完成回调，不得为 null。本接口只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle Delay(double seconds, Action action, AsyncGroup group);

        /// <summary>创建按拍计算的延迟，经过指定拍数后在主拍回调一次。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本接口不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle DelayFrames(int frames, IAsyncCallback callback);

        /// <summary>创建按拍计算的延迟并挂进组；组取消时操作一并取消。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="callback">完成回调，不得为 null。本接口不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle DelayFrames(int frames, IAsyncCallback callback, AsyncGroup group);

        /// <summary>创建按拍计算的延迟，用带操作凭证的委托接收完成回调；暂停时仍然推进帧数。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本接口只保存引用，完成后由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler);

        /// <summary>创建按拍计算的延迟，用无参委托接收完成回调。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本接口只保存引用，完成后由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle DelayFrames(int frames, Action action);

        /// <summary>创建按拍计算的延迟并挂进组，用带操作凭证的委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="handler">完成回调，不得为 null。本接口只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle DelayFrames(int frames, Action<AsyncHandle> handler, AsyncGroup group);

        /// <summary>创建按拍计算的延迟并挂进组，用无参委托接收完成回调；组取消时操作一并取消。</summary>
        /// <param name="frames">延迟拍数，必须大于 0。</param>
        /// <param name="action">完成回调，不得为 null。本接口只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle DelayFrames(int frames, Action action, AsyncGroup group);

        /// <summary>等待下一拍完成。</summary>
        /// <param name="callback">完成回调，不得为 null。本接口不持有它的所有权。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle NextFrame(IAsyncCallback callback);

        /// <summary>等待下一拍完成并挂进组。</summary>
        /// <param name="callback">完成回调，不得为 null。本接口不持有它的所有权。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle NextFrame(IAsyncCallback callback, AsyncGroup group);

        /// <summary>等待下一拍完成，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="handler">完成回调，不得为 null。本接口只保存引用，完成后由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle NextFrame(Action<AsyncHandle> handler);

        /// <summary>等待下一拍完成，用无参委托接收完成回调。</summary>
        /// <param name="action">完成回调，不得为 null。本接口只保存引用，完成后由调用方释放。</param>
        /// <returns>操作凭证；容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle NextFrame(Action action);

        /// <summary>等待下一拍完成并挂进组，用带操作凭证的委托接收完成回调。</summary>
        /// <param name="handler">完成回调，不得为 null。本接口只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle NextFrame(Action<AsyncHandle> handler, AsyncGroup group);

        /// <summary>等待下一拍完成并挂进组，用无参委托接收完成回调。</summary>
        /// <param name="action">完成回调，不得为 null。本接口只保存引用。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组无效或容量满时返回 <see cref="AsyncHandle.Invalid"/> 并写日志。</returns>
        AsyncHandle NextFrame(Action action, AsyncGroup group);

        /// <summary>
        /// 把作业提交到工作线程，完成后在主拍回调一次。本调用不等待作业结束。
        /// 取消后凭证立即失效，工作线程要自己查询令牌才会停。作业抛异常时不回调。
        /// </summary>
        /// <param name="job">工作线程作业，不得为 null。执行期间调用方不得再改它的输入字段。</param>
        /// <param name="callback">主拍完成回调，不得为 null。取消和异常都不会调用它。</param>
        /// <returns>操作凭证；模块已关闭或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback);

        /// <summary>把作业提交到工作线程并挂进组。组取消时作业收到取消，主拍不回调。</summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <returns>操作凭证；组已结束或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, AsyncGroup group);

        /// <summary>
        /// 把作业按指定优先级提交到工作线程。外部线程提交时高优先级先于普通、普通先于低。
        /// 本调用不等待作业结束。取消后凭证立即失效。
        /// </summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。取消和异常都不会调用它。</param>
        /// <param name="priority">全局队列优先级。工作线程自己再派发的后续工作进本地队列。</param>
        /// <returns>操作凭证；模块已关闭或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, TaskPriority priority);

        /// <summary>把作业按指定优先级提交到工作线程并挂进组。</summary>
        /// <param name="job">工作线程作业，不得为 null。</param>
        /// <param name="callback">主拍完成回调，不得为 null。</param>
        /// <param name="group">要挂入的组；传 <see cref="AsyncGroup.Invalid"/> 表示不挂组。</param>
        /// <param name="priority">全局队列优先级。</param>
        /// <returns>操作凭证；组已结束或容量满时返回 <see cref="AsyncHandle.Invalid"/>。</returns>
        AsyncHandle RunOnWorker(IWorkerJob job, IAsyncCallback callback, AsyncGroup group, TaskPriority priority);

        /// <summary>
        /// 给组挂上「全部子操作进入终态」回调。子操作完成或被取消都算结束。
        /// 只有第一次调用生效；组内此刻没有子操作时，回调在下一拍派发阶段执行。
        /// </summary>
        /// <param name="group">目标组。</param>
        /// <param name="callback">完成回调，不得为 null。组被取消时不会回调。</param>
        /// <returns>回调挂上时返回 true。</returns>
        bool WhenAll(AsyncGroup group, IAsyncCallback callback);

        /// <summary>取消操作并立即归还槽位；取消的操作不会回调。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>真正取消了一个等待中的操作时返回 true。</returns>
        bool Cancel(AsyncHandle handle);

        /// <summary>查询操作是否仍在等待。</summary>
        /// <param name="handle">操作凭证。</param>
        /// <returns>仍在等待时返回 true。</returns>
        bool IsPending(AsyncHandle handle);

        /// <summary>取消全部操作与组，用于场景切换或模块关闭；正在 Tick 中调用返回 false。</summary>
        /// <returns>清空成功时返回 true。</returns>
        bool Clear();
    }
}
