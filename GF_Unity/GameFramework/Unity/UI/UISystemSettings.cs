using System;
using System.Collections.Generic;
using GameFramework.Logging;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// <c>UISystem</c> 节点的运行期设置组件，位于 Unity 层。挂在 <c>GameFramework.prefab</c> 的
    /// <c>UISystem</c> 上，统一保存七个层级 Canvas 的参考分辨率和宽高匹配权重，并在启动后把
    /// <c>UICamera</c> 作为 Overlay 相机加入主相机的 URP 相机栈。
    /// <para>
    /// 职责：层级缩放配置的序列化入口、按层查询和动态修改分辨率、UI 相机和主相机的获取、
    /// URP 相机栈的加入与移除。不打开面板、不推进视图生命周期，也不创建 <see cref="UIModule"/>。
    /// </para>
    /// <para>
    /// 驱动：Unity 在唤醒时调用 <see cref="Awake"/> 注册当前实例，场景启动后由 <see cref="Start"/>
    /// 按配置自动加入主相机栈；之后业务和 Lua 通过静态 <see cref="Instance"/> 读取相机、修改分辨率。
    /// 同一时刻只保留第一个实例，重复对象只写 Warning，不接管层级和相机。
    /// </para>
    /// <para>
    /// 寿命与分配：组件、七个 <see cref="CanvasScaler"/> 引用和默认覆盖项随预制体创建，属于启动期长生命；
    /// 动态修改分辨率和相机栈操作属于冷路径，允许少量分配；本类型没有每拍逻辑，热路径零分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程访问，没有锁。</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UISystemSettings : MonoBehaviour
    {
        /// <summary>默认参考分辨率。序列化值非法或检视面板清空时回退到它。</summary>
        private static readonly Vector2 DefaultReferenceResolution = new Vector2(1920f, 1080f);

        /// <summary>默认宽高匹配权重，0.5 表示宽高各匹配一半。</summary>
        private const float DefaultMatchWidthOrHeight = 0.5f;

        /// <summary>UI 相机在 <c>GameFramework</c> 下的默认对象名，序列化引用失效时按它查找。</summary>
        private const string DefaultUICameraName = "UICamera";

        /// <summary>UI 相机完整查找路径，序列化引用失效时按它兜底。</summary>
        private const string DefaultUICameraPath = "GameFramework/UICamera";

        /// <summary>当前注册的实例；没有或已经销毁时为 null。</summary>
        private static UISystemSettings _instance;

        /// <summary>UI 相机；为空时按 <see cref="DefaultUICameraName"/> 和完整路径查找。</summary>
        [SerializeField]
        [Tooltip("UI 相机。留空时先找 GameFramework 下的 UICamera，再按完整路径查找。")]
        private Camera _uiCamera;

        /// <summary>主相机；为空时每次用 <c>Camera.main</c> 解析。</summary>
        [SerializeField]
        [Tooltip("主相机，UI 相机加入它的 URP 相机栈。留空时使用 Camera.main。")]
        private Camera _mainCamera;

        /// <summary>启动后是否自动把 UI 相机加入主相机栈。运行期仍可手动调用加入和移除接口。</summary>
        [SerializeField]
        [Tooltip("启动后自动把 UICamera 作为 Overlay 相机加入主相机的 URP 相机栈。")]
        private bool _addToMainCameraOnAwake = true;

        /// <summary>所有层级默认使用的参考分辨率。</summary>
        [SerializeField]
        [Tooltip("所有层级默认参考分辨率；按层覆盖项可以单独改写某一层。")]
        private Vector2 _referenceResolution = new Vector2(1920f, 1080f);

        /// <summary>所有层级默认使用的宽高匹配权重，0 只匹配宽，1 只匹配高。</summary>
        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("所有层级默认宽高匹配权重；0 只匹配宽，1 只匹配高。")]
        private float _matchWidthOrHeight = DefaultMatchWidthOrHeight;

        /// <summary>按层级覆盖默认分辨率的配置；未勾选 Override 的层跟随全局值。</summary>
        [SerializeField]
        [Tooltip("按层覆盖默认分辨率。数组里每个层级一项，未勾选 Override 时跟随全局值。")]
        private UILayerResolution[] _layerOverrides = CreateDefaultOverrides();

        /// <summary>七个层级缩放器的运行期引用，下标与 <see cref="UILayer"/> 的 0 到 6 一致。</summary>
        private readonly CanvasScaler[] _scalers = new CanvasScaler[UILayers.Count];

        /// <summary>本实例是否已经注册成功。重复实例不接管层级和相机，销毁时也不清理静态引用。</summary>
        private bool _registered;

        /// <summary>自动加入相机栈时记录的主相机，销毁或移除时优先对它操作。</summary>
        private Camera _stackOwner;

        /// <summary>UI 相机找不到时是否已经写过 Warning，避免每次读取都刷日志。</summary>
        private bool _uiCameraMissingLogged;

        /// <summary>当前注册的实例；没有时为 null。只在 <see cref="Awake"/> 写入、<see cref="OnDestroy"/> 清空。</summary>
        public static UISystemSettings Instance
        {
            get { return _instance; }
        }

        /// <summary>是否已经有实例完成注册。启动流程和自检可以用它探测，不创建实例。</summary>
        public static bool IsReady
        {
            get { return _instance != null; }
        }

        /// <summary>所有层级默认使用的参考分辨率。</summary>
        public Vector2 ReferenceResolution
        {
            get { return _referenceResolution; }
        }

        /// <summary>所有层级默认使用的宽高匹配权重。</summary>
        public float MatchWidthOrHeight
        {
            get { return _matchWidthOrHeight; }
        }

        /// <summary>UI 相机；序列化引用失效时按约定路径查找。找不到返回 null。</summary>
        public Camera UICamera
        {
            get { return ResolveUICamera(); }
        }

        /// <summary>主相机；序列化引用为空时使用 <c>Camera.main</c>。找不到返回 null。</summary>
        public Camera MainCamera
        {
            get { return ResolveMainCamera(); }
        }

        /// <summary>
        /// 唤醒时注册当前实例，并把序列化配置写进已经存在的层级缩放器。
        /// 同场景已经有实例时只写 Warning 并放弃注册，避免两份配置互相覆盖。
        /// </summary>
        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Log.Warning("UISystemSettings 已经存在，忽略重复的 UISystem 设置组件。");
                return;
            }

            _instance = this;
            _registered = true;
            Sanitize();
            ApplyAllLayers();
        }

        /// <summary>
        /// 场景启动后按配置把 UI 相机加入主相机栈。放在 <see cref="Start"/> 是为了让场景里的主相机
        /// 先完成唤醒；没有注册的重复实例不执行。
        /// </summary>
        private void Start()
        {
            if (!_registered || !_addToMainCameraOnAwake)
            {
                return;
            }

            AddToMainCamera(_mainCamera);
        }

        /// <summary>实例销毁时清空静态引用，并把本实例加入的 UI 相机从相机栈移除。</summary>
        private void OnDestroy()
        {
            if (_registered)
            {
                DetachCameraStackOnDestroy();
            }

            _registered = false;
            _stackOwner = null;
            if (_instance == this)
            {
                _instance = null;
            }
        }

        /// <summary>检视面板改值时修正参考分辨率和权重，避免非法序列化值进入运行期。</summary>
        private void OnValidate()
        {
            Sanitize();
        }

        /// <summary>
        /// 把当前配置重新写进全部七个层级的 <see cref="CanvasScaler"/>。层级对象缺失时跳过，
        /// 之后由 <see cref="UIModule"/> 补建时再调用 <see cref="ApplyToScaler"/> 接上。
        /// </summary>
        public void ApplyAllLayers()
        {
            EnsureScalers();
            for (int i = 0; i < _scalers.Length; i++)
            {
                ApplyScaler(i);
            }
        }

        /// <summary>
        /// 解析某一层最终生效的参考分辨率和宽高匹配权重：勾选覆盖时用覆盖项，否则用全局值。
        /// 热路径，不分配。
        /// </summary>
        /// <param name="layer">要查询的层级。</param>
        /// <param name="referenceResolution">解析出的参考分辨率；层级非法时返回全局值。</param>
        /// <param name="matchWidthOrHeight">解析出的宽高匹配权重；层级非法时返回全局值。</param>
        /// <returns>层级是 Background 到 Top 的正式层级时返回 true。</returns>
        public bool TryGetLayerResolution(
            UILayer layer,
            out Vector2 referenceResolution,
            out float matchWidthOrHeight)
        {
            referenceResolution = _referenceResolution;
            matchWidthOrHeight = _matchWidthOrHeight;

            int index = (int)layer;
            if (index < 0 || index >= UILayers.Count)
            {
                return false;
            }

            UILayerResolution entry = FindLayerEntry(layer);
            if (entry != null && entry.Override)
            {
                Vector2 resolution = entry.ReferenceResolution;
                if (resolution.x > 0f && resolution.y > 0f)
                {
                    referenceResolution = resolution;
                    matchWidthOrHeight = Mathf.Clamp01(entry.MatchWidthOrHeight);
                }
            }

            return true;
        }

        /// <summary>
        /// 动态修改所有层级的默认参考分辨率，并立即刷新未勾选覆盖的层。
        /// 冷路径，不分配。
        /// </summary>
        /// <param name="referenceResolution">新的参考分辨率，宽高都必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException">宽或高小于等于 0。</exception>
        public void SetReferenceResolution(Vector2 referenceResolution)
        {
            SetReferenceResolution(referenceResolution, _matchWidthOrHeight);
        }

        /// <summary>
        /// 动态修改所有层级的默认参考分辨率和宽高匹配权重，并立即刷新未勾选覆盖的层。
        /// 冷路径，不分配。
        /// </summary>
        /// <param name="referenceResolution">新的参考分辨率，宽高都必须大于 0。</param>
        /// <param name="matchWidthOrHeight">新的宽高匹配权重，夹到 0 到 1。</param>
        /// <exception cref="ArgumentOutOfRangeException">宽或高小于等于 0。</exception>
        public void SetReferenceResolution(Vector2 referenceResolution, float matchWidthOrHeight)
        {
            ValidateResolution(referenceResolution, nameof(referenceResolution));

            _referenceResolution = referenceResolution;
            _matchWidthOrHeight = Mathf.Clamp01(matchWidthOrHeight);
            ApplyAllLayers();
        }

        /// <summary>
        /// 动态修改单层的参考分辨率和宽高匹配权重，打开该层覆盖并立即刷新。冷路径；
        /// 第一次给某层设置覆盖时可能分配一个更大的数组。
        /// </summary>
        /// <param name="layer">正式层级，不能是 <see cref="UILayer.None"/>。</param>
        /// <param name="referenceResolution">新的参考分辨率，宽高都必须大于 0。</param>
        /// <param name="matchWidthOrHeight">新的宽高匹配权重，夹到 0 到 1。</param>
        /// <exception cref="ArgumentOutOfRangeException">层级非法或分辨率宽高小于等于 0。</exception>
        public void SetLayerResolution(
            UILayer layer,
            Vector2 referenceResolution,
            float matchWidthOrHeight)
        {
            int index = ValidateLayer(layer, nameof(layer));
            ValidateResolution(referenceResolution, nameof(referenceResolution));

            if (_layerOverrides == null)
            {
                _layerOverrides = CreateDefaultOverrides();
            }

            UILayerResolution entry = FindLayerEntry(layer);
            if (entry == null)
            {
                entry = new UILayerResolution(layer, referenceResolution, matchWidthOrHeight, true);
                UILayerResolution[] grown = new UILayerResolution[_layerOverrides.Length + 1];
                Array.Copy(_layerOverrides, grown, _layerOverrides.Length);
                grown[grown.Length - 1] = entry;
                _layerOverrides = grown;
            }
            else
            {
                entry.Set(referenceResolution, matchWidthOrHeight, true);
            }

            EnsureScalers();
            ApplyScaler(index);
        }

        /// <summary>取消某一层的覆盖，让它重新跟随全局参考分辨率，并立即刷新该层。</summary>
        /// <param name="layer">正式层级，不能是 <see cref="UILayer.None"/>。</param>
        /// <returns>取消了覆盖返回 true；层级非法或本来就没有覆盖返回 false。</returns>
        public bool ClearLayerResolution(UILayer layer)
        {
            int index = (int)layer;
            if (index < 0 || index >= UILayers.Count)
            {
                return false;
            }

            UILayerResolution entry = FindLayerEntry(layer);
            if (entry == null || !entry.Override)
            {
                return false;
            }

            entry.SetOverride(false);
            ApplyScaler(index);
            return true;
        }

        /// <summary>
        /// 把 UI 相机作为 Overlay 相机加入指定主相机的 URP 相机栈。已经加入时是空操作。
        /// 传入 null 时使用序列化的主相机或 <c>Camera.main</c>。冷路径，不每拍调用。
        /// </summary>
        /// <param name="mainCamera">承载相机栈的 Base 相机，可为 null；null 时自动解析主相机。</param>
        /// <returns>加入成功或已经在栈里返回 true；找不到相机、不是 URP 或渲染器不支持时返回 false。</returns>
        public bool AddToMainCamera(Camera mainCamera = null)
        {
            Camera target = mainCamera != null ? mainCamera : ResolveMainCamera();
            if (target == null)
            {
                Log.Warning("UI 相机加入失败：找不到主相机。请设置 UISystemSettings 的主相机，或给场景相机加 MainCamera 标签。");
                return false;
            }

            Camera uiCamera = ResolveUICamera();
            if (uiCamera == null)
            {
                Log.Warning("UI 相机加入失败：找不到 UICamera。");
                return false;
            }

            if (ReferenceEquals(target, uiCamera))
            {
                Log.Error("UI 相机加入失败：主相机和 UICamera 是同一个对象。");
                return false;
            }

            UniversalAdditionalCameraData baseData = target.GetComponent<UniversalAdditionalCameraData>();
            if (baseData == null)
            {
                if (UniversalRenderPipeline.asset == null)
                {
                    Log.Warning("UI 相机加入失败：主相机没有 URP 附加数据，且当前没有激活 URP 资产。");
                    return false;
                }

                baseData = target.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }

            if (baseData.renderType != CameraRenderType.Base)
            {
                Log.Warning("UI 相机加入失败：主相机的 URP 渲染类型不是 Base，不能承载相机栈。");
                return false;
            }

            List<Camera> stack = ResolveCameraStack(baseData);
            if (stack == null)
            {
                Log.Warning("UI 相机加入失败：当前 URP 渲染器不支持相机栈，或没有激活 URP 资产。");
                return false;
            }

            UniversalAdditionalCameraData uiData = uiCamera.GetComponent<UniversalAdditionalCameraData>();
            if (uiData == null)
            {
                uiData = uiCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }

            uiData.renderType = CameraRenderType.Overlay;

            if (!stack.Contains(uiCamera))
            {
                stack.Add(uiCamera);
            }

            _stackOwner = target;
            return true;
        }

        /// <summary>
        /// 把 UI 相机从指定主相机的 URP 相机栈移除。传入 null 时优先用上次加入的主相机，
        /// 再退回 <c>Camera.main</c>。冷路径，不每拍调用。
        /// </summary>
        /// <param name="mainCamera">要移除相机栈的 Base 相机，可为 null。</param>
        /// <returns>确实移除返回 true；没有加入、找不到相机或不是 URP 时返回 false。</returns>
        public bool RemoveFromMainCamera(Camera mainCamera = null)
        {
            Camera uiCamera = ResolveUICamera();
            if (uiCamera == null)
            {
                return false;
            }

            Camera target = mainCamera != null
                ? mainCamera
                : (_stackOwner != null ? _stackOwner : ResolveMainCamera());
            if (target == null)
            {
                return false;
            }

            UniversalAdditionalCameraData baseData;
            if (!target.TryGetComponent(out baseData))
            {
                return false;
            }

            List<Camera> stack = ResolveCameraStack(baseData);
            if (stack == null)
            {
                return false;
            }

            bool removed = stack.Remove(uiCamera);
            if (removed && ReferenceEquals(_stackOwner, target))
            {
                _stackOwner = null;
            }

            return removed;
        }

        /// <summary>查询 UI 相机是否已经在指定主相机的 URP 相机栈里。冷路径，不分配。</summary>
        /// <param name="mainCamera">要查询的 Base 相机，可为 null；null 时按上次加入的主相机解析。</param>
        /// <returns>已经在栈里返回 true。</returns>
        public bool IsInMainCameraStack(Camera mainCamera = null)
        {
            Camera uiCamera = ResolveUICamera();
            if (uiCamera == null)
            {
                return false;
            }

            Camera target = mainCamera != null
                ? mainCamera
                : (_stackOwner != null ? _stackOwner : ResolveMainCamera());
            if (target == null)
            {
                return false;
            }

            UniversalAdditionalCameraData baseData;
            if (!target.TryGetComponent(out baseData))
            {
                return false;
            }

            List<Camera> stack = ResolveCameraStack(baseData);
            return stack != null && stack.Contains(uiCamera);
        }

        /// <summary>
        /// 把一个层级的缩放器登记为本组件的动态目标，并立即写入该层配置。
        /// 由 <see cref="UIModule"/> 首次绑定层级时调用；外部不要直接改层级缩放器。
        /// </summary>
        /// <param name="layer">层级。</param>
        /// <param name="scaler">该层级的缩放器，可为 null；null 时忽略。</param>
        internal void ApplyToScaler(UILayer layer, CanvasScaler scaler)
        {
            int index = (int)layer;
            if (scaler == null || index < 0 || index >= _scalers.Length)
            {
                return;
            }

            _scalers[index] = scaler;
            ApplyScaler(index);
        }

        /// <summary>把 Index 对应层级的配置写进缩放器。只由本类型的刷新方法和 <see cref="UIModule"/> 调用。</summary>
        /// <param name="index">0 到 6 的层级下标。</param>
        private void ApplyScaler(int index)
        {
            if (index < 0 || index >= _scalers.Length)
            {
                return;
            }

            CanvasScaler scaler = _scalers[index];
            if (scaler == null)
            {
                return;
            }

            Vector2 resolution;
            float matchWidthOrHeight;
            if (!TryGetLayerResolution((UILayer)index, out resolution, out matchWidthOrHeight))
            {
                return;
            }

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = resolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = matchWidthOrHeight;
        }

        /// <summary>补齐七个层级缩放器引用；缺失或已被销毁的层级按对象名重新查找。冷路径。</summary>
        private void EnsureScalers()
        {
            for (int i = 0; i < _scalers.Length; i++)
            {
                if (_scalers[i] != null)
                {
                    continue;
                }

                Transform child = transform.Find(UILayers.GetName((UILayer)i));
                if (child != null)
                {
                    _scalers[i] = child.GetComponent<CanvasScaler>();
                }
            }
        }

        /// <summary>按层级查找覆盖项；数组不完整或没有这一层时返回 null。</summary>
        /// <param name="layer">要查找的层级。</param>
        /// <returns>匹配的覆盖项或 null。</returns>
        private UILayerResolution FindLayerEntry(UILayer layer)
        {
            if (_layerOverrides == null)
            {
                return null;
            }

            for (int i = 0; i < _layerOverrides.Length; i++)
            {
                UILayerResolution entry = _layerOverrides[i];
                if (entry != null && entry.Layer == layer)
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>
        /// 修正序列化值：分辨率非法时回到 1920×1080，权重夹到 0 到 1，覆盖项数组为空时补七个默认项。
        /// </summary>
        private void Sanitize()
        {
            if (_referenceResolution.x <= 0f || _referenceResolution.y <= 0f)
            {
                _referenceResolution = DefaultReferenceResolution;
            }

            _matchWidthOrHeight = Mathf.Clamp01(_matchWidthOrHeight);

            if (_layerOverrides == null)
            {
                _layerOverrides = CreateDefaultOverrides();
            }
        }

        /// <summary>
        /// 销毁时把 UI 相机从上次加入的主相机栈移除。直接读字段，不再按路径查找，避免退出播放模式时
        /// 因为场景对象已经拆除而写多余的日志；任何一方已经销毁时直接跳过。
        /// </summary>
        private void DetachCameraStackOnDestroy()
        {
            Camera uiCamera = _uiCamera;
            Camera owner = _stackOwner;
            if (uiCamera == null || owner == null)
            {
                return;
            }

            UniversalAdditionalCameraData baseData;
            if (!owner.TryGetComponent(out baseData))
            {
                return;
            }

            List<Camera> stack = ResolveCameraStack(baseData);
            if (stack != null)
            {
                stack.Remove(uiCamera);
            }
        }

        /// <summary>
        /// 取 URP 相机栈；相机不是 Base、当前没有激活 URP 资产或渲染器不支持相机栈时返回 null，
        /// 避免直接访问 <c>cameraStack</c> 在非 URP 环境里抛空引用。
        /// </summary>
        /// <param name="baseData">主相机的 URP 附加数据，可为 null。</param>
        /// <returns>可读写的相机栈列表；不可用时返回 null。</returns>
        private static List<Camera> ResolveCameraStack(UniversalAdditionalCameraData baseData)
        {
            if (baseData == null || baseData.renderType != CameraRenderType.Base)
            {
                return null;
            }

            if (UniversalRenderPipeline.asset == null)
            {
                return null;
            }

            return baseData.cameraStack;
        }

        /// <summary>
        /// 解析 UI 相机：先看序列化引用，再找 <c>GameFramework</c> 下的 <c>UICamera</c>，
        /// 最后按完整路径兜底。找不到只写一次 Warning。
        /// </summary>
        /// <returns>UI 相机或 null。</returns>
        private Camera ResolveUICamera()
        {
            if (_uiCamera != null)
            {
                return _uiCamera;
            }

            Transform parent = transform.parent;
            if (parent != null)
            {
                Transform sibling = parent.Find(DefaultUICameraName);
                if (sibling != null)
                {
                    _uiCamera = sibling.GetComponent<Camera>();
                }
            }

            if (_uiCamera == null)
            {
                GameObject found = GameObject.Find(DefaultUICameraPath);
                if (found != null)
                {
                    _uiCamera = found.GetComponent<Camera>();
                }
            }

            if (_uiCamera == null)
            {
                if (!_uiCameraMissingLogged)
                {
                    _uiCameraMissingLogged = true;
                    Log.Warning("UISystemSettings 找不到 UICamera：请在检视面板指定，或确认 GameFramework/UICamera 存在。");
                }

                return null;
            }

            _uiCameraMissingLogged = false;
            return _uiCamera;
        }

        /// <summary>解析主相机：序列化引用优先，为空时用 <c>Camera.main</c>。</summary>
        /// <returns>主相机或 null。</returns>
        private Camera ResolveMainCamera()
        {
            if (_mainCamera != null)
            {
                return _mainCamera;
            }

            _mainCamera = Camera.main;
            return _mainCamera;
        }

        /// <summary>校验并返回正式层级下标，非法时抛异常。</summary>
        /// <param name="layer">要校验的层级。</param>
        /// <param name="parameterName">异常里显示的参数名。</param>
        /// <returns>0 到 6 的层级下标。</returns>
        /// <exception cref="ArgumentOutOfRangeException">层级是 <see cref="UILayer.None"/> 或越界。</exception>
        private static int ValidateLayer(UILayer layer, string parameterName)
        {
            int index = (int)layer;
            if (index < 0 || index >= UILayers.Count)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    layer,
                    "UI 层级必须是 Background 到 Top 之间的正式层级。");
            }

            return index;
        }

        /// <summary>校验参考分辨率，宽或高小于等于 0 时抛异常。</summary>
        /// <param name="referenceResolution">要校验的分辨率。</param>
        /// <param name="parameterName">异常里显示的参数名。</param>
        /// <exception cref="ArgumentOutOfRangeException">宽或高小于等于 0。</exception>
        private static void ValidateResolution(Vector2 referenceResolution, string parameterName)
        {
            if (referenceResolution.x <= 0f || referenceResolution.y <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    referenceResolution,
                    "参考分辨率的宽高必须大于 0。");
            }
        }

        /// <summary>创建七个默认覆盖项，每个层级一项且都不覆盖全局值。只由字段初始化调用一次。</summary>
        /// <returns>长度为 <see cref="UILayers.Count"/> 的覆盖项数组。</returns>
        private static UILayerResolution[] CreateDefaultOverrides()
        {
            UILayerResolution[] entries = new UILayerResolution[UILayers.Count];
            for (int i = 0; i < entries.Length; i++)
            {
                entries[i] = new UILayerResolution(
                    (UILayer)i,
                    DefaultReferenceResolution,
                    DefaultMatchWidthOrHeight,
                    false);
            }

            return entries;
        }
    }
}
