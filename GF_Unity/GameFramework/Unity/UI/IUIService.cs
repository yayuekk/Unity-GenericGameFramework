using System;
using UnityEngine;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// Unity 界面服务接口，位于 Unity 层。业务和 Lua 通过静态类 <see cref="UIService"/> 按资源键打开、关闭面板，
    /// 不直接操作 Canvas、层级或预制体实例。
    /// <para>
    /// 职责：按视图基类决定层级，维护打开顺序、缓存和子视图；面板本身的控件和业务逻辑由预制体和 Lua 决定。
    /// 资源加载和实例池交给 <see cref="Resource.IResourceService"/>。
    /// </para>
    /// <para>
    /// 线程：所有成员只在 Unity 主线程调用。打开和关闭属于冷路径，允许分配；查询不分配。
    /// </para>
    /// </summary>
    public interface IUIService
    {
        /// <summary>当前打开的面板数量。诊断用。</summary>
        int OpenCount { get; }

        /// <summary>当前缓存中等待复用的面板数量，诊断用。</summary>
        int CacheCount { get; }

        /// <summary>关闭后的缓存秒数；0 表示关闭即卸载。</summary>
        float CacheSeconds { get; }

        /// <summary>指定资源键的面板是否已经打开。热路径，不分配。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>已经打开时返回 true。</returns>
        bool IsOpen(string key);

        /// <summary>
        /// 异步打开面板：按需加载预制体，按视图基类挂到对应层级的最上面。面板已经打开时直接回调现有实例，
        /// 缓存中存在时激活并复用，不重复加载。成功回调收到的实例由界面模块持有，不要自行销毁。
        /// </summary>
        /// <param name="key">面板预制体资源键，不得为 null 或空字符串。</param>
        /// <param name="onOpened">成功回调，不得为 null；参数是打开后的视图。</param>
        /// <param name="onFailed">失败回调，可为 null；参数是失败原因。</param>
        /// <exception cref="ArgumentNullException"><paramref name="onOpened"/> 为 null。</exception>
        void OpenAsync(string key, Action<UIViewBase> onOpened, Action<string> onFailed = null);

        /// <summary>关闭指定面板；默认隐藏并进入缓存。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>找到并关闭时返回 true。</returns>
        bool Close(string key);

        /// <summary>关闭指定面板。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <param name="immediate">true 表示不缓存，直接卸载并归还实例池。</param>
        /// <returns>找到并关闭时返回 true。</returns>
        bool Close(string key, bool immediate);

        /// <summary>关闭打开顺序最靠后的面板，默认进入缓存。热路径，不分配额外对象。</summary>
        /// <returns>关闭成功时返回 true；没有打开的面板时返回 false。</returns>
        bool CloseTop();

        /// <summary>按从新到旧的顺序关闭全部面板，默认进入缓存。</summary>
        void CloseAll();

        /// <summary>关闭全部面板。</summary>
        /// <param name="releaseCache">true 表示连缓存一起卸载并归还实例池。</param>
        void CloseAll(bool releaseCache);

        /// <summary>取面板当前状态；没有打开或缓存时返回 <see cref="UIViewStatus.None"/>。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>当前状态。</returns>
        UIViewStatus GetStatus(string key);

        /// <summary>取面板视图实例；没有打开或缓存时返回 null。只给诊断和 C# 业务使用。</summary>
        /// <param name="key">面板资源键，可为 null。</param>
        /// <returns>缓存的视图实例或 null。</returns>
        UIViewBase GetView(string key);

        /// <summary>
        /// 异步创建子视图，挂到父视图下面并递归管理生命周期。子视图不进入层级和缓存，
        /// 父视图关闭或卸载时自动销毁。
        /// </summary>
        /// <param name="owner">父视图，不得为 null。</param>
        /// <param name="key">子视图预制体资源键，不得为空。</param>
        /// <param name="parent">挂载父节点，可为 null；null 时挂在父视图根节点。</param>
        /// <param name="onLoaded">成功回调，参数是子视图；可为 null。</param>
        /// <param name="onFailed">失败回调，参数是原因；可为 null。</param>
        void CreateChildAsync(
            UIViewBase owner,
            string key,
            Transform parent,
            Action<UIViewBase> onLoaded,
            Action<string> onFailed);

        /// <summary>装入 Lua 桥。组合根在 Lua 启动后调用一次；重复装入同一实现是空操作。</summary>
        /// <param name="bridge">Lua 桥实现，不得为 null；本接口不拥有它的寿命。</param>
        void InstallLuaBridge(IUILuaBridge bridge);

        /// <summary>卸下 Lua 桥并释放常驻 MVC。UI 模块关闭或 Lua 关闭时调用，重复调用是空操作。</summary>
        void UninstallLuaBridge();
    }
}
