-- GameFramework Lua 类型表。
-- 位置：Assets/GameFramework/Lua/Define.lua，模块名 Define。
--
-- 职责：把业务常用的 C#、Unity 和插件类型在启动期一次取到一张只读表里，业务写 Define.GameObject，
-- 不再每次访问 CS.UnityEngine.GameObject。表里保存的是 xLua 的 C# 类型句柄，不是实例。
-- 所在层：Lua 业务基础设施，只被 Lua 引用；不依赖 GF 门面，也不创建任何 C# 对象。
-- 谁驱动：业务在自己模块顶部 require 一次，Lua 的模块缓存保证整张表只建一次。
-- 分配：require 属于启动期冷路径，表与类型句柄是长生命，直到 Lua 虚拟机关闭；之后每次取字段只是一次表读取。
-- 线程：只在 Lua 状态所属线程（主拍）使用，本文件不加锁、不建线程、不创建全局变量。
--
-- 用法：
--   local Define = require 'Define'
--   local go = Define.GameObject("Player")
--   local image = go:GetComponent(Define.Image)
--
-- 约定：
--   * 只放类型，不放实例，也不放枚举值。枚举值继续用 GF 门面的整数常量，例如 GF.Time.TimerType.Second。
--   * 键名用 C# 类型短名；短名冲突时加来源前缀，例如 UnityEngine.Random 是 Define.Random，
--     System.Random 是 Define.SystemRandom。
--   * 新增的类型必须能在当前工程的程序集里解析。本文件在启动期执行，写错一个名字会让整个模块 require 失败，
--     所以只登记 Packages/manifest.json 里已经存在的包和框架自己的公开静态门面。
--   * 业务优先走 GF 门面；只有需要类型本身时（GetComponent / AddComponent / 强转 / 判类型）才用本表。

local Define = {}

-- ---------------------------------------------------------------------------
-- C# 基础类型（System）
-- ---------------------------------------------------------------------------

Define.Math = CS.System.Math
Define.MathF = CS.System.MathF
Define.Convert = CS.System.Convert
Define.DateTime = CS.System.DateTime
Define.DateTimeOffset = CS.System.DateTimeOffset
Define.TimeSpan = CS.System.TimeSpan
Define.Guid = CS.System.Guid
Define.Type = CS.System.Type
Define.Enum = CS.System.Enum
Define.StringBuilder = CS.System.Text.StringBuilder

-- System.Random 与 UnityEngine.Random 同名，加 System 前缀区分。
Define.SystemRandom = CS.System.Random

-- 开放泛型：CS 给的是可调用的泛型入口，构造时补类型参数，
-- 例如 local list = Define.List(CS.System.Int32)()。
Define.List = CS.System.Collections.Generic.List
Define.Dictionary = CS.System.Collections.Generic.Dictionary
Define.HashSet = CS.System.Collections.Generic.HashSet
Define.Queue = CS.System.Collections.Generic.Queue
Define.Stack = CS.System.Collections.Generic.Stack

-- ---------------------------------------------------------------------------
-- Unity 核心
-- ---------------------------------------------------------------------------

-- 对象与层级
Define.Object = CS.UnityEngine.Object
Define.GameObject = CS.UnityEngine.GameObject
Define.Component = CS.UnityEngine.Component
Define.Behaviour = CS.UnityEngine.Behaviour
Define.MonoBehaviour = CS.UnityEngine.MonoBehaviour
Define.ScriptableObject = CS.UnityEngine.ScriptableObject
Define.Transform = CS.UnityEngine.Transform
Define.RectTransform = CS.UnityEngine.RectTransform

-- 数学与几何
Define.Vector2 = CS.UnityEngine.Vector2
Define.Vector3 = CS.UnityEngine.Vector3
Define.Vector4 = CS.UnityEngine.Vector4
Define.Vector2Int = CS.UnityEngine.Vector2Int
Define.Vector3Int = CS.UnityEngine.Vector3Int
Define.Quaternion = CS.UnityEngine.Quaternion
Define.Color = CS.UnityEngine.Color
Define.Color32 = CS.UnityEngine.Color32
Define.Rect = CS.UnityEngine.Rect
Define.RectInt = CS.UnityEngine.RectInt
Define.Bounds = CS.UnityEngine.Bounds
Define.BoundsInt = CS.UnityEngine.BoundsInt
Define.Ray = CS.UnityEngine.Ray
Define.Ray2D = CS.UnityEngine.Ray2D
Define.RaycastHit = CS.UnityEngine.RaycastHit
Define.RaycastHit2D = CS.UnityEngine.RaycastHit2D
Define.Plane = CS.UnityEngine.Plane
Define.LayerMask = CS.UnityEngine.LayerMask
Define.Matrix4x4 = CS.UnityEngine.Matrix4x4
Define.Mathf = CS.UnityEngine.Mathf

-- 全局环境
Define.Time = CS.UnityEngine.Time
Define.Random = CS.UnityEngine.Random
Define.Debug = CS.UnityEngine.Debug
Define.Application = CS.UnityEngine.Application
Define.Screen = CS.UnityEngine.Screen
Define.Input = CS.UnityEngine.Input
Define.Cursor = CS.UnityEngine.Cursor
Define.PlayerPrefs = CS.UnityEngine.PlayerPrefs
Define.QualitySettings = CS.UnityEngine.QualitySettings
Define.SystemInfo = CS.UnityEngine.SystemInfo
Define.JsonUtility = CS.UnityEngine.JsonUtility
Define.Graphics = CS.UnityEngine.Graphics
Define.Resources = CS.UnityEngine.Resources

-- 场景与异步
Define.SceneManager = CS.UnityEngine.SceneManagement.SceneManager
Define.Scene = CS.UnityEngine.SceneManagement.Scene
Define.AsyncOperation = CS.UnityEngine.AsyncOperation
Define.ResourceRequest = CS.UnityEngine.ResourceRequest
Define.Coroutine = CS.UnityEngine.Coroutine
Define.YieldInstruction = CS.UnityEngine.YieldInstruction
Define.WaitForSeconds = CS.UnityEngine.WaitForSeconds
Define.WaitForSecondsRealtime = CS.UnityEngine.WaitForSecondsRealtime
Define.WaitForEndOfFrame = CS.UnityEngine.WaitForEndOfFrame
Define.WaitForFixedUpdate = CS.UnityEngine.WaitForFixedUpdate

-- 渲染与资源
Define.Camera = CS.UnityEngine.Camera
Define.Light = CS.UnityEngine.Light
Define.Material = CS.UnityEngine.Material
Define.Shader = CS.UnityEngine.Shader
Define.Texture = CS.UnityEngine.Texture
Define.Texture2D = CS.UnityEngine.Texture2D
Define.RenderTexture = CS.UnityEngine.RenderTexture
Define.Sprite = CS.UnityEngine.Sprite
Define.TextAsset = CS.UnityEngine.TextAsset
Define.Renderer = CS.UnityEngine.Renderer
Define.SpriteRenderer = CS.UnityEngine.SpriteRenderer
Define.MeshRenderer = CS.UnityEngine.MeshRenderer
Define.SkinnedMeshRenderer = CS.UnityEngine.SkinnedMeshRenderer
Define.MeshFilter = CS.UnityEngine.MeshFilter
Define.Mesh = CS.UnityEngine.Mesh
Define.LineRenderer = CS.UnityEngine.LineRenderer
Define.TrailRenderer = CS.UnityEngine.TrailRenderer
Define.ParticleSystem = CS.UnityEngine.ParticleSystem
Define.ParticleSystemRenderer = CS.UnityEngine.ParticleSystemRenderer

-- 动画与曲线
Define.Animation = CS.UnityEngine.Animation
Define.AnimationClip = CS.UnityEngine.AnimationClip
Define.Animator = CS.UnityEngine.Animator
Define.AnimationCurve = CS.UnityEngine.AnimationCurve
Define.Keyframe = CS.UnityEngine.Keyframe
Define.Gradient = CS.UnityEngine.Gradient

-- 音频
Define.AudioSource = CS.UnityEngine.AudioSource
Define.AudioClip = CS.UnityEngine.AudioClip
Define.AudioListener = CS.UnityEngine.AudioListener
Define.AudioMixer = CS.UnityEngine.Audio.AudioMixer
Define.AudioMixerGroup = CS.UnityEngine.Audio.AudioMixerGroup

-- 物理
Define.Rigidbody = CS.UnityEngine.Rigidbody
Define.Rigidbody2D = CS.UnityEngine.Rigidbody2D
Define.Collider = CS.UnityEngine.Collider
Define.BoxCollider = CS.UnityEngine.BoxCollider
Define.SphereCollider = CS.UnityEngine.SphereCollider
Define.CapsuleCollider = CS.UnityEngine.CapsuleCollider
Define.MeshCollider = CS.UnityEngine.MeshCollider
Define.Collider2D = CS.UnityEngine.Collider2D
Define.BoxCollider2D = CS.UnityEngine.BoxCollider2D
Define.CircleCollider2D = CS.UnityEngine.CircleCollider2D
Define.CharacterController = CS.UnityEngine.CharacterController
Define.Physics = CS.UnityEngine.Physics
Define.Physics2D = CS.UnityEngine.Physics2D

-- 导航、视频、网络请求
Define.NavMeshAgent = CS.UnityEngine.AI.NavMeshAgent
Define.NavMesh = CS.UnityEngine.AI.NavMesh
Define.VideoPlayer = CS.UnityEngine.Video.VideoPlayer
Define.VideoClip = CS.UnityEngine.Video.VideoClip
Define.UnityWebRequest = CS.UnityEngine.Networking.UnityWebRequest

-- ---------------------------------------------------------------------------
-- Unity UI（ugui）
-- ---------------------------------------------------------------------------

-- Canvas 与事件
Define.Canvas = CS.UnityEngine.Canvas
Define.CanvasGroup = CS.UnityEngine.CanvasGroup
Define.CanvasRenderer = CS.UnityEngine.CanvasRenderer
Define.EventSystem = CS.UnityEngine.EventSystems.EventSystem
Define.StandaloneInputModule = CS.UnityEngine.EventSystems.StandaloneInputModule

-- 可见组件
Define.Graphic = CS.UnityEngine.UI.Graphic
Define.Image = CS.UnityEngine.UI.Image
Define.RawImage = CS.UnityEngine.UI.RawImage
Define.Text = CS.UnityEngine.UI.Text
Define.Mask = CS.UnityEngine.UI.Mask
Define.RectMask2D = CS.UnityEngine.UI.RectMask2D
Define.Outline = CS.UnityEngine.UI.Outline
Define.Shadow = CS.UnityEngine.UI.Shadow

-- 交互组件
Define.Selectable = CS.UnityEngine.UI.Selectable
Define.Button = CS.UnityEngine.UI.Button
Define.Toggle = CS.UnityEngine.UI.Toggle
Define.ToggleGroup = CS.UnityEngine.UI.ToggleGroup
Define.Slider = CS.UnityEngine.UI.Slider
Define.ScrollRect = CS.UnityEngine.UI.ScrollRect
Define.Scrollbar = CS.UnityEngine.UI.Scrollbar
Define.InputField = CS.UnityEngine.UI.InputField
Define.Dropdown = CS.UnityEngine.UI.Dropdown

-- 布局
Define.LayoutElement = CS.UnityEngine.UI.LayoutElement
Define.LayoutGroup = CS.UnityEngine.UI.LayoutGroup
Define.HorizontalLayoutGroup = CS.UnityEngine.UI.HorizontalLayoutGroup
Define.VerticalLayoutGroup = CS.UnityEngine.UI.VerticalLayoutGroup
Define.GridLayoutGroup = CS.UnityEngine.UI.GridLayoutGroup
Define.ContentSizeFitter = CS.UnityEngine.UI.ContentSizeFitter
Define.AspectRatioFitter = CS.UnityEngine.UI.AspectRatioFitter

-- 画布缩放与射线
Define.CanvasScaler = CS.UnityEngine.UI.CanvasScaler
Define.GraphicRaycaster = CS.UnityEngine.UI.GraphicRaycaster

-- ---------------------------------------------------------------------------
-- TextMeshPro（com.unity.textmeshpro）
-- ---------------------------------------------------------------------------

Define.TextMeshProUGUI = CS.TMPro.TextMeshProUGUI
Define.TMP_Text = CS.TMPro.TMP_Text
Define.TMP_InputField = CS.TMPro.TMP_InputField
Define.TMP_Dropdown = CS.TMPro.TMP_Dropdown
Define.TMP_FontAsset = CS.TMPro.TMP_FontAsset
Define.TMP_SpriteAsset = CS.TMPro.TMP_SpriteAsset
Define.TMP_ColorGradient = CS.TMPro.TMP_ColorGradient

-- ---------------------------------------------------------------------------
-- Addressables（com.unity.addressables）
-- ---------------------------------------------------------------------------

Define.Addressables = CS.UnityEngine.AddressableAssets.Addressables
Define.AssetReference = CS.UnityEngine.AddressableAssets.AssetReference
Define.AssetReferenceGameObject = CS.UnityEngine.AddressableAssets.AssetReferenceGameObject
Define.AssetReferenceSprite = CS.UnityEngine.AddressableAssets.AssetReferenceSprite
Define.AssetReferenceTexture = CS.UnityEngine.AddressableAssets.AssetReferenceTexture
Define.AsyncOperationHandle = CS.UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle

-- ---------------------------------------------------------------------------
-- URP 与通用渲染（com.unity.render-pipelines.universal）
-- ---------------------------------------------------------------------------

Define.UniversalRenderPipeline = CS.UnityEngine.Rendering.Universal.UniversalRenderPipeline
Define.UniversalRenderPipelineAsset = CS.UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset
Define.UniversalAdditionalCameraData = CS.UnityEngine.Rendering.Universal.UniversalAdditionalCameraData
Define.UniversalAdditionalLightData = CS.UnityEngine.Rendering.Universal.UniversalAdditionalLightData
Define.Volume = CS.UnityEngine.Rendering.Volume
Define.VolumeProfile = CS.UnityEngine.Rendering.VolumeProfile
Define.Bloom = CS.UnityEngine.Rendering.Universal.Bloom
Define.Vignette = CS.UnityEngine.Rendering.Universal.Vignette

-- ---------------------------------------------------------------------------
-- Timeline（com.unity.timeline）
-- ---------------------------------------------------------------------------

Define.PlayableDirector = CS.UnityEngine.Playables.PlayableDirector
Define.TimelineAsset = CS.UnityEngine.Timeline.TimelineAsset
Define.TrackAsset = CS.UnityEngine.Timeline.TrackAsset
Define.AnimationTrack = CS.UnityEngine.Timeline.AnimationTrack
Define.AudioTrack = CS.UnityEngine.Timeline.AudioTrack
Define.SignalReceiver = CS.UnityEngine.Timeline.SignalReceiver

-- ---------------------------------------------------------------------------
-- 框架静态门面（Runtime）
-- ---------------------------------------------------------------------------
-- 业务优先用 GF 门面；这里保留类型句柄，给需要判类型或强转的少数场景。

Define.Log = CS.GameFramework.Logging.Log
Define.TimeService = CS.GameFramework.Runtime.Time.TimeService
Define.DiagnosticsService = CS.GameFramework.Runtime.Diagnostics.DiagnosticsService
Define.PoolService = CS.GameFramework.Runtime.Pool.PoolService
Define.AsyncService = CS.GameFramework.Runtime.Async.AsyncService
Define.EventService = CS.GameFramework.Runtime.Event.EventService
Define.TagService = CS.GameFramework.Runtime.Tag.TagService
Define.NetService = CS.GameFramework.Runtime.Net.NetService
Define.RpcService = CS.GameFramework.Runtime.Net.RpcService
Define.SaveService = CS.GameFramework.Runtime.Save.SaveService

-- ---------------------------------------------------------------------------
-- 框架静态门面（Unity）
-- ---------------------------------------------------------------------------

Define.ResourceService = CS.GameFramework.Unity.Resource.ResourceService
Define.SceneService = CS.GameFramework.Unity.Scene.SceneService
Define.SceneFlowService = CS.GameFramework.Unity.Scene.SceneFlowService
Define.UIService = CS.GameFramework.Unity.UI.UIService
Define.AudioService = CS.GameFramework.Unity.Audio.AudioService
Define.CoroutineService = CS.GameFramework.Unity.Coroutine.CoroutineService

-- ---------------------------------------------------------------------------
-- XLua 桥
-- ---------------------------------------------------------------------------
-- 正常业务走 GF 门面；桥类型只在需要传类型参数或做身份比较时取用。
-- 桥在 Assets/Plugins/XLua/GameFramework，和生成代码同属 XLua 程序集。

Define.LuaTime = CS.GameFramework.XLua.LuaTime
Define.LuaAsync = CS.GameFramework.XLua.LuaAsync
Define.LuaEvent = CS.GameFramework.XLua.LuaEvent
Define.LuaTag = CS.GameFramework.XLua.LuaTag
Define.LuaNet = CS.GameFramework.XLua.LuaNet
Define.LuaRpc = CS.GameFramework.XLua.LuaRpc
Define.LuaResource = CS.GameFramework.XLua.LuaResource
Define.LuaScene = CS.GameFramework.XLua.LuaScene
Define.LuaSceneFlow = CS.GameFramework.XLua.LuaSceneFlow
Define.LuaUI = CS.GameFramework.XLua.LuaUI
Define.LuaAudio = CS.GameFramework.XLua.LuaAudio
Define.LuaCoroutine = CS.GameFramework.XLua.LuaCoroutine
Define.LuaDiagnostics = CS.GameFramework.XLua.LuaDiagnostics
Define.LuaPool = CS.GameFramework.XLua.LuaPool
Define.LuaSave = CS.GameFramework.XLua.LuaSave

return Define
