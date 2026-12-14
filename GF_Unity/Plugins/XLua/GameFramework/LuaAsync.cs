using System;
using GameFramework.Async;
using GameFramework.Logging;
using GameFramework.Runtime.Async;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的异步入口，位于 XLua 层。把 <see cref="AsyncService"/> 的延迟、按帧延迟、下一拍和取消作用域
    /// 收成 Lua 可调用的形状，完成回调统一用 <see cref="LuaFunction"/>。
    /// <para>
    /// 职责：保存回调适配器、把取消和组操作转给 Runtime 异步模块。不创建工作线程，也不驱动 Tick；
    /// 所有延迟仍只在主拍推进。
    /// </para>
    /// <para>
    /// 寿命与分配：返回的 <see cref="LuaAsyncCall"/> 和 <see cref="LuaAsyncGroup"/> 由 Lua 持有，
    /// 内部各持有一个 <c>LuaFunction</c> 引用。完成或取消后引用自动归还；调用方提前放弃时
    /// 必须调用 <c>Cancel</c>。注册与取消属于冷路径，允许分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁；完成回调在主拍触发。</para>
    /// </summary>
    public static class LuaAsync
    {
        /// <summary>仍在等待的异步操作数量，诊断用。</summary>
        public static int PendingCount
        {
            get { return AsyncService.PendingCount; }
        }

        /// <summary>可同时存在的异步操作上限，由组合根在启动期确定。</summary>
        public static int Capacity
        {
            get { return AsyncService.Capacity; }
        }

        /// <summary>按秒延迟，到期后在主拍调用 Lua 回调一次。</summary>
        /// <param name="seconds">延迟秒数，必须是有限的非负数。</param>
        /// <param name="handler">Lua 回调，不得为 null。本方法取得它的释放责任。</param>
        /// <param name="group">要挂入的组，可为 null；null 表示不挂组。</param>
        /// <returns>可取消的操作凭证；参数非法或容量满时返回 null。</returns>
        public static LuaAsyncCall Delay(double seconds, LuaFunction handler, LuaAsyncGroup group = null)
        {
            return CreateCall(handler, group, false, seconds, 0, false);
        }

        /// <summary>按拍延迟，经过指定帧数后在主拍调用 Lua 回调一次。</summary>
        /// <param name="frames">延迟帧数，必须大于 0。</param>
        /// <param name="handler">Lua 回调，不得为 null。本方法取得它的释放责任。</param>
        /// <param name="group">要挂入的组，可为 null；null 表示不挂组。</param>
        /// <returns>可取消的操作凭证；参数非法或容量满时返回 null。</returns>
        public static LuaAsyncCall DelayFrames(int frames, LuaFunction handler, LuaAsyncGroup group = null)
        {
            return CreateCall(handler, group, true, 0d, frames, false);
        }

        /// <summary>下一拍在主拍调用 Lua 回调一次。</summary>
        /// <param name="handler">Lua 回调，不得为 null。本方法取得它的释放责任。</param>
        /// <param name="group">要挂入的组，可为 null；null 表示不挂组。</param>
        /// <returns>可取消的操作凭证；容量满时返回 null。</returns>
        public static LuaAsyncCall NextFrame(LuaFunction handler, LuaAsyncGroup group = null)
        {
            return CreateCall(handler, group, false, 0d, 0, true);
        }

        /// <summary>创建一个取消作用域和组合等待点，交给 Lua 持有。</summary>
        /// <returns>新组；异步模块未安装或容量满时返回 null。</returns>
        public static LuaAsyncGroup CreateGroup()
        {
            try
            {
                AsyncGroup group = AsyncService.CreateGroup();
                return group.IsValid ? new LuaAsyncGroup(group) : null;
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>
        /// 按模式创建一次异步操作。三种模式共用这段校验，避免每个入口重复写一遍。
        /// </summary>
        /// <param name="handler">Lua 回调，不得为 null。</param>
        /// <param name="group">要挂入的组，可为 null。</param>
        /// <param name="byFrames">true 表示按帧，false 表示按秒或下一拍。</param>
        /// <param name="seconds">按秒模式下的延迟秒数。</param>
        /// <param name="frames">按帧模式下的帧数。</param>
        /// <param name="nextFrame">true 表示下一拍模式。</param>
        /// <returns>可取消的操作凭证；失败时返回 null。</returns>
        private static LuaAsyncCall CreateCall(
            LuaFunction handler,
            LuaAsyncGroup group,
            bool byFrames,
            double seconds,
            int frames,
            bool nextFrame)
        {
            if (handler == null)
            {
                Log.Warning("LuaAsync 忽略空回调。");
                return null;
            }

            LuaAsyncCallback callback = new LuaAsyncCallback(handler);
            AsyncGroup inner = group != null ? group.Handle : AsyncGroup.Invalid;

            try
            {
                AsyncHandle handle;
                if (nextFrame)
                {
                    handle = AsyncService.NextFrame(callback, inner);
                }
                else if (byFrames)
                {
                    handle = AsyncService.DelayFrames(frames, callback, inner);
                }
                else
                {
                    handle = AsyncService.Delay(seconds, callback, inner);
                }

                if (!handle.IsValid)
                {
                    callback.Dispose();
                    return null;
                }

                return new LuaAsyncCall(handle, callback);
            }
            catch (Exception exception)
            {
                callback.Dispose();
                Log.Error(exception);
                return null;
            }
        }
    }

    /// <summary>
    /// Lua 持有的异步操作凭证，位于 XLua 层。取消后不再回调，已到期的回调在派发时自行释放 Lua 引用。
    /// <para>寿命：由 <see cref="LuaAsync"/> 创建并交给 Lua；取消和完成都会归还回调引用。</para>
    /// <para>线程：只允许 Unity 主线程使用。</para>
    /// </summary>
    public sealed class LuaAsyncCall : IDisposable
    {
        /// <summary>底层操作凭证；取消或完成后不再有效。</summary>
        private AsyncHandle _handle;

        /// <summary>Lua 回调适配器；取消或完成后置为 null，避免重复释放。</summary>
        private LuaAsyncCallback _callback;

        /// <summary>创建操作凭证。只由 <see cref="LuaAsync"/> 调用。</summary>
        /// <param name="handle">已经注册成功的操作凭证。</param>
        /// <param name="callback">回调适配器，本类型取得所有权。</param>
        internal LuaAsyncCall(AsyncHandle handle, LuaAsyncCallback callback)
        {
            _handle = handle;
            _callback = callback;
        }

        /// <summary>操作是否仍在等待。已取消或已完成返回 false。</summary>
        public bool IsPending
        {
            get { return _handle.IsValid && _handle.IsPending; }
        }

        /// <summary>取消操作并归还 Lua 回调引用；取消的操作不会回调。重复调用是空操作。</summary>
        /// <returns>真正取消了一个等待中的操作时返回 true。</returns>
        public bool Cancel()
        {
            bool cancelled = _handle.IsValid && _handle.Cancel();
            _handle = AsyncHandle.Invalid;

            LuaAsyncCallback callback = _callback;
            _callback = null;
            if (callback != null)
            {
                callback.Dispose();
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
    /// Lua 持有的异步组，位于 XLua 层。既是取消作用域，也是全部子操作结束时的等待点。
    /// <para>寿命：由 <see cref="LuaAsync.CreateGroup"/> 创建并交给 Lua；取消后内部回调引用归还。</para>
    /// <para>线程：只允许 Unity 主线程使用。</para>
    /// </summary>
    public sealed class LuaAsyncGroup : IDisposable
    {
        /// <summary>底层组凭证。</summary>
        private AsyncGroup _group;

        /// <summary>等待点回调适配器；没有注册或已经派发后为 null。</summary>
        private LuaAsyncCallback _whenAll;

        /// <summary>创建组包装。只由 <see cref="LuaAsync"/> 调用。</summary>
        /// <param name="group">已经创建成功的组凭证。</param>
        internal LuaAsyncGroup(AsyncGroup group)
        {
            _group = group;
        }

        /// <summary>底层组凭证，只由同一程序集的 <see cref="LuaAsync"/> 读取。</summary>
        internal AsyncGroup Handle
        {
            get { return _group; }
        }

        /// <summary>组内仍在等待的子操作数量；组已释放时返回 0。</summary>
        public int PendingCount
        {
            get { return _group.PendingCount; }
        }

        /// <summary>组是否仍然有效。</summary>
        public bool IsValid
        {
            get { return _group.IsValid; }
        }

        /// <summary>
        /// 注册「全部子操作结束」回调，只触发一次。重复注册会替换未触发的旧回调并释放它的 Lua 引用。
        /// </summary>
        /// <param name="handler">Lua 回调，不得为 null。本方法取得它的释放责任。</param>
        /// <returns>注册成功返回 true；组已释放、回调为空或注册失败返回 false。</returns>
        public bool WhenAll(LuaFunction handler)
        {
            if (handler == null)
            {
                Log.Warning("LuaAsyncGroup.WhenAll 忽略空回调。");
                return false;
            }

            if (!_group.IsValid)
            {
                LuaBridge.Release(ref handler);
                return false;
            }

            LuaAsyncCallback previous = _whenAll;
            LuaAsyncCallback callback = new LuaAsyncCallback(handler, this);
            _whenAll = callback;

            bool registered;
            try
            {
                registered = _group.WhenAll(callback);
            }
            catch (Exception exception)
            {
                _whenAll = previous;
                callback.Dispose();
                Log.Error(exception);
                return false;
            }

            if (!registered)
            {
                _whenAll = previous;
                callback.Dispose();
                return false;
            }

            if (previous != null)
            {
                previous.Dispose();
            }

            return true;
        }

        /// <summary>取消组和组内全部子操作，并归还等待点回调引用。重复调用是空操作。</summary>
        /// <returns>真正取消了一个有效组时返回 true。</returns>
        public bool Cancel()
        {
            bool cancelled = _group.IsValid && _group.Cancel();
            _group = AsyncGroup.Invalid;

            LuaAsyncCallback callback = _whenAll;
            _whenAll = null;
            if (callback != null)
            {
                callback.Dispose();
            }

            return cancelled;
        }

        /// <summary>与 <see cref="Cancel"/> 相同。</summary>
        public void Dispose()
        {
            Cancel();
        }

        /// <summary>组等待点触发后由适配器调用，清掉已派发的引用。</summary>
        internal void OnWhenAllCompleted()
        {
            _whenAll = null;
        }
    }

    /// <summary>
    /// 异步完成回调的 Lua 适配器，位于 XLua 层。实现 <see cref="IAsyncCallback"/>，
    /// 每次完成调用一次 Lua 回调并立即释放 Lua 引用。
    /// <para>寿命：一次操作一个实例，完成或取消后释放；本类型不拥有操作凭证。</para>
    /// <para>线程：只在主拍回调，没有锁。</para>
    /// </summary>
    internal sealed class LuaAsyncCallback : IAsyncCallback, IDisposable
    {
        /// <summary>预分配的空参数数组，避免每次回调创建空 <c>object[]</c>。</summary>
        private static readonly object[] EmptyArgs = new object[0];

        /// <summary>Lua 回调；释放后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>所属的组包装；组等待点触发后需要通知它清理引用，其他操作为 null。</summary>
        private LuaAsyncGroup _group;

        /// <summary>创建适配器。</summary>
        /// <param name="handler">Lua 回调，不得为 null，本类型取得所有权。</param>
        /// <param name="group">所属组包装，可为 null。本类型只读，不释放它。</param>
        public LuaAsyncCallback(LuaFunction handler, LuaAsyncGroup group = null)
        {
            _handler = handler;
            _group = group;
        }

        /// <summary>操作完成时在主拍调用一次 Lua 回调，然后释放 Lua 引用。</summary>
        /// <param name="handle">刚完成的操作凭证，本类型不使用。</param>
        public void OnCompleted(AsyncHandle handle)
        {
            Invoke();
        }

        /// <summary>释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }

        /// <summary>调用 Lua 回调并归还引用；组等待点触发时通知组清理字段。</summary>
        private void Invoke()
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

            LuaAsyncGroup group = _group;
            _group = null;
            _handler = null;

            try
            {
                handler.Call(EmptyArgs);
            }
            finally
            {
                LuaBridge.Release(ref handler);

                if (group != null)
                {
                    group.OnWhenAllCompleted();
                }
            }
        }
    }
}
