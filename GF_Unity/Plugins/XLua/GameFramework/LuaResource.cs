using System;
using GameFramework.Logging;
using GameFramework.Unity.Resource;
using UnityEngine;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的资源入口，位于 XLua 层。补上 <see cref="ResourceService"/> 无法直接映射给 Lua 的部分：
    /// 泛型加载方法没有生成包装，这里按预制体、文本、字节和任意 <see cref="UnityEngine.Object"/>
    /// 四种入口提供加载，并补上预热、实例预热和空闲清理，回调用 <see cref="LuaFunction"/> 接收。
    /// <para>
    /// 职责：选择具体资源类型、适配成功和失败回调、转运地址键。不创建资源模块，
    /// 也不接管 Addressables 的引用计数；成功加载仍要由业务调用 <see cref="Release"/>。
    /// </para>
    /// <para>
    /// 寿命与分配：返回值是 Unity 对象，生命周期由资源模块的引用计数和空闲卸载决定；返回的实例通过
    /// <see cref="ReturnInstance"/> 归还。异步回调持有 <c>LuaFunction</c> 引用，成功或失败一次后立即释放；
    /// 加载属于冷路径，允许分配。线程：只允许 Unity 主线程调用。
    /// </para>
    /// </summary>
    public static class LuaResource
    {
        /// <summary>已经加载完成的资源键数量，诊断用。</summary>
        public static int LoadedCount
        {
            get { return ResourceService.LoadedCount; }
        }

        /// <summary>仍在加载中的资源键数量，诊断用。</summary>
        public static int PendingCount
        {
            get { return ResourceService.PendingCount; }
        }

        /// <summary>当前缓存中的实例总数，诊断用。</summary>
        public static int CachedInstanceCount
        {
            get { return ResourceService.CachedInstanceCount; }
        }

        /// <summary>当前借出未归还的实例总数，诊断用。</summary>
        public static int ActiveInstanceCount
        {
            get { return ResourceService.ActiveInstanceCount; }
        }

        /// <summary>资源键是否已经加载完成且资源有效。</summary>
        /// <param name="key">资源地址。</param>
        /// <returns>已加载完成返回 true。</returns>
        public static bool IsLoaded(string key)
        {
            return ResourceService.IsLoaded(key);
        }

        /// <summary>资源键当前的引用计数，包含实例池持有的引用。</summary>
        /// <param name="key">资源地址。</param>
        /// <returns>引用计数；键不存在时为 0。</returns>
        public static int GetRefCount(string key)
        {
            return ResourceService.GetRefCount(key);
        }

        /// <summary>
        /// 异步加载预制体。成功回调收到 <see cref="GameObject"/>，调用方持有一个资源引用，
        /// 必须在不使用时调用 <see cref="Release"/>。
        /// </summary>
        /// <param name="key">预制体资源地址。</param>
        /// <param name="onLoaded">成功回调，参数为预制体，不得为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void LoadPrefabAsync(string key, LuaFunction onLoaded, LuaFunction onFailed = null)
        {
            if (onLoaded == null)
            {
                Log.Warning("LuaResource.LoadPrefabAsync 忽略空成功回调。");
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaObjectLoad load = new LuaObjectLoad(onLoaded, onFailed);
            try
            {
                ResourceService.LoadAsync<GameObject>(key, load.OnLoaded, load.OnFailed);
            }
            catch (Exception exception)
            {
                load.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 异步加载文本资源。成功回调收到字符串内容；成功后调用方持有一个资源引用，
        /// 内容已经取出时通常可以立即 <see cref="Release"/>。
        /// </summary>
        /// <param name="key">文本资源地址。</param>
        /// <param name="onLoaded">成功回调，参数为文本，不得为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void LoadTextAsync(string key, LuaFunction onLoaded, LuaFunction onFailed = null)
        {
            if (onLoaded == null)
            {
                Log.Warning("LuaResource.LoadTextAsync 忽略空成功回调。");
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaTextLoad load = new LuaTextLoad(onLoaded, onFailed, false);
            try
            {
                ResourceService.LoadAsync<TextAsset>(key, load.OnLoaded, load.OnFailed);
            }
            catch (Exception exception)
            {
                load.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 异步加载字节资源。成功回调收到一份字节数组副本（<see cref="TextAsset.bytes"/> 每次都会复制），
        /// 业务可以安全保存。
        /// </summary>
        /// <param name="key">字节资源地址。</param>
        /// <param name="onLoaded">成功回调，参数为字节数组，不得为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void LoadBytesAsync(string key, LuaFunction onLoaded, LuaFunction onFailed = null)
        {
            if (onLoaded == null)
            {
                Log.Warning("LuaResource.LoadBytesAsync 忽略空成功回调。");
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaTextLoad load = new LuaTextLoad(onLoaded, onFailed, true);
            try
            {
                ResourceService.LoadAsync<TextAsset>(key, load.OnLoaded, load.OnFailed);
            }
            catch (Exception exception)
            {
                load.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 异步加载任意类型的 Unity 资源，包括贴图、材质、音频、动画和 ScriptableObject。
        /// 成功回调收到 <see cref="UnityEngine.Object"/>，调用方持有一个资源引用，必须调用 <see cref="Release"/>。
        /// </summary>
        /// <param name="key">资源地址。</param>
        /// <param name="onLoaded">成功回调，参数为资源对象，不得为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void LoadAnyAsync(string key, LuaFunction onLoaded, LuaFunction onFailed = null)
        {
            if (onLoaded == null)
            {
                Log.Warning("LuaResource.LoadAnyAsync 忽略空成功回调。");
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaAssetLoad load = new LuaAssetLoad(onLoaded, onFailed);
            try
            {
                ResourceService.LoadAnyAsync(key, load.OnLoaded, load.OnFailed);
            }
            catch (Exception exception)
            {
                load.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 预热一个资源：加载完成后立刻归还临时引用，让它在空闲卸载窗口内保持可用。
        /// 只加载资源、不创建实例池；要预热预制体实例用 <see cref="PrewarmInstancesAsync"/>。
        /// </summary>
        /// <param name="key">资源地址。</param>
        /// <param name="onReady">预热完成的回调，参数为资源地址，可为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void PrewarmAsync(string key, LuaFunction onReady = null, LuaFunction onFailed = null)
        {
            LuaKeyCallback callback = new LuaKeyCallback(onReady, onFailed);
            try
            {
                ResourceService.PrewarmAsync(key, callback.OnReady, callback.OnFailed);
            }
            catch (Exception exception)
            {
                callback.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 异步加载预制体并把实例池预热到目标数量，预热分帧进行。属于冷路径。
        /// </summary>
        /// <param name="key">预制体资源地址。</param>
        /// <param name="count">目标缓存数量，必须大于等于 0。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源地址。</param>
        /// <param name="onReady">预热完成的回调，参数为资源地址，可为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void PrewarmInstancesAsync(
            string key,
            int count,
            string poolName = null,
            LuaFunction onReady = null,
            LuaFunction onFailed = null)
        {
            LuaKeyCallback callback = new LuaKeyCallback(onReady, onFailed);
            try
            {
                ResourceService.PrewarmInstancesAsync(key, count, poolName, callback.OnReady, callback.OnFailed);
            }
            catch (Exception exception)
            {
                callback.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>立即清理所有没有引用的资源，可选回收不可达的原生对象。属于冷路径。</summary>
        /// <param name="unloadUnusedAssets">true 时额外调用一次 <see cref="Resources.UnloadUnusedAssets"/>。</param>
        /// <returns>实际移除的资源条目数量。</returns>
        public static int TrimUnused(bool unloadUnusedAssets = true)
        {
            try
            {
                return ResourceService.TrimUnused(unloadUnusedAssets);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return 0;
            }
        }

        /// <summary>用已经加载的预制体创建实例，并指定对象池名称。父节点为 null 时挂到当前激活场景根。</summary>
        /// <param name="key">已经加载完成的预制体资源地址。</param>
        /// <param name="parent">挂载父节点，可为 null。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源地址。</param>
        /// <returns>可用的实例；资源未加载或不是预制体时返回 null。</returns>
        public static GameObject InstantiateNamed(string key, Transform parent = null, string poolName = null)
        {
            try
            {
                return ResourceService.Instantiate(key, parent, poolName);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>同步加载预制体，会阻塞主线程，只能用于启动期或过场。成功时持有一个引用。</summary>
        /// <param name="key">预制体资源地址。</param>
        /// <returns>加载好的预制体；失败时返回 null。</returns>
        public static GameObject LoadPrefab(string key)
        {
            try
            {
                return ResourceService.Load<GameObject>(key);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>读取已经加载的预制体，不加引用也不触发加载。</summary>
        /// <param name="key">预制体资源地址。</param>
        /// <returns>已加载且类型匹配的预制体；否则返回 null。</returns>
        public static GameObject GetPrefab(string key)
        {
            try
            {
                return ResourceService.Get<GameObject>(key);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>同步读取已经加载的文本资源，不加引用也不触发加载。</summary>
        /// <param name="key">文本资源地址。</param>
        /// <returns>文本内容；未加载或类型不匹配时返回 null。</returns>
        public static string GetText(string key)
        {
            TextAsset asset = ResourceService.Get<TextAsset>(key);
            return asset == null ? null : asset.text;
        }

        /// <summary>用已经加载的预制体创建实例，优先复用实例池里的缓存。</summary>
        /// <param name="key">已经加载完成的预制体资源地址。</param>
        /// <param name="parent">挂载父节点，可为 null。</param>
        /// <returns>可用的实例；资源未加载或不是预制体时返回 null。</returns>
        public static GameObject Instantiate(string key, Transform parent = null)
        {
            try
            {
                return ResourceService.Instantiate(key, parent);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }
        }

        /// <summary>异步创建实例：按需加载预制体再走实例池，成功后回调实例。</summary>
        /// <param name="key">预制体资源地址。</param>
        /// <param name="parent">挂载父节点，可为 null。</param>
        /// <param name="onInstantiated">成功回调，参数为实例，不得为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void InstantiateAsync(
            string key,
            Transform parent,
            LuaFunction onInstantiated,
            LuaFunction onFailed = null)
        {
            if (onInstantiated == null)
            {
                Log.Warning("LuaResource.InstantiateAsync 忽略空成功回调。");
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaObjectLoad load = new LuaObjectLoad(onInstantiated, onFailed);
            try
            {
                ResourceService.InstantiateAsync(key, parent, load.OnLoaded, load.OnFailed);
            }
            catch (Exception exception)
            {
                load.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>异步创建实例并指定对象池名称：按需加载预制体再走实例池，成功后回调实例。</summary>
        /// <param name="key">预制体资源地址。</param>
        /// <param name="parent">挂载父节点，可为 null。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源地址。</param>
        /// <param name="onInstantiated">成功回调，参数为实例，不得为 null。</param>
        /// <param name="onFailed">失败回调，参数为错误文本，可为 null。</param>
        public static void InstantiateNamedAsync(
            string key,
            Transform parent,
            string poolName,
            LuaFunction onInstantiated,
            LuaFunction onFailed = null)
        {
            if (onInstantiated == null)
            {
                Log.Warning("LuaResource.InstantiateNamedAsync 忽略空成功回调。");
                LuaBridge.Release(ref onFailed);
                return;
            }

            LuaObjectLoad load = new LuaObjectLoad(onInstantiated, onFailed);
            try
            {
                ResourceService.InstantiateAsync(key, parent, load.OnLoaded, load.OnFailed, poolName);
            }
            catch (Exception exception)
            {
                load.Dispose();
                Log.Error(exception);
            }
        }

        /// <summary>把预制体实例归还实例池，实例被停用并挂回池根节点。</summary>
        /// <param name="instance">要归还的实例，可为 null。</param>
        public static void ReturnInstance(GameObject instance)
        {
            ResourceService.ReturnInstance(instance);
        }

        /// <summary>归还一个资源引用，计数归零且没有实例池时卸载资源。</summary>
        /// <param name="key">资源地址，可为 null。</param>
        public static void Release(string key)
        {
            ResourceService.Release(key);
        }

        /// <summary>销毁某个预制体的全部缓存实例，保留池和资源引用。</summary>
        /// <param name="key">预制体资源地址。</param>
        /// <returns>实际销毁的缓存实例数量。</returns>
        public static int ClearInstances(string key)
        {
            return ResourceService.ClearInstances(key);
        }

        /// <summary>销毁某个预制体的实例池并归还池持有的资源引用。</summary>
        /// <param name="key">预制体资源地址。</param>
        /// <returns>池被销毁时返回 true；还有实例借出时返回 false。</returns>
        public static bool DestroyInstancePool(string key)
        {
            return ResourceService.DestroyInstancePool(key);
        }
    }

    /// <summary>
    /// 预制体异步加载的 Lua 回调适配器，位于 XLua 层。成功和失败共用一次释放。
    /// <para>寿命：一次加载一个实例，回调触发或注册失败后释放两个 Lua 引用。</para>
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaObjectLoad : IDisposable
    {
        /// <summary>成功回调；触发后为 null。</summary>
        private LuaFunction _onLoaded;

        /// <summary>失败回调，可为 null；触发或成功时释放。</summary>
        private LuaFunction _onFailed;

        /// <summary>创建适配器。</summary>
        /// <param name="onLoaded">成功回调，不得为 null，本类型取得所有权。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        public LuaObjectLoad(LuaFunction onLoaded, LuaFunction onFailed)
        {
            _onLoaded = onLoaded;
            _onFailed = onFailed;
        }

        /// <summary>成功回调：调用 Lua 一次并释放两个引用。</summary>
        /// <param name="value">加载好的预制体或实例，可为 null。</param>
        public void OnLoaded(GameObject value)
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
                handler.Call(value);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：调用 Lua 一次并释放两个引用。</summary>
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
    /// 文本或字节异步加载的 Lua 回调适配器，位于 XLua 层。成功时按模式返回文本或字节数组。
    /// <para>寿命：一次加载一个实例，回调触发或注册失败后释放两个 Lua 引用。</para>
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaTextLoad : IDisposable
    {
        /// <summary>成功回调；触发后为 null。</summary>
        private LuaFunction _onLoaded;

        /// <summary>失败回调，可为 null。</summary>
        private LuaFunction _onFailed;

        /// <summary>true 表示返回字节数组，false 表示返回文本。</summary>
        private readonly bool _asBytes;

        /// <summary>创建适配器。</summary>
        /// <param name="onLoaded">成功回调，不得为 null，本类型取得所有权。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        /// <param name="asBytes">true 返回字节数组，false 返回文本。</param>
        public LuaTextLoad(LuaFunction onLoaded, LuaFunction onFailed, bool asBytes)
        {
            _onLoaded = onLoaded;
            _onFailed = onFailed;
            _asBytes = asBytes;
        }

        /// <summary>成功回调：取出文本或字节，调用 Lua 一次并释放两个引用。</summary>
        /// <param name="asset">加载好的 TextAsset，可为 null。</param>
        public void OnLoaded(TextAsset asset)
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
                if (_asBytes)
                {
                    handler.Call(asset == null ? null : asset.bytes);
                }
                else
                {
                    handler.Call(asset == null ? null : asset.text);
                }
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：调用 Lua 一次并释放两个引用。</summary>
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
    /// 任意类型 Unity 资源异步加载的 Lua 回调适配器，位于 XLua 层。成功和失败共用一次释放。
    /// <para>寿命：一次加载一个实例，回调触发或注册失败后释放两个 Lua 引用。</para>
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaAssetLoad : IDisposable
    {
        /// <summary>成功回调；触发后为 null。</summary>
        private LuaFunction _onLoaded;

        /// <summary>失败回调，可为 null；触发或成功时释放。</summary>
        private LuaFunction _onFailed;

        /// <summary>创建适配器。</summary>
        /// <param name="onLoaded">成功回调，不得为 null，本类型取得所有权。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        public LuaAssetLoad(LuaFunction onLoaded, LuaFunction onFailed)
        {
            _onLoaded = onLoaded;
            _onFailed = onFailed;
        }

        /// <summary>成功回调：调用 Lua 一次并释放两个引用。</summary>
        /// <param name="asset">加载好的资源，可为 null。</param>
        public void OnLoaded(UnityEngine.Object asset)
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
                handler.Call(asset);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：调用 Lua 一次并释放两个引用。</summary>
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
    /// 以资源键为回调参数的 Lua 适配器，位于 XLua 层。预热成功时回调资源键，失败时回调错误文本。
    /// <para>寿命：一次预热一个实例，回调触发或注册失败后释放两个 Lua 引用。</para>
    /// <para>线程：只在 Unity 主线程回调。</para>
    /// </summary>
    internal sealed class LuaKeyCallback : IDisposable
    {
        /// <summary>成功回调，接收资源键；触发后为 null。</summary>
        private LuaFunction _onReady;

        /// <summary>失败回调，可为 null；触发或成功时释放。</summary>
        private LuaFunction _onFailed;

        /// <summary>创建适配器。</summary>
        /// <param name="onReady">成功回调，可为 null，本类型取得所有权。</param>
        /// <param name="onFailed">失败回调，可为 null，本类型取得所有权。</param>
        public LuaKeyCallback(LuaFunction onReady, LuaFunction onFailed)
        {
            _onReady = onReady;
            _onFailed = onFailed;
        }

        /// <summary>成功回调：把资源键交给 Lua 一次并释放两个引用。</summary>
        /// <param name="key">预热完成的资源键，可为 null。</param>
        public void OnReady(string key)
        {
            if (!LuaBridge.IsAlive)
            {
                return;
            }

            LuaFunction handler = _onReady;
            try
            {
                if (handler != null)
                {
                    handler.Call(key);
                }
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>失败回调：把错误文本交给 Lua 一次并释放两个引用。</summary>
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
            LuaBridge.Release(ref _onReady);
            LuaBridge.Release(ref _onFailed);
        }
    }
}
