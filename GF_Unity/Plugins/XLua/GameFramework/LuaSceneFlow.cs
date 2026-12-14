using System;
using GameFramework.Logging;
using GameFramework.Unity.Scene;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的场景流程入口，位于 XLua 层。把「一个场景对应一个状态机状态」的流程收成按场景键登记和切换的接口：
    /// Lua 传一组回调函数，C# 侧生成脚本状态并交给 <see cref="SceneFlowService"/>，
    /// 生命周期按进入、加载完成、失败、退出、卸载和每拍更新回调到 Lua。
    /// <para>
    /// 职责：适配脚本场景登记、切换结果和进度查询。不创建状态机，也不接管 Addressables 句柄。
    /// 寿命与分配：每个登记的脚本场景一个 <see cref="LuaSceneCallbacks"/>，回调引用在注销或流程关闭时释放；
    /// 切换和加载属于冷路径，每拍回调只做一次空检查，Lua 不返回任何值时为零分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public static class LuaSceneFlow
    {
        /// <summary>当前状态的场景键；没有当前状态时是空字符串。</summary>
        public static string CurrentKey
        {
            get { return SceneFlowService.CurrentKey; }
        }

        /// <summary>当前状态的场景是否已经加载完成。</summary>
        public static bool IsReady
        {
            get { return SceneFlowService.IsReady; }
        }

        /// <summary>当前状态的场景加载进度，0 到 1。</summary>
        public static float Progress
        {
            get { return SceneFlowService.Progress; }
        }

        /// <summary>已登记的场景数量。</summary>
        public static int StateCount
        {
            get { return SceneFlowService.StateCount; }
        }

        /// <summary>场景键是否已经登记。</summary>
        /// <param name="key">场景键，可为 null。</param>
        /// <returns>登记过时返回 true。</returns>
        public static bool Contains(string key)
        {
            return SceneFlowService.Contains(key);
        }

        /// <summary>
        /// 登记一个脚本场景。回调由本方法取得所有权，登记失败或注销时释放；
        /// 同一个键重复登记返回 false，不改变已有登记。
        /// </summary>
        /// <param name="key">场景键，不得为 null 或空字符串。</param>
        /// <param name="address">Addressables 场景地址；传 null 或空字符串表示纯逻辑场景。</param>
        /// <param name="unloadOnExit">离开时是否卸载场景。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景。</param>
        /// <param name="onEnter">进入回调，可为 null。</param>
        /// <param name="onLoaded">加载完成回调，参数是场景名和构建下标，可为 null。</param>
        /// <param name="onFailed">加载失败回调，参数是错误文本，可为 null。</param>
        /// <param name="onExit">退出回调，可为 null。</param>
        /// <param name="onUnloaded">卸载完成回调，可为 null。</param>
        /// <param name="onUpdate">每拍回调，不带参数，可为 null。Lua 侧用 <c>GF.Time.DeltaSeconds()</c> 读增量。</param>
        /// <returns>登记成功返回 true。</returns>
        public static bool Register(
            string key,
            string address,
            bool unloadOnExit,
            bool activateOnLoad,
            LuaFunction onEnter,
            LuaFunction onLoaded,
            LuaFunction onFailed,
            LuaFunction onExit,
            LuaFunction onUnloaded,
            LuaFunction onUpdate)
        {
            LuaSceneCallbacks callbacks = new LuaSceneCallbacks(onEnter, onLoaded, onFailed, onExit, onUnloaded, onUpdate);
            try
            {
                if (SceneFlowService.RegisterScripted(key, address, unloadOnExit, activateOnLoad, callbacks))
                {
                    return true;
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }

            callbacks.Dispose();
            return false;
        }

        /// <summary>注销一个脚本场景并释放它的 Lua 回调；正在运行或没有登记时返回 false。</summary>
        /// <param name="key">场景键。</param>
        /// <returns>注销成功返回 true。</returns>
        public static bool Unregister(string key)
        {
            try
            {
                return SceneFlowService.UnregisterScripted(key);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>
        /// 按场景键切换。返回 <see cref="SceneTransitionResult"/> 的整数值，Lua 侧用 <c>GF.SceneFlow.Result</c> 比较。
        /// 场景流程未安装时只写 Error 并返回不可用，不把异常抛回 Lua。
        /// </summary>
        /// <param name="key">场景键。</param>
        /// <returns>切换结果的整数编码。</returns>
        public static int Change(string key)
        {
            try
            {
                return (int)SceneFlowService.ChangeScene(key);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return (int)SceneTransitionResult.Unavailable;
            }
        }
    }

    /// <summary>
    /// 脚本场景回调的 Lua 适配器，位于 XLua 层。把 <see cref="SceneStateCallbacks"/> 的每个生命周期回调
    /// 转成一次 Lua 调用，并在注销或流程关闭时释放全部函数引用。
    /// <para>
    /// 寿命与分配：一次登记一个实例，回调引用由 <see cref="Dispose"/> 归还；每拍更新用预分配的空参数数组，
    /// Lua 函数不返回值时零分配。虚拟机已经关闭时回调直接丢弃，释放引用只清字段。
    /// </para>
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaSceneCallbacks : SceneStateCallbacks, IDisposable
    {
        /// <summary>预分配的空参数数组，避免每拍回调都新建数组。</summary>
        private static readonly object[] EmptyArgs = new object[0];

        /// <summary>进入回调，可为 null；释放后为 null。</summary>
        private LuaFunction _onEnter;

        /// <summary>加载完成回调，可为 null；释放后为 null。</summary>
        private LuaFunction _onLoaded;

        /// <summary>加载失败回调，可为 null；释放后为 null。</summary>
        private LuaFunction _onFailed;

        /// <summary>退出回调，可为 null；释放后为 null。</summary>
        private LuaFunction _onExit;

        /// <summary>卸载完成回调，可为 null；释放后为 null。</summary>
        private LuaFunction _onUnloaded;

        /// <summary>每拍更新回调，可为 null；释放后为 null。</summary>
        private LuaFunction _onUpdate;

        /// <summary>
        /// 创建适配器。本类型取得全部回调的所有权，登记失败或注销时必须调用 <see cref="Dispose"/>。
        /// </summary>
        /// <param name="onEnter">进入回调，可为 null，本类型取得所有权。</param>
        /// <param name="onLoaded">加载完成回调，可为 null，本类型取得所有权。</param>
        /// <param name="onFailed">加载失败回调，可为 null，本类型取得所有权。</param>
        /// <param name="onExit">退出回调，可为 null，本类型取得所有权。</param>
        /// <param name="onUnloaded">卸载完成回调，可为 null，本类型取得所有权。</param>
        /// <param name="onUpdate">每拍更新回调，可为 null，本类型取得所有权。</param>
        public LuaSceneCallbacks(
            LuaFunction onEnter,
            LuaFunction onLoaded,
            LuaFunction onFailed,
            LuaFunction onExit,
            LuaFunction onUnloaded,
            LuaFunction onUpdate)
        {
            _onEnter = onEnter;
            _onLoaded = onLoaded;
            _onFailed = onFailed;
            _onExit = onExit;
            _onUnloaded = onUnloaded;
            _onUpdate = onUpdate;
        }

        /// <summary>进入回调：调用 Lua() 并丢弃异常到日志。</summary>
        public override void OnSceneEnter()
        {
            CallEmpty(_onEnter);
        }

        /// <summary>加载完成回调：调用 Lua(场景名, 构建下标)；纯逻辑场景传 nil 和 -1。</summary>
        /// <param name="scene">加载好的场景；纯逻辑场景是默认值。</param>
        public override void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene)
        {
            LuaFunction handler = _onLoaded;
            if (!LuaBridge.IsAlive || handler == null)
            {
                return;
            }

            try
            {
                if (scene.IsValid())
                {
                    handler.Call(scene.name, scene.buildIndex);
                }
                else
                {
                    handler.Call(null, -1);
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>加载失败回调：调用 Lua(错误文本)。</summary>
        /// <param name="error">失败原因，可为 null。</param>
        public override void OnSceneFailed(string error)
        {
            LuaFunction handler = _onFailed;
            if (!LuaBridge.IsAlive || handler == null)
            {
                return;
            }

            try
            {
                handler.Call(error);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>退出回调：调用 Lua()。</summary>
        public override void OnSceneExit()
        {
            CallEmpty(_onExit);
        }

        /// <summary>卸载完成回调：调用 Lua()。</summary>
        public override void OnSceneUnloaded()
        {
            CallEmpty(_onUnloaded);
        }

        /// <summary>每拍回调：调用 Lua()，不带参数。热路径，不分配。</summary>
        /// <param name="deltaSeconds">距离上一拍的秒数；Lua 侧用 <c>GF.Time.DeltaSeconds()</c> 读取。</param>
        public override void OnSceneUpdate(float deltaSeconds)
        {
            CallEmpty(_onUpdate);
        }

        /// <summary>流程关闭或注销时调用：释放全部 Lua 引用，重复调用是空操作。</summary>
        public override void OnSceneDispose()
        {
            Dispose();
        }

        /// <summary>释放六个 Lua 回调引用。虚拟机已经关闭时只清字段，不访问失效的 Lua 状态。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _onEnter);
            LuaBridge.Release(ref _onLoaded);
            LuaBridge.Release(ref _onFailed);
            LuaBridge.Release(ref _onExit);
            LuaBridge.Release(ref _onUnloaded);
            LuaBridge.Release(ref _onUpdate);
        }

        /// <summary>无参数调用一个 Lua 回调，空引用、虚拟机关闭和异常都只丢弃本次调用。</summary>
        /// <param name="handler">要调用的回调，可为 null。</param>
        private static void CallEmpty(LuaFunction handler)
        {
            if (!LuaBridge.IsAlive || handler == null)
            {
                return;
            }

            try
            {
                handler.Call(EmptyArgs);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }
    }
}
