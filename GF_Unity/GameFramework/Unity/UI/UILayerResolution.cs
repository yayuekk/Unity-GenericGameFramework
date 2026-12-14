using System;
using UnityEngine;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 单个 UI 层级的缩放覆盖项，位于 Unity 层。作为 <see cref="UISystemSettings"/> 的序列化配置，
    /// 保存层级、是否覆盖全局值、参考分辨率和宽高匹配权重，由预制体检视面板编辑。
    /// <para>
    /// 职责：只描述某一层是否偏离全局分辨率；真正写进 <c>CanvasScaler</c> 的时机由
    /// <see cref="UISystemSettings"/> 决定。不持有 Canvas，也不缓存缩放器。
    /// </para>
    /// <para>
    /// 寿命与分配：随 <see cref="UISystemSettings"/> 组件创建，属于启动期长生命；运行期修改只改字段，
    /// 不分配。线程：只在 Unity 主线程读取和写入。
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class UILayerResolution
    {
        /// <summary>覆盖项对应的层级，由检视面板选择。</summary>
        [SerializeField]
        private UILayer _layer = UILayer.Background;

        /// <summary>是否用本项覆盖 <see cref="UISystemSettings.ReferenceResolution"/>；关闭时跟随全局值。</summary>
        [SerializeField]
        private bool _override;

        /// <summary>覆盖后的参考分辨率；宽高都必须大于 0 才会生效。</summary>
        [SerializeField]
        private Vector2 _referenceResolution = new Vector2(1920f, 1080f);

        /// <summary>覆盖后的宽高匹配权重；0 只匹配宽，1 只匹配高。</summary>
        [SerializeField]
        [Range(0f, 1f)]
        private float _matchWidthOrHeight = 0.5f;

        /// <summary>创建一个供 Unity 反序列化的空覆盖项，默认不覆盖全局值。</summary>
        public UILayerResolution()
        {
        }

        /// <summary>创建一个覆盖项。只由 <see cref="UISystemSettings"/> 在补建缺失项时调用。</summary>
        /// <param name="layer">对应的层级。</param>
        /// <param name="referenceResolution">参考分辨率，宽高都必须大于 0。</param>
        /// <param name="matchWidthOrHeight">宽高匹配权重，构造时夹到 0 到 1。</param>
        /// <param name="useOverride">是否立即覆盖全局值。</param>
        public UILayerResolution(
            UILayer layer,
            Vector2 referenceResolution,
            float matchWidthOrHeight,
            bool useOverride)
        {
            _layer = layer;
            _referenceResolution = referenceResolution;
            _matchWidthOrHeight = Mathf.Clamp01(matchWidthOrHeight);
            _override = useOverride;
        }

        /// <summary>对应的层级。</summary>
        public UILayer Layer
        {
            get { return _layer; }
        }

        /// <summary>是否覆盖全局参考分辨率。</summary>
        public bool Override
        {
            get { return _override; }
        }

        /// <summary>参考分辨率；<see cref="Override"/> 为 false 时这个值不生效。</summary>
        public Vector2 ReferenceResolution
        {
            get { return _referenceResolution; }
        }

        /// <summary>宽高匹配权重；<see cref="Override"/> 为 false 时这个值不生效。</summary>
        public float MatchWidthOrHeight
        {
            get { return _matchWidthOrHeight; }
        }

        /// <summary>
        /// 改写覆盖值和开关。由 <see cref="UISystemSettings.SetLayerResolution"/> 在冷路径调用，
        /// 写完由调用方负责刷新对应层的缩放器。
        /// </summary>
        /// <param name="referenceResolution">新的参考分辨率，宽高都必须大于 0。</param>
        /// <param name="matchWidthOrHeight">新的宽高匹配权重，夹到 0 到 1。</param>
        /// <param name="useOverride">是否打开覆盖。</param>
        internal void Set(Vector2 referenceResolution, float matchWidthOrHeight, bool useOverride)
        {
            _referenceResolution = referenceResolution;
            _matchWidthOrHeight = Mathf.Clamp01(matchWidthOrHeight);
            _override = useOverride;
        }

        /// <summary>只改覆盖开关。由 <see cref="UISystemSettings.ClearLayerResolution"/> 调用。</summary>
        /// <param name="useOverride">true 表示启用本项覆盖，false 表示跟随全局值。</param>
        internal void SetOverride(bool useOverride)
        {
            _override = useOverride;
        }
    }
}
