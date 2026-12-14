using System;
using GameFramework.Runtime.Time;
using GameFramework.Time;
using GameFramework.Timer;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的时间与计时器入口，位于 XLua 层。把 <see cref="TimeService"/> 的只读时间、固定间隔计时器和
    /// 边界订阅收成 Lua 可调用的形状，回调统一用 <see cref="LuaFunction"/>，不需要生成委托桥。
    /// <para>
    /// 职责：解析 Lua 回调、保存回调适配器、在取消或结束时释放回调引用。不创建模块，也不驱动 Tick；
    /// 时间和计时器仍由组合根每拍推进。
    /// </para>
    /// <para>
    /// 寿命与分配：返回的 <see cref="LuaTimer"/> 和 <see cref="LuaTimeSubscription"/> 由 Lua 持有，
    /// 内部回调适配器持有一个 <c>LuaFunction</c> 引用，必须调用 <c>Cancel</c> 或 <c>Dispose</c> 归还。
    /// 注册和取消属于冷路径，允许分配；到期回调在主拍触发。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public static class LuaTime
    {
        /// <summary>UTC 时间的 Unix 毫秒数。Lua 没有原生日期类型，统一用毫秒数字传递。</summary>
        public static double NowUnixMilliseconds
        {
            get { return new DateTimeOffset(TimeService.UtcNow).ToUnixTimeMilliseconds(); }
        }

        /// <summary>本拍有效增量秒数，暂停时为 0。</summary>
        public static double DeltaSeconds
        {
            get { return TimeService.DeltaSeconds; }
        }

        /// <summary>组合根创建以来累计的有效增量秒数。</summary>
        public static double TotalSeconds
        {
            get { return TimeService.TotalSeconds; }
        }

        /// <summary>已经完成的 Tick 次数。</summary>
        public static long FrameCount
        {
            get { return TimeService.FrameCount; }
        }

        /// <summary>尚未取消的计时器数量，包含暂停中的计时器。</summary>
        public static int ActiveTimerCount
        {
            get { return TimeService.ActiveTimerCount; }
        }

        /// <summary>
        /// 创建固定间隔计时器。到期时在主拍调用 Lua 回调一次；无限计时器每次回调前都复用同一份回调引用。
        /// </summary>
        /// <param name="type">固定间隔类型；只支持整秒、整分、整小时。</param>
        /// <param name="repeatCount">总回调次数，传 -1 表示无限循环。</param>
        /// <param name="handler">Lua 回调，不得为 null。本方法保存引用，取消或正常结束时释放。</param>
        /// <returns>计时器句柄。参数非法或 Lua 模块已关闭时返回 null。</returns>
        public static LuaTimer Schedule(TimerType type, int repeatCount, LuaFunction handler)
        {
            if (handler == null)
            {
                Logging.Log.Warning("LuaTime.Schedule 忽略空回调。");
                return null;
            }

            LuaTimerListener listener = new LuaTimerListener(handler, repeatCount);
            TimerId id;
            try
            {
                id = TimeService.Schedule(type, repeatCount, listener);
            }
            catch (Exception exception)
            {
                listener.Dispose();
                Logging.Log.Error(exception);
                return null;
            }

            if (!id.IsValid)
            {
                listener.Dispose();
                return null;
            }

            return new LuaTimer(id, listener);
        }

        /// <summary>
        /// 订阅整分、整点或整天边界。边界只在跨过时通知一次，卡顿后跨过多条同类边界也只通知最近一条。
        /// </summary>
        /// <param name="kinds">要订阅的边界组合，不能是 <see cref="TimeBoundaryKind.None"/>。</param>
        /// <param name="handler">Lua 回调，不得为 null。收到边界时参数为边界类型和 UTC 毫秒数。</param>
        /// <returns>取消凭证；参数非法或容量满时返回 null。</returns>
        public static LuaTimeSubscription Subscribe(TimeBoundaryKind kinds, LuaFunction handler)
        {
            if (handler == null)
            {
                Logging.Log.Warning("LuaTime.Subscribe 忽略空回调。");
                return null;
            }

            if (kinds == TimeBoundaryKind.None)
            {
                Logging.Log.Warning("LuaTime.Subscribe 忽略空边界组合。");
                LuaBridge.Release(ref handler);
                return null;
            }

            LuaTimeBoundaryListener listener = new LuaTimeBoundaryListener(handler);
            TimeSubscription subscription;
            try
            {
                subscription = TimeService.Subscribe(kinds, listener);
            }
            catch (Exception exception)
            {
                listener.Dispose();
                Logging.Log.Error(exception);
                return null;
            }

            if (!subscription.IsValid)
            {
                listener.Dispose();
                return null;
            }

            return new LuaTimeSubscription(subscription, listener);
        }

        /// <summary>取消全部计时器。正在回调中调用会被底层拒绝并返回 false。</summary>
        /// <returns>清空成功返回 true。</returns>
        public static bool ClearTimers()
        {
            return TimeService.ClearTimers();
        }
    }

    /// <summary>
    /// Lua 持有的计时器句柄，位于 XLua 层。保存计时器凭证和回调适配器，提供暂停、恢复、取消和释放。
    /// <para>
    /// 寿命：由 <see cref="LuaTime.Schedule"/> 创建并交给 Lua；取消、正常结束或释放后内部
    /// <c>LuaFunction</c> 引用被归还，重复取消是空操作。
    /// </para>
    /// <para>线程：只允许 Unity 主线程使用，没有锁。</para>
    /// </summary>
    public sealed class LuaTimer : IDisposable
    {
        /// <summary>底层计时器凭证。取消或结束后不再指向活动计时器。</summary>
        private TimerId _id;

        /// <summary>Lua 回调适配器。取消或释放后置为 null。</summary>
        private LuaTimerListener _listener;

        /// <summary>创建计时器句柄。只由 <see cref="LuaTime"/> 调用。</summary>
        /// <param name="id">已经注册成功的计时器凭证。</param>
        /// <param name="listener">回调适配器，本类型取得所有权。</param>
        internal LuaTimer(TimerId id, LuaTimerListener listener)
        {
            _id = id;
            _listener = listener;
        }

        /// <summary>计时器是否仍在运行，包含暂停中的状态。</summary>
        public bool IsActive
        {
            get { return _id.IsValid && TimeService.IsTimerAlive(_id); }
        }

        /// <summary>暂停计时器，已累计时间保留。暂停后 <see cref="IsActive"/> 仍为 true。</summary>
        /// <returns>句柄有效时返回 true。</returns>
        public bool Pause()
        {
            return _id.IsValid && TimeService.Pause(_id);
        }

        /// <summary>恢复暂停中的计时器，从下一拍继续累计。</summary>
        /// <returns>句柄有效时返回 true。</returns>
        public bool Resume()
        {
            return _id.IsValid && TimeService.Resume(_id);
        }

        /// <summary>取消计时器并归还 Lua 回调引用。重复调用是空操作。</summary>
        /// <returns>真正取消了一个活动计时器时返回 true。</returns>
        public bool Cancel()
        {
            bool cancelled = _id.IsValid && TimeService.Cancel(_id);
            _id = TimerId.Invalid;
            ReleaseListener();
            return cancelled;
        }

        /// <summary>与 <see cref="Cancel"/> 相同，供 Lua 的 <c>:Dispose()</c> 或 <c>using</c> 习惯使用。</summary>
        public void Dispose()
        {
            Cancel();
        }

        /// <summary>归还回调适配器持有的 Lua 引用。重复调用是空操作。</summary>
        private void ReleaseListener()
        {
            LuaTimerListener listener = _listener;
            _listener = null;
            if (listener != null)
            {
                listener.Dispose();
            }
        }
    }

    /// <summary>
    /// Lua 持有的边界订阅凭证，位于 XLua 层。取消后归还回调引用。
    /// <para>寿命：由 <see cref="LuaTime.Subscribe"/> 创建并交给 Lua；线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public sealed class LuaTimeSubscription : IDisposable
    {
        /// <summary>底层边界订阅凭证。</summary>
        private TimeSubscription _subscription;

        /// <summary>Lua 回调适配器；取消后置为 null。</summary>
        private LuaTimeBoundaryListener _listener;

        /// <summary>创建订阅凭证。只由 <see cref="LuaTime"/> 调用。</summary>
        /// <param name="subscription">已经注册成功的订阅凭证。</param>
        /// <param name="listener">回调适配器，本类型取得所有权。</param>
        internal LuaTimeSubscription(TimeSubscription subscription, LuaTimeBoundaryListener listener)
        {
            _subscription = subscription;
            _listener = listener;
        }

        /// <summary>订阅是否仍然有效。</summary>
        public bool IsActive
        {
            get { return _subscription.IsValid; }
        }

        /// <summary>取消订阅并归还 Lua 回调引用。重复调用是空操作。</summary>
        /// <returns>真正取消了一个活动订阅时返回 true。</returns>
        public bool Cancel()
        {
            bool cancelled = _subscription.IsValid && _subscription.Cancel();
            _subscription = TimeSubscription.Invalid;

            LuaTimeBoundaryListener listener = _listener;
            _listener = null;
            if (listener != null)
            {
                listener.Dispose();
            }

            return cancelled;
        }

        /// <summary>与 <see cref="Cancel"/> 相同。</summary>
        public void Dispose()
        {
            Cancel();
        }
    }

    /// <summary>
    /// 计时器到期的 Lua 回调适配器，位于 XLua 层。实现 <see cref="ITimerListener"/>，把到期转为一次 Lua 调用。
    /// <para>
    /// 寿命：由 <see cref="LuaTime.Schedule"/> 创建，计时器系统只保存引用；有限次计时器在最后一次回调后
    /// 自行释放 Lua 引用，无限计时器由 <see cref="LuaTimer.Cancel"/> 释放。
    /// </para>
    /// <para>线程：只在主拍回调，没有锁；Lua 调用抛出的异常被计时器系统捕获。</para>
    /// </summary>
    internal sealed class LuaTimerListener : ITimerListener, IDisposable
    {
        /// <summary>预分配的空参数数组，避免每次回调创建空 <c>object[]</c>。</summary>
        private static readonly object[] EmptyArgs = new object[0];

        /// <summary>Lua 回调；释放后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>剩余回调次数；-1 表示无限。</summary>
        private int _remaining;

        /// <summary>创建适配器。只由 <see cref="LuaTime"/> 调用。</summary>
        /// <param name="handler">Lua 回调，不得为 null，本类型取得所有权。</param>
        /// <param name="repeatCount">总回调次数，-1 表示无限。</param>
        public LuaTimerListener(LuaFunction handler, int repeatCount)
        {
            _handler = handler;
            _remaining = repeatCount;
        }

        /// <summary>计时器到期时在主拍调用一次 Lua 回调。有限次计时器在最后一次后释放 Lua 引用。</summary>
        /// <param name="id">计时器凭证，本类型不使用。</param>
        /// <param name="type">计时器类型，本类型不使用。</param>
        public void OnTimerElapsed(TimerId id, TimerType type)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return;
            }

            handler.Call(EmptyArgs);

            if (_remaining > 0)
            {
                _remaining--;
                if (_remaining == 0)
                {
                    Dispose();
                }
            }
        }

        /// <summary>释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>
    /// 时间边界通知的 Lua 回调适配器，位于 XLua 层。实现 <see cref="ITimeBoundaryListener"/>。
    /// <para>寿命：由 <see cref="LuaTime.Subscribe"/> 创建，订阅取消时释放 Lua 引用。</para>
    /// <para>线程：只在主拍回调，没有锁。</para>
    /// </summary>
    internal sealed class LuaTimeBoundaryListener : ITimeBoundaryListener, IDisposable
    {
        /// <summary>Lua 回调；释放后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器。只由 <see cref="LuaTime"/> 调用。</summary>
        /// <param name="handler">Lua 回调，不得为 null，本类型取得所有权。</param>
        public LuaTimeBoundaryListener(LuaFunction handler)
        {
            _handler = handler;
        }

        /// <summary>跨过整分、整点或整天时在主拍调用 Lua 回调，参数为边界类型和 UTC 毫秒数。</summary>
        /// <param name="kind">本次触发的边界类型。</param>
        /// <param name="boundaryUtc">本次边界对应的 UTC 时间。</param>
        public void OnTimeBoundary(TimeBoundaryKind kind, DateTime utcBoundaryTime)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _handler;
            if (handler == null)
            {
                return;
            }

            handler.Call(
                (int)kind,
                new DateTimeOffset(utcBoundaryTime).ToUnixTimeMilliseconds());
        }

        /// <summary>释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }
}
