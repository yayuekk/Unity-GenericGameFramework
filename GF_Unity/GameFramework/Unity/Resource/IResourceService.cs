using System;
using UnityEngine;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// Unity 资源服务接口，位于 Unity 层。业务和 Lua 通过静态类 <see cref="ResourceService"/> 使用，
    /// 不直接调用 Addressables，也不自己维护资源引用计数和实例池。
    /// <para>
    /// 职责：按资源键加载和释放任意 Unity 资源、维护引用计数、延迟卸载空闲资源、为预制体提供
    /// GameObject 实例池，并在空闲到时间后自动销毁池和卸载预制体。实现由
    /// <c>UnityRuntimeBootstrap</c> 在启动期创建一次并装入静态类，和整个 Unity 运行时同寿命。
    /// </para>
    /// <para>
    /// 引用计数约定：<see cref="LoadAsync{T}"/>、<see cref="LoadAnyAsync"/> 和 <see cref="Load{T}"/>、
    /// <see cref="LoadAny"/> 成功一次就持有一个引用，必须调用 <see cref="Release"/> 归还；
    /// <see cref="Get{T}"/> 只读不加引用。实例池自己持有一个引用，在 <see cref="DestroyInstancePool"/>
    /// 或空闲自动回收时归还，所以业务释放全部引用后池里的预制体不会被提前卸载。
    /// </para>
    /// <para>
    /// 卸载由引用计数和空闲时间共同决定：普通资源归零后等待
    /// <see cref="ResourceOptions.UnusedUnloadSeconds"/>，预制体池在没有借出实例后等待
    /// <see cref="ResourceOptions.PoolUnusedUnloadSeconds"/>，由模块每拍检查；<see cref="TrimUnused"/>
    /// 可以立即清理。池根节点位于 <c>DontDestroyOnLoad</c> 的 <c>GameFramework/PoolSystem</c> 下，
    /// 借出时实例移到正常场景，归还时放回池根节点。
    /// </para>
    /// <para>
    /// 线程：所有成员只在 Unity 主线程调用。加载、实例化和预热属于冷路径，允许分配；
    /// <see cref="Get{T}"/>、<see cref="IsLoaded"/>、<see cref="GetRefCount"/> 和实例归还属于热路径，不分配。
    /// </para>
    /// </summary>
    public interface IResourceService
    {
        /// <summary>已经加载完成的资源键数量。诊断用，遍历计数，不在热路径调用。</summary>
        int LoadedCount { get; }

        /// <summary>仍在加载中的资源键数量。诊断用。</summary>
        int PendingCount { get; }

        /// <summary>已经创建实例池的预制体数量。诊断用。</summary>
        int InstancePoolCount { get; }

        /// <summary>当前缓存中的实例总数。诊断用，遍历池表。</summary>
        int CachedInstanceCount { get; }

        /// <summary>当前借出未归还的实例总数。诊断用，遍历池表。</summary>
        int ActiveInstanceCount { get; }

        /// <summary>模块累计秒数，用于空闲卸载计时，诊断用。</summary>
        double TotalSeconds { get; }

        /// <summary>资源键是否已经加载完成且资源有效。热路径，不分配。</summary>
        /// <param name="key">资源键，可为 null；null 返回 false。</param>
        /// <returns>已加载完成时返回 true。</returns>
        bool IsLoaded(string key);

        /// <summary>资源键当前的引用计数，包含实例池持有的引用。热路径，不分配。</summary>
        /// <param name="key">资源键，可为 null；null 返回 0。</param>
        /// <returns>引用计数；键不存在时为 0。</returns>
        int GetRefCount(string key);

        /// <summary>
        /// 异步加载资源，完成后在主线程回调一次。成功时本调用持有一个引用，调用方必须
        /// <see cref="Release"/>；同一个键已经在加载时不会重复发起加载，回调会在完成时一起触发。
        /// 失败只回调 <paramref name="onFailed"/>，本次不持有引用。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onLoaded">成功回调，不得为 null。资源由本服务持有，调用方不得销毁。</param>
        /// <param name="onFailed">失败回调，可为 null。参数是失败原因，调用方不得长期持有。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        void LoadAsync<T>(string key, Action<T> onLoaded, Action<string> onFailed = null)
            where T : UnityEngine.Object;

        /// <summary>
        /// 异步加载任意类型的 Unity 资源，包括贴图、材质、音频、文本、动画和 ScriptableObject。
        /// 成功后持有一个引用，调用方必须 <see cref="Release"/>。
        /// </summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onLoaded">成功回调，不得为 null。资源由本服务持有，调用方不得销毁。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        void LoadAnyAsync(string key, Action<UnityEngine.Object> onLoaded, Action<string> onFailed = null);

        /// <summary>
        /// 同步加载资源，会阻塞主线程到加载结束，只能用于启动期或过场。成功时持有一个引用，
        /// 调用方必须 <see cref="Release"/>；失败返回 null 并写 Error。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，不得为 null 或空字符串。调用方保留字符串所有权。</param>
        /// <returns>加载好的资源；失败或键为空时返回 null。</returns>
        T Load<T>(string key)
            where T : UnityEngine.Object;

        /// <summary>同步加载任意 Unity 资源，阻塞主线程，只能用于启动期或过场。成功时持有一个引用。</summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <returns>加载好的资源；失败或键为空时返回 null。</returns>
        UnityEngine.Object LoadAny(string key);

        /// <summary>读取已经加载的资源，不加引用也不触发加载。热路径，不分配。</summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">资源键，可为 null。</param>
        /// <returns>已加载且类型匹配的资源；否则返回 null。</returns>
        T Get<T>(string key)
            where T : UnityEngine.Object;

        /// <summary>
        /// 归还一个引用。计数减到 0 后按配置的空闲秒数延迟卸载；键不存在时是空操作。
        /// 热路径，不分配；卸载本身由模块每拍检查或 <see cref="TrimUnused"/> 触发。
        /// </summary>
        /// <param name="key">资源键，可为 null。</param>
        void Release(string key);

        /// <summary>
        /// 预热一个资源：加载完成后立刻归还临时引用，让资源在空闲卸载窗口内保持可用。
        /// 只加载资源、不创建实例池；要预热预制体实例用 <see cref="PrewarmInstancesAsync"/>。属于冷路径。
        /// </summary>
        /// <param name="key">资源键，不得为 null 或空字符串。</param>
        /// <param name="onReady">预热完成的回调，参数是资源键，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        void PrewarmAsync(string key, Action<string> onReady = null, Action<string> onFailed = null);

        /// <summary>
        /// 用已经加载的预制体创建实例池并把缓存预热到目标数量，预热分帧进行，不阻塞主线程。属于冷路径。
        /// </summary>
        /// <param name="key">已经加载完成的预制体资源键。</param>
        /// <param name="count">目标缓存数量，必须大于等于 0。</param>
        /// <returns>已经排队或目标已满足返回 true；资源没加载、不是预制体或池创建失败返回 false。</returns>
        bool SchedulePrewarmInstances(string key, int count);

        /// <summary>
        /// 异步加载预制体并把实例池预热到目标数量，完成后归还临时引用。属于冷路径。
        /// </summary>
        /// <param name="key">预制体资源键，不得为 null 或空字符串。</param>
        /// <param name="count">目标缓存数量，必须大于等于 0。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <param name="onReady">预热完成的回调，参数是资源键，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        void PrewarmInstancesAsync(
            string key,
            int count,
            string poolName = null,
            Action<string> onReady = null,
            Action<string> onFailed = null);

        /// <summary>
        /// 用已经加载的预制体创建一个实例，内部走对象池：优先复用缓存实例，没有才实例化。
        /// 第一次调用会为该预制体创建对象池并持有一个资源引用。借出的实例移到指定父节点，
        /// 父节点为 null 时移到当前激活场景根。属于冷路径。
        /// </summary>
        /// <param name="key">已经加载完成的预制体资源键。</param>
        /// <param name="parent">挂载父节点，可为 null；为 null 时挂到当前激活场景根。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。一个资源键只对应一个池。</param>
        /// <returns>可用的实例；资源未加载或不是 GameObject 时返回 null 并写 Warning。</returns>
        GameObject Instantiate(string key, Transform parent = null, string poolName = null);

        /// <summary>
        /// 异步创建实例：资源未加载时先加载，再走实例池；成功后归还临时引用，池保留预制体。
        /// 适合界面和运行期生成对象，不会阻塞主线程。
        /// </summary>
        /// <param name="key">预制体资源键。</param>
        /// <param name="parent">挂载父节点，可为 null；为 null 时挂到当前激活场景根。</param>
        /// <param name="onInstantiated">成功回调，不得为 null。实例由调用方使用，结束时用 <see cref="ReturnInstance"/> 归还。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        /// <param name="poolName">对象池名称，可为 null；null 时使用资源键。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onInstantiated"/> 为 null。</exception>
        void InstantiateAsync(
            string key,
            Transform parent,
            Action<GameObject> onInstantiated,
            Action<string> onFailed,
            string poolName = null);

        /// <summary>
        /// 把实例归还到池，实例被停用、恢复预制体初始位置和尺寸并挂回池根节点，下次创建时复用。
        /// 不要对池化实例直接 <c>Object.Destroy</c>，否则池的借出计数不会减少。
        /// </summary>
        /// <param name="instance">要归还的实例，可为 null；null 是空操作。</param>
        void ReturnInstance(GameObject instance);

        /// <summary>销毁某个预制体的全部缓存实例，保留池和资源引用。属于冷路径。</summary>
        /// <param name="key">预制体资源键。</param>
        /// <returns>实际销毁的缓存实例数量；没有实例池时返回 0。</returns>
        int ClearInstances(string key);

        /// <summary>
        /// 销毁某个预制体的实例池并归还池持有的资源引用，同时销毁池在 <c>PoolSystem</c> 下的根节点。
        /// 还有实例借出时拒绝销毁并写 Warning。属于冷路径。
        /// </summary>
        /// <param name="key">预制体资源键。</param>
        /// <returns>池被销毁时返回 true；没有池或仍有借出实例时返回 false。</returns>
        bool DestroyInstancePool(string key);

        /// <summary>
        /// 立即清理所有没有引用的资源：普通资源直接卸载，预制体池在没有借出实例时销毁。
        /// 属于冷路径，不要在每帧调用。
        /// </summary>
        /// <param name="unloadUnusedAssets">
        /// true 时清理后调用一次 <see cref="Resources.UnloadUnusedAssets"/>，把不可达的原生对象也回收。
        /// </param>
        /// <returns>实际移除的资源条目数量。</returns>
        int TrimUnused(bool unloadUnusedAssets = true);
    }
}
