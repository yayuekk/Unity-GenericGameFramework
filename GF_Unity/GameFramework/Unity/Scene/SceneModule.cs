using System;
using System.Collections.Generic;
using GameFramework.Logging;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// Unity 场景模块，位于 Unity 层。用 Addressables 场景地址加载、卸载和激活场景，集中保存已加载场景，
    /// 避免业务代码到处直接调用 <see cref="SceneManager"/>。由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，
    /// 业务和 Lua 只通过静态类 <see cref="SceneService"/> 访问。
    /// <para>
    /// 职责：加载、卸载、激活和查询场景。资源引用计数、预制体实例池和界面栈都不在这里。
    /// </para>
    /// <para>
    /// 寿命与分配：场景字典在构造时一次分配，属于启动期长生命；加载和卸载属于冷路径，允许分配；
    /// <see cref="IsLoaded"/>、<see cref="GetProgress"/> 和 <see cref="SetActive"/> 不分配。
    /// </para>
    /// <para>
    /// 线程：只在 Unity 主线程调用，没有锁。Addressables 的场景完成回调在 LateUpdate 阶段回到主线程。
    /// </para>
    /// </summary>
    public sealed class SceneModule : ISceneService
    {
        /// <summary>场景地址到加载状态的查找表。卸载完成后移除。</summary>
        private readonly Dictionary<string, SceneEntry> _scenes;

        /// <summary>模块是否已经关闭。关闭后加载和卸载都只回调失败。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建场景模块。构造属于启动期分配，之后加载不再分配字典。
        /// </summary>
        public SceneModule()
        {
            _scenes = new Dictionary<string, SceneEntry>(8);
        }

        /// <summary>当前激活的场景。没有激活场景时是默认值。</summary>
        public UnityEngine.SceneManagement.Scene ActiveScene
        {
            get { return SceneManager.GetActiveScene(); }
        }

        /// <summary>已经加载完成的场景数量。遍历计数，诊断用。</summary>
        public int LoadedCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<string, SceneEntry> pair in _scenes)
                {
                    if (pair.Value.IsLoaded)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>场景键是否已经加载完成。热路径，不分配。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>加载完成时返回 true。</returns>
        public bool IsLoaded(string key)
        {
            if (key == null)
            {
                return false;
            }

            SceneEntry entry;
            return _scenes.TryGetValue(key, out entry) && entry.IsLoaded;
        }

        /// <summary>场景加载进度，0 到 1；未加载返回 0，已加载完成返回 1。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>加载进度。</returns>
        public float GetProgress(string key)
        {
            if (key == null)
            {
                return 0f;
            }

            SceneEntry entry;
            if (!_scenes.TryGetValue(key, out entry))
            {
                return 0f;
            }

            if (entry.IsLoaded)
            {
                return 1f;
            }

            return entry.Handle.IsValid() ? entry.Handle.PercentComplete : 0f;
        }

        /// <summary>
        /// 异步加载场景，完成后在主线程回调一次。已加载时直接回调当前场景（<paramref name="activateOnLoad"/>
        /// 为 true 时同时设为激活场景）；同一场景正在加载时回调失败，不重复发起请求。
        /// </summary>
        /// <param name="key">场景地址，不得为 null 或空字符串。</param>
        /// <param name="mode">单场景还是叠加加载。</param>
        /// <param name="onLoaded">成功回调，不得为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景，默认 true。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        public void LoadAsync(
            string key,
            LoadSceneMode mode,
            Action<UnityEngine.SceneManagement.Scene> onLoaded,
            Action<string> onFailed = null,
            bool activateOnLoad = true)
        {
            if (onLoaded == null)
            {
                throw new ArgumentNullException(nameof(onLoaded));
            }

            if (string.IsNullOrEmpty(key))
            {
                Fail(onFailed, "场景键不能为空");
                return;
            }

            if (_isShutdown)
            {
                Fail(onFailed, "场景模块已关闭");
                return;
            }

            SceneEntry existing;
            if (_scenes.TryGetValue(key, out existing))
            {
                if (existing.Unloading)
                {
                    // 卸载已经发起，句柄会被 Addressables 释放；此时再回调已加载的场景会拿到正在销毁的对象。
                    Fail(onFailed, "场景 " + key + " 正在卸载，不能重复加载");
                }
                else if (existing.IsLoaded)
                {
                    if (activateOnLoad)
                    {
                        SceneManager.SetActiveScene(existing.Scene);
                    }

                    onLoaded(existing.Scene);
                }
                else
                {
                    Fail(onFailed, "场景 " + key + " 正在加载，不能重复请求");
                }

                return;
            }

            AsyncOperationHandle<SceneInstance> handle = Addressables.LoadSceneAsync(key, mode, activateOnLoad);
            SceneEntry entry = new SceneEntry(key, handle);
            _scenes.Add(key, entry);
            handle.Completed += operation => OnLoadCompleted(entry, operation, onLoaded, onFailed);
        }

        /// <summary>
        /// 异步卸载场景，完成后在主线程回调一次。场景没有加载时只回调失败，不抛异常。
        /// </summary>
        /// <param name="key">场景地址，不得为 null。</param>
        /// <param name="onUnloaded">卸载成功回调，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        public void UnloadAsync(string key, Action onUnloaded = null, Action<string> onFailed = null)
        {
            if (string.IsNullOrEmpty(key))
            {
                Fail(onFailed, "场景键不能为空");
                return;
            }

            if (_isShutdown)
            {
                Fail(onFailed, "场景模块已关闭");
                return;
            }

            SceneEntry entry;
            if (!_scenes.TryGetValue(key, out entry))
            {
                Fail(onFailed, "场景 " + key + " 没有加载，不能卸载");
                return;
            }

            if (!entry.IsLoaded)
            {
                Fail(onFailed, "场景 " + key + " 正在加载，不能卸载");
                return;
            }

            if (entry.Unloading)
            {
                // 同一个句柄只能释放一次；重复发起卸载会让 Addressables 对已释放的句柄再操作一次。
                Fail(onFailed, "场景 " + key + " 正在卸载，不能重复请求");
                return;
            }

            entry.Unloading = true;
            AsyncOperationHandle<SceneInstance> unload = Addressables.UnloadSceneAsync(entry.Handle, true);
            unload.Completed += operation => OnUnloadCompleted(entry, operation, onUnloaded, onFailed);
        }

        /// <summary>把已加载的场景设为激活场景。热路径，不分配。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>场景存在且设置成功时返回 true。</returns>
        public bool SetActive(string key)
        {
            if (key == null)
            {
                return false;
            }

            SceneEntry entry;
            if (!_scenes.TryGetValue(key, out entry) || !entry.IsLoaded)
            {
                return false;
            }

            return SceneManager.SetActiveScene(entry.Scene);
        }

        /// <summary>
        /// 关闭模块：对已经加载的场景发起卸载，清空查找表。卸载是异步的，退出流程不等待结果；
        /// 重复调用是空操作，只由 <c>UnityRuntimeBootstrap</c> 调用。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;

            foreach (KeyValuePair<string, SceneEntry> pair in _scenes)
            {
                SceneEntry entry = pair.Value;
                if (entry.IsLoaded && !entry.Unloading && entry.Handle.IsValid())
                {
                    Addressables.UnloadSceneAsync(entry.Handle, true);
                }
            }

            _scenes.Clear();
        }

        /// <summary>
        /// 场景加载完成回调：成功时保存场景并回调，失败时移除条目并回调原因。只在 Unity 主线程调用。
        /// </summary>
        /// <param name="entry">对应条目。</param>
        /// <param name="operation">完成的 Addressables 句柄。</param>
        /// <param name="onLoaded">成功回调。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        private void OnLoadCompleted(
            SceneEntry entry,
            AsyncOperationHandle<SceneInstance> operation,
            Action<UnityEngine.SceneManagement.Scene> onLoaded,
            Action<string> onFailed)
        {
            if (operation.Status != AsyncOperationStatus.Succeeded)
            {
                string error = Describe(operation);
                _scenes.Remove(entry.Key);
                Log.Error("加载场景 {0} 失败：{1}", entry.Key, error);
                if (onFailed != null)
                {
                    onFailed(error);
                }

                return;
            }

            entry.Scene = operation.Result.Scene;
            entry.IsLoaded = true;
            onLoaded(entry.Scene);
        }

        /// <summary>
        /// 场景卸载完成回调：成功时移除条目并回调，失败时保留条目并回调原因。只在 Unity 主线程调用。
        /// </summary>
        /// <param name="entry">对应条目。</param>
        /// <param name="operation">完成的卸载句柄。</param>
        /// <param name="onUnloaded">成功回调，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        private void OnUnloadCompleted(
            SceneEntry entry,
            AsyncOperationHandle<SceneInstance> operation,
            Action onUnloaded,
            Action<string> onFailed)
        {
            if (operation.Status != AsyncOperationStatus.Succeeded)
            {
                string error = Describe(operation);
                // 卸载失败时恢复状态，允许调用方重试；句柄仍由 Addressables 持有。
                entry.Unloading = false;
                Log.Error("卸载场景 {0} 失败：{1}", entry.Key, error);
                if (onFailed != null)
                {
                    onFailed(error);
                }

                return;
            }

            _scenes.Remove(entry.Key);
            entry.IsLoaded = false;
            entry.Unloading = false;
            if (onUnloaded != null)
            {
                onUnloaded();
            }
        }

        /// <summary>
        /// 调用失败回调并记录日志。场景参数非法或模块已关闭时使用，不抛异常。
        /// </summary>
        /// <param name="onFailed">调用方提供的失败回调，可为 null。</param>
        /// <param name="error">失败原因，不得为 null。</param>
        private static void Fail(Action<string> onFailed, string error)
        {
            Log.Warning("场景操作失败：{0}", error);
            if (onFailed != null)
            {
                onFailed(error);
            }
        }

        /// <summary>把失败的 Addressables 句柄转成可读原因。只在失败路径调用。</summary>
        /// <param name="operation">失败的句柄。</param>
        /// <returns>失败原因文本。</returns>
        private static string Describe(AsyncOperationHandle<SceneInstance> operation)
        {
            if (!operation.IsValid())
            {
                return "Addressables 场景句柄已失效";
            }

            Exception exception = operation.OperationException;
            return exception == null ? "Addressables 场景加载失败" : exception.Message;
        }

        /// <summary>
        /// 一个场景地址的加载状态。保存 Addressables 句柄和加载好的场景，卸载完成后整体丢弃。
        /// 由 <see cref="SceneModule"/> 独占。
        /// </summary>
        private sealed class SceneEntry
        {
            /// <summary>场景地址。条目创建时写入，卸载完成后随条目一起丢弃。</summary>
            public readonly string Key;

            /// <summary>Addressables 场景句柄。卸载时交给 Addressables 释放。</summary>
            public readonly AsyncOperationHandle<SceneInstance> Handle;

            /// <summary>加载好的场景；还没加载完成时是默认值。</summary>
            public UnityEngine.SceneManagement.Scene Scene;

            /// <summary>场景是否已经加载完成并且没有卸载。</summary>
            public bool IsLoaded;

            /// <summary>
            /// 是否已经发起卸载。发起后拒绝再次卸载和加载，直到卸载回调结束；
            /// 卸载失败时由回调清回 false，允许调用方重试。
            /// </summary>
            public bool Unloading;

            /// <summary>创建一个场景条目。</summary>
            /// <param name="key">场景地址，不得为 null。</param>
            /// <param name="handle">Addressables 场景句柄。</param>
            public SceneEntry(string key, AsyncOperationHandle<SceneInstance> handle)
            {
                Key = key;
                Handle = handle;
            }
        }
    }
}
