using System;
using UnityEngine;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// Unity 界面模块的配置，位于 Unity 层。由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，
    /// <see cref="UIModule"/> 构造时复制其中的值。
    /// <para>
    /// 职责：描述层级根路径、七个 Canvas 的参考分辨率与排序步长、关闭后的缓存时长，以及找不到层级时
    /// 是否补建。具体面板、锚点和动画由预制体和 Lua 决定。
    /// </para>
    /// <para>寿命与分配：一个引用对象，启动期分配一次，属于启动期长生命。</para>
    /// <para>线程：构造完成后只读；只在 Unity 主线程使用。</para>
    /// </summary>
    public sealed class UIOptions
    {
        /// <summary>默认层级根路径，对应 <c>GameFramework.prefab</c> 里的对象层级。</summary>
        public const string DefaultRootPath = "GameFramework/UISystem";

        /// <summary>关闭后默认缓存秒数。到期仍未重新打开就卸载实例。</summary>
        public const float DefaultCacheSeconds = 45f;

        /// <summary>默认配置：1920×1080，宽高各匹配一半，层级排序从 100 起、步长 100，缓存 45 秒。</summary>
        public static readonly UIOptions Default = new UIOptions(new Vector2(1920f, 1080f));

        /// <summary>
        /// 创建界面模块配置。参数在构造期校验，非法值直接抛异常。
        /// </summary>
        /// <param name="referenceResolution">参考分辨率，宽高都必须大于 0。</param>
        /// <param name="matchWidthOrHeight">缩放时宽高匹配权重，0 只匹配宽，1 只匹配高；默认 0.5。</param>
        /// <param name="layerSortingStart">Background 层 Canvas 的排序号；默认 100。</param>
        /// <param name="layerSortingStep">相邻层级的排序号步长，必须大于 0；默认 100。</param>
        /// <param name="cacheSeconds">关闭后缓存秒数，小于 0 按 0 处理；0 表示关闭即卸载。</param>
        /// <param name="rootPath">层级根路径，相对场景根对象，不得为空。</param>
        /// <param name="autoCreateRoot">找不到层级根时是否在场景里补建；播放器和编辑器都默认 true。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// 参考分辨率非法、宽高匹配权重不在 0 到 1 之间，或排序步长小于等于 0。
        /// </exception>
        /// <exception cref="ArgumentNullException"><paramref name="rootPath"/> 为 null 或空白。</exception>
        public UIOptions(
            Vector2 referenceResolution,
            float matchWidthOrHeight = 0.5f,
            int layerSortingStart = UILayers.DefaultSortingStart,
            int layerSortingStep = UILayers.DefaultSortingStep,
            float cacheSeconds = DefaultCacheSeconds,
            string rootPath = DefaultRootPath,
            bool autoCreateRoot = true)
        {
            if (referenceResolution.x <= 0f || referenceResolution.y <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(referenceResolution), "参考分辨率的宽高必须大于 0。");
            }

            if (matchWidthOrHeight < 0f || matchWidthOrHeight > 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(matchWidthOrHeight), "宽高匹配权重必须在 0 到 1 之间。");
            }

            if (layerSortingStep <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(layerSortingStep), "层级排序步长必须大于 0。");
            }

            if (string.IsNullOrWhiteSpace(rootPath))
            {
                throw new ArgumentNullException(nameof(rootPath), "层级根路径不能为空。");
            }

            ReferenceResolution = referenceResolution;
            MatchWidthOrHeight = matchWidthOrHeight;
            LayerSortingStart = layerSortingStart;
            LayerSortingStep = layerSortingStep;
            CacheSeconds = cacheSeconds < 0f ? 0f : cacheSeconds;
            RootPath = rootPath;
            AutoCreateRoot = autoCreateRoot;
        }

        /// <summary>层级的参考分辨率。</summary>
        public Vector2 ReferenceResolution { get; }

        /// <summary>缩放时宽高匹配权重，0 只匹配宽，1 只匹配高。</summary>
        public float MatchWidthOrHeight { get; }

        /// <summary>Background 层的排序号。</summary>
        public int LayerSortingStart { get; }

        /// <summary>相邻层级的排序号步长，始终大于 0。</summary>
        public int LayerSortingStep { get; }

        /// <summary>关闭后缓存秒数，0 表示关闭即卸载。</summary>
        public float CacheSeconds { get; }

        /// <summary>层级根路径，默认 <c>GameFramework/UISystem</c>。</summary>
        public string RootPath { get; }

        /// <summary>找不到层级根时是否补建。</summary>
        public bool AutoCreateRoot { get; }

        /// <summary>取某层的默认排序号。给模块和编辑器工具共用。</summary>
        /// <param name="layer">层级；<see cref="UILayer.None"/> 返回 0。</param>
        /// <returns>该层 Canvas 的排序号。</returns>
        public int GetSortingOrder(UILayer layer)
        {
            return UILayers.GetSortingOrder(layer, LayerSortingStart, LayerSortingStep);
        }
    }
}
