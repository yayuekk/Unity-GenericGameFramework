using System;

namespace GameFramework.Unity.Scene
{
    /// <summary>
    /// Unity 场景服务接口，位于 Unity 层。业务和 Lua 通过静态类 <see cref="SceneService"/> 加载、卸载和激活场景，
    /// 不直接散布 <see cref="SceneManager"/> 调用，也不自己处理 Addressables 场景句柄。
    /// <para>
    /// 职责：按 Addressables 场景地址加载和卸载场景，保存已加载场景，提供进度和激活。不负责资源引用计数，
    /// 场景句柄由 Addressables 自己管理；预制体资源仍走 <see cref="Resource.IResourceService"/>。
    /// </para>
    /// <para>
    /// 线程：所有成员只在 Unity 主线程调用。加载和卸载属于冷路径，允许分配；<see cref="IsLoaded"/>、
    /// <see cref="GetProgress"/> 和 <see cref="SetActive"/> 不分配。
    /// </para>
    /// </summary>
    public interface ISceneService
    {
        /// <summary>当前激活的场景。没有激活场景时是默认值。</summary>
        UnityEngine.SceneManagement.Scene ActiveScene { get; }

        /// <summary>已经加载完成的场景数量。诊断用。</summary>
        int LoadedCount { get; }

        /// <summary>场景键是否已经加载完成。热路径，不分配。</summary>
        /// <param name="key">Addressables 场景地址，可为 null。</param>
        /// <returns>加载完成时返回 true。</returns>
        bool IsLoaded(string key);

        /// <summary>场景加载进度，0 到 1；未加载或已加载完成时分别是 0 和 1。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>加载进度。</returns>
        float GetProgress(string key);

        /// <summary>
        /// 异步加载场景，完成后在主线程回调一次。同一个场景已经在加载或已经加载时不重复加载，
        /// 已加载时直接回调当前场景，并按 <paramref name="activateOnLoad"/> 决定要不要激活。
        /// </summary>
        /// <param name="key">Addressables 场景地址，不得为 null 或空字符串。</param>
        /// <param name="mode">单场景还是叠加加载。</param>
        /// <param name="onLoaded">成功回调，不得为 null。参数是加载好的场景。</param>
        /// <param name="onFailed">失败回调，可为 null。参数是失败原因。</param>
        /// <param name="activateOnLoad">加载完成后是否设为激活场景，默认 true。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        void LoadAsync(
            string key,
            UnityEngine.SceneManagement.LoadSceneMode mode,
            Action<UnityEngine.SceneManagement.Scene> onLoaded,
            Action<string> onFailed = null,
            bool activateOnLoad = true);

        /// <summary>
        /// 异步卸载场景，完成后在主线程回调一次。场景没有加载时只回调失败，不抛异常。
        /// </summary>
        /// <param name="key">场景地址，不得为 null。</param>
        /// <param name="onUnloaded">卸载成功回调，可为 null。</param>
        /// <param name="onFailed">失败回调，可为 null。</param>
        void UnloadAsync(string key, Action onUnloaded = null, Action<string> onFailed = null);

        /// <summary>把已加载的场景设为激活场景。热路径，不分配。</summary>
        /// <param name="key">场景地址，可为 null。</param>
        /// <returns>场景存在且设置成功时返回 true。</returns>
        bool SetActive(string key);
    }
}
