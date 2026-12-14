using System;
using GameFramework.Logging;
using GameFramework.Unity.Scene;
using UnityEngine;
using UnityEngine.SceneManagement;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的场景入口，位于 XLua 层。异步回调把 <see cref="Scene"/> 拆成场景名和构建下标两个值传给 Lua，
    /// 避免脚本侧持有并读取 Unity 的结构体。
    /// <para>
    /// 职责：适配加载、卸载回调，转发场景激活和进度查询。不创建场景模块，也不接管 Addressables 引用。
    /// 寿命与分配：异步回调持有 <c>LuaFunction</c> 引用，成功或失败一次后立即释放；加载属于冷路径。
    /// 线程：只允许 Unity 主线程调用，没有锁。
    /// </para>
    /// </summary>
    public static class LuaScene
    {
        /// <summary>当前活动场景名，未初始化时为空字符串。</summary>
        public static string ActiveSceneName
        {
            get { return SceneService.ActiveScene.name; }
        }

        /// <summary>已经加载完成的场景数量。</summary>
        public static int LoadedCount
        {
            get { return SceneService.LoadedCount; }
        }

        /// <summary>场景键是否已经加载完成。</summary>
        /// <param name="key">场景地址。</param>
        /// <returns>已加载返回 true。</returns>
        public static bool IsLoaded(string key)
        {
            return SceneService.IsLoaded(key);
        }

        /// <summary>读取场景加载进度。</summary>
        /// <param name="key">场景地址。</param>
        /// <returns>0 到 1 的进度；未开始的键返回 0。</returns>
        public static float GetProgress(string key)
        {
            return SceneService.GetProgress(key);
        }

        /// <summary>
        /// 异步加载场景。成功回调收到两个参数：场景名和构建下标；场景已经就绪后才能切换。
        /// </summary>
        /// <param name="key">场景地址。</param>
        /// <param name="additive">true 叠加加载，false 单场景加载。</param>
        /// <param name="onLoaded">成功回调，不得为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void LoadAsync(
            string key,
            bool additive,
            LuaFunction onLoaded,
            LuaFunction onFailed = null)
        {
            if (onLoaded == null)
            {
                Log.Warning("LuaScene.LoadAsync 忽略空成功回调。");
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaSceneLoad load = new LuaSceneLoad(onLoaded, onFailed);
            LoadSceneMode mode = additive ? LoadSceneMode.Additive : LoadSceneMode.Single;
            try
            {
                SceneService.LoadAsync(key, mode, load.OnLoaded, load.OnFailed);
            }
            catch (Exception exception)
            {
                load.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>异步卸载场景，成功回调不带参数。</summary>
        /// <param name="key">场景地址。</param>
        /// <param name="onUnloaded">成功回调，可为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void UnloadAsync(string key, LuaFunction onUnloaded = null, LuaFunction onFailed = null)
        {
            LuaUnload unload = new LuaUnload(onUnloaded, onFailed);
            try
            {
                SceneService.UnloadAsync(key, unload.OnUnloaded, unload.OnFailed);
            }
            catch (Exception exception)
            {
                unload.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>把已经加载的场景设为活动场景，不会自动切换。</summary>
        /// <param name="key">场景地址。</param>
        /// <returns>切换成功返回 true。</returns>
        public static bool SetActive(string key)
        {
            return SceneService.SetActive(key);
        }
    }

    /// <summary>
    /// 场景加载的 Lua 回调适配器，位于 XLua 层。成功时把场景名和构建下标交给 Lua。
    /// <para>寿命：一次加载一个实例，回调触发或注册失败后释放两个 Lua 引用。</para>
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaSceneLoad : IDisposable
    {
        /// <summary>成功回调；触发后为 null。</summary>
        private LuaFunction _onLoaded;

        /// <summary>失败回调，可为 null。</summary>
        private LuaFunction _onFailed;

        /// <summary>创建适配器。</summary>
        /// <param name="onLoaded">成功回调，不得为 null，本类型取得所有权。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        public LuaSceneLoad(LuaFunction onLoaded, LuaFunction onFailed)
        {
            _onLoaded = onLoaded;
            _onFailed = onFailed;
        }

        /// <summary>成功回调：调用 Lua(场景名, 构建下标) 并释放引用。</summary>
        /// <param name="scene">已经加载完成的场景。</param>
        public void OnLoaded(Scene scene)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _onLoaded;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler.Call(scene.name, scene.buildIndex);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：调用 Lua(错误文本) 并释放引用。</summary>
        /// <param name="error">失败原因，可为 null。</param>
        public void OnFailed(string error)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _onFailed;
            try
            {
                if (handler != null)
                {
                    handler.Call(error);
                }
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>释放两个 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _onLoaded);
            LuaBridge.Release(ref _onFailed);
        }
    }

    /// <summary>
    /// 场景卸载的 Lua 回调适配器，位于 XLua 层。成功回调不带参数。
    /// <para>寿命：一次卸载一个实例，回调触发或注册失败后释放两个 Lua 引用。</para>
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaUnload : IDisposable
    {
        /// <summary>预分配的空参数数组。</summary>
        private static readonly object[] EmptyArgs = new object[0];

        /// <summary>成功回调，可为 null。</summary>
        private LuaFunction _onUnloaded;

        /// <summary>失败回调，可为 null。</summary>
        private LuaFunction _onFailed;

        /// <summary>创建适配器。</summary>
        /// <param name="onUnloaded">成功回调，可为 null，本类型取得所有权。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        public LuaUnload(LuaFunction onUnloaded, LuaFunction onFailed)
        {
            _onUnloaded = onUnloaded;
            _onFailed = onFailed;
        }

        /// <summary>成功回调：调用 Lua() 并释放引用。</summary>
        public void OnUnloaded()
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _onUnloaded;
            try
            {
                if (handler != null)
                {
                    handler.Call(EmptyArgs);
                }
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：调用 Lua(错误文本) 并释放引用。</summary>
        /// <param name="error">失败原因，可为 null。</param>
        public void OnFailed(string error)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _onFailed;
            try
            {
                if (handler != null)
                {
                    handler.Call(error);
                }
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>释放两个 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _onUnloaded);
            LuaBridge.Release(ref _onFailed);
        }
    }
}
