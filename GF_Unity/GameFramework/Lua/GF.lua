-- GameFramework Lua 门面。
-- 位置：Assets/GameFramework/Lua/GF.lua，模块名 GF。
--
-- 职责：XLua 层的 C# 桥已经把框架服务收成 Lua 可调用的形状，本文件只做纯 Lua 的转发和少量语法糖：
--   日志格式化、任意秒数的循环、按主题名订阅事件、场景选项表、音频分组按名字取。
-- 所在层：Lua 业务基础设施，只被 Lua 引用；不创建 C# 对象，不建线程，不写全局变量。
-- 谁驱动：业务模块和 UI 脚本在启动期 require 一次，Lua 模块缓存保证整张表只建一次。
-- 分配：门面表、各分组表、枚举表和 C# 静态类引用都在启动期建好，之后一直持有；调用只做一次字段读取。
-- 线程：只在 Lua 状态所属线程（Unity 主线程）使用，所有回调都在主拍执行，业务不需要自己加锁。
--
-- 命名约定（与 Docs/07-XLua.md 第 6 节一致）：
--   * 固定前缀 GF 全大写，表示「框架门面、只读、不是业务对象」。用法：local GF = require 'GF'。
--   * 第二段是模块名，PascalCase，与 C# 桥同名并去掉 Lua 前缀：LuaResource -> Resource，LuaSceneFlow -> SceneFlow。
--   * 第三段是接口名，PascalCase，与桥方法逐字一致：GF.Resource.LoadPrefabAsync。
--   * C# 属性是同名无参函数：LuaTime.DeltaSeconds -> GF.Time.DeltaSeconds()；可写属性配 Set 前缀。
--   * 枚举表用模块内的短名，键与 C# 枚举成员逐字一致：GF.Time.TimerType.Second、GF.UI.ViewStatus.Loading。
--   * 参数和选项表键用 camelCase：GF.SceneFlow.Register(key, { unloadOnExit = false })。
--   * 凭证方法用 PascalCase：Cancel / Dispose / IsActive / IsPending。
--
-- 约定：
--   * 需要取消的返回值都带 Cancel()/Dispose()，例如 local timer = GF.Time.Schedule(...); timer:Cancel()
--   * 失败回调收到的参数是错误文本；没有失败回调时只在 C# 侧写日志。
--   * 同一个模块的静态类只在这里取一次，业务不要直接写 CS.GameFramework.XLua.*。
--   * 门面覆盖全部 XLua 桥的公开成员，另外把纯 Lua 的 core.Task 也收进来（GF.Task，首次调用才 require）。
--   * 视图相关接口（GF.UI.GetKey / FindImage / BindButton 等）第一个参数既可以传 Lua 视图表，
--     也可以传 self.host 这样的 C# 视图端口，由 host_of 统一取到 C# 对象。

local GF = {}

-- C# 桥和门面。取一次引用，避免每次调用都走 CS 的字段查找。
local Log = CS.GameFramework.Logging.Log
local LuaTime = CS.GameFramework.XLua.LuaTime
local LuaAsync = CS.GameFramework.XLua.LuaAsync
local LuaEvent = CS.GameFramework.XLua.LuaEvent
local LuaTag = CS.GameFramework.XLua.LuaTag
local LuaNet = CS.GameFramework.XLua.LuaNet
local LuaRpc = CS.GameFramework.XLua.LuaRpc
local LuaResource = CS.GameFramework.XLua.LuaResource
local LuaScene = CS.GameFramework.XLua.LuaScene
local LuaSceneFlow = CS.GameFramework.XLua.LuaSceneFlow
local LuaUI = CS.GameFramework.XLua.LuaUI
local LuaAudio = CS.GameFramework.XLua.LuaAudio
local LuaCoroutine = CS.GameFramework.XLua.LuaCoroutine
local LuaDiagnostics = CS.GameFramework.XLua.LuaDiagnostics
local LuaPool = CS.GameFramework.XLua.LuaPool
local LuaSave = CS.GameFramework.XLua.LuaSave
local LuaScript = CS.GameFramework.XLua.LuaScript

-- 枚举常量用整数登记。C# 侧参数是枚举，xLua 会把整数转成枚举，不依赖 EnumWrap 是否已生成。
local TimerType = { Second = 0, Minute = 1, Hour = 2 }
local BoundaryKind = { None = 0, Minute = 1, Hour = 2, Day = 4, All = 7 }
local AudioChannel = { Music = 0, Effect = 1, Voice = 2, UI = 3 }
local AudioRolloff = { Logarithmic = 0, Linear = 1 }
local UILayer = { Background = 0, Normal = 1, Window = 2, Popup = 3, Tips = 4, Guide = 5, Top = 6 }
local UIViewStatus = { None = 0, Loading = 1, Loaded = 2, Showing = 3, Hidden = 4, Unloading = 5, Unloaded = 6, Failed = 7 }
local SceneTransitionResult = { Started = 0, AlreadyCurrent = 1, NotFound = 2, Rejected = 3, Queued = 4, Unavailable = 5, Invalid = 6 }
local PerformancePressure = { Unknown = 0, Normal = 1, Elevated = 2, High = 3, Critical = 4 }
local SaveLoadStatus = { Ok = 0, NotFound = 1, Corrupted = 2, IoError = 3, TooLarge = 4, InvalidSlot = 5, UnsupportedVersion = 6, Unavailable = 7 }

-- EventTrigger 事件编号，与 C# 的视图桥一致，配合 GF.UI.BindPointer 使用。
local UIPointer = {
    Enter = 0, Exit = 1, Down = 2, Up = 3, Click = 4, Drag = 5, Drop = 6, Scroll = 7,
    UpdateSelected = 8, Select = 9, Deselect = 10, Move = 11, InitializePotentialDrag = 12,
    BeginDrag = 13, EndDrag = 14, Submit = 15, Cancel = 16,
}

--- 取视图的 C# 端口。Lua 视图表有 host 字段，C# 视图组件本身就是端口，其它值原样返回。
--- @param target table|userdata|nil Lua 视图表或 C# 视图端口
--- @return userdata|nil C# 的 UIViewBase 派生组件
local function host_of(target)
    if type(target) == "table" then
        return target.host
    end

    return target
end

-- ---------------------------------------------------------------------------
-- 日志
-- ---------------------------------------------------------------------------

-- 有额外参数时先在 Lua 里格式化，再调用只接收字符串的 C# 重载；没有参数时原样传递。
local function format(message, ...)
    if select("#", ...) == 0 then
        return tostring(message)
    end

    return string.format(tostring(message), ...)
end

GF.Log = {
    Debug = function(message, ...) Log.Debug(format(message, ...)) end,
    Info = function(message, ...) Log.Info(format(message, ...)) end,
    Warning = function(message, ...) Log.Warning(format(message, ...)) end,
    Error = function(message, ...) Log.Error(format(message, ...)) end,
    Fatal = function(message, ...) Log.Fatal(format(message, ...)) end,
}

--- 取显式命名的日志通道。返回 C# 的 LogChannel，业务可以缓存后反复写。
--- @param name string 通道名
--- @return userdata LogChannel
function GF.Log.Channel(name)
    return Log.Channel(name)
end

-- ---------------------------------------------------------------------------
-- 脚本目录
-- ---------------------------------------------------------------------------
-- 只给启动期的模块清单用：把 Addressables 里打了标签的脚本地址交给 core.ModuleCatalog。
-- 查询同步等待目录，会阻塞主拍，只能启动期调用；业务模块不要在这里做别的事。

GF.Script = {
    --- 自动发现的模块标签，与 C# 的 LuaScriptLabels.Module 逐字一致。
    ModuleLabel = 'lua.module',

    --- 列出 Addressables 里带指定标签的脚本地址。
    --- @param label string 标签名
    --- @return string[] 地址数组；Addressables 不可用时是空表
    ListModuleAddresses = function(label) return LuaScript.ListModuleAddresses(label) end,
}

-- ---------------------------------------------------------------------------
-- 时间与计时器
-- ---------------------------------------------------------------------------

GF.Time = {
    TimerType = TimerType,
    BoundaryKind = BoundaryKind,

    NowUnixMilliseconds = function() return LuaTime.NowUnixMilliseconds end,
    DeltaSeconds = function() return LuaTime.DeltaSeconds end,
    TotalSeconds = function() return LuaTime.TotalSeconds end,
    FrameCount = function() return LuaTime.FrameCount end,
    ActiveTimerCount = function() return LuaTime.ActiveTimerCount end,

    --- 固定间隔计时器，间隔只支持整秒、整分、整小时。repeatCount 传 -1 表示无限。
    --- @param timerType integer GF.Time.TimerType 中的值
    --- @param repeatCount integer 触发次数，-1 表示无限
    --- @param handler function 主拍回调，无参数
    --- @return userdata LuaTimer 凭证
    Schedule = function(timerType, repeatCount, handler)
        return LuaTime.Schedule(timerType, repeatCount, handler)
    end,

    --- 订阅整分、整点或整天边界，kinds 可以用按位或组合，例如 BoundaryKind.Minute | BoundaryKind.Hour。
    --- @param kinds integer GF.Time.BoundaryKind 中的值
    --- @param handler function 主拍回调，参数为 (边界类型, UTC 毫秒)
    --- @return userdata LuaTimeSubscription 凭证
    Subscribe = function(kinds, handler)
        return LuaTime.Subscribe(kinds, handler)
    end,

    --- 取消所有计时器和边界订阅。
    --- @return boolean 有取消动作返回 true
    ClearTimers = function() return LuaTime.ClearTimers() end,
}

-- ---------------------------------------------------------------------------
-- 异步
-- ---------------------------------------------------------------------------

--- 任意秒数的循环。每次回调结束后重新注册，回调里抛错会让循环停止，符合 Lua 默认错误语义。
--- @param seconds number 间隔秒数，必须大于 0
--- @param handler function 主拍回调，无参数
--- @return table 带 Cancel() 的循环凭证
local function every(seconds, handler)
    local current = nil
    local stopped = false

    local function tick()
        if stopped then
            return
        end

        handler()
        current = LuaAsync.Delay(seconds, tick)
    end

    current = LuaAsync.Delay(seconds, tick)

    return {
        Cancel = function()
            stopped = true
            if current ~= nil then
                current:Cancel()
                current = nil
            end
        end,
    }
end

GF.Async = {
    PendingCount = function() return LuaAsync.PendingCount end,
    Capacity = function() return LuaAsync.Capacity end,

    --- 延迟若干秒回调。
    --- @param seconds number 延迟秒数
    --- @param handler function 主拍回调，无参数
    --- @param group userdata|nil 要挂入的异步组凭证，nil 表示不挂组
    --- @return userdata LuaAsyncCall 凭证
    Delay = function(seconds, handler, group)
        if group == nil then
            return LuaAsync.Delay(seconds, handler)
        end

        return LuaAsync.Delay(seconds, handler, group)
    end,

    --- 延迟若干拍回调。
    --- @param frames integer 延迟拍数
    --- @param handler function 主拍回调，无参数
    --- @param group userdata|nil 要挂入的异步组凭证，nil 表示不挂组
    --- @return userdata LuaAsyncCall 凭证
    DelayFrames = function(frames, handler, group)
        if group == nil then
            return LuaAsync.DelayFrames(frames, handler)
        end

        return LuaAsync.DelayFrames(frames, handler, group)
    end,

    --- 下一拍回调。
    --- @param handler function 主拍回调，无参数
    --- @param group userdata|nil 要挂入的异步组凭证，nil 表示不挂组
    --- @return userdata LuaAsyncCall 凭证
    NextFrame = function(handler, group)
        if group == nil then
            return LuaAsync.NextFrame(handler)
        end

        return LuaAsync.NextFrame(handler, group)
    end,

    --- 建一个异步分组，组内回调可以一起取消。组同时是 WhenAll 等待点：group:WhenAll(handler)。
    --- @return userdata LuaAsyncGroup
    CreateGroup = function() return LuaAsync.CreateGroup() end,

    Every = every,
}

-- ---------------------------------------------------------------------------
-- 事件
-- ---------------------------------------------------------------------------

GF.Event = {
    --- 订阅事件主题。主题必须先在标签注册表里登记，否则 C# 侧写 Warning 并返回 nil。
    --- @param topic string 完整主题名
    --- @param handler function 主拍回调，参数为 (主题名, ...)
    --- @return userdata|nil LuaEventSubscription 凭证
    Subscribe = function(topic, handler) return LuaEvent.Subscribe(topic, handler) end,

    --- 立即派发事件。
    --- @param topic string 完整主题名
    --- @param ... any 事件参数
    --- @return boolean 派发成功返回 true
    Publish = function(topic, ...)
        if select("#", ...) == 0 then
            return LuaEvent.Publish(topic)
        end

        return LuaEvent.Publish(topic, { ... })
    end,

    --- 把事件放进权重队列。
    --- @param topic string 完整主题名
    --- @param weight integer 权重
    --- @param ... any 事件参数
    --- @return boolean 入队成功返回 true
    Enqueue = function(topic, weight, ...)
        if select("#", ...) == 0 then
            return LuaEvent.Enqueue(topic, weight)
        end

        return LuaEvent.Enqueue(topic, weight, { ... })
    end,

    --- 延迟事件：到期后进入权重队列。
    --- @param topic string 完整主题名
    --- @param delaySeconds number 延迟秒数
    --- @param weight integer 权重
    --- @param ... any 事件参数
    --- @return userdata LuaEventHandle 凭证，用 Cancel() 取消
    Schedule = function(topic, delaySeconds, weight, ...)
        if select("#", ...) == 0 then
            return LuaEvent.Schedule(topic, delaySeconds, weight)
        end

        return LuaEvent.Schedule(topic, delaySeconds, weight, { ... })
    end,

    --- 条件事件：条件每拍求值，返回 true 时派发一次并自动移除。
    --- @param topic string 完整主题名
    --- @param condition function 每拍回调，无参数，返回布尔
    --- @param weight integer 权重
    --- @param ... any 事件参数
    --- @return userdata LuaEventHandle 凭证，用 Cancel() 取消
    When = function(topic, condition, weight, ...)
        if select("#", ...) == 0 then
            return LuaEvent.When(topic, condition, weight)
        end

        return LuaEvent.When(topic, condition, weight, { ... })
    end,

    --- 清空事件队列和延迟项。
    --- @return boolean 有清理动作返回 true
    Clear = function() return LuaEvent.Clear() end,
}

-- ---------------------------------------------------------------------------
-- 标签
-- ---------------------------------------------------------------------------

GF.Tag = {
    Register = function(name) return LuaTag.Register(name) end,
    Has = function(name) return LuaTag.Has(name) end,
    Matches = function(name, query) return LuaTag.Matches(name, query) end,
    IsDescendantOf = function(child, ancestor) return LuaTag.IsDescendantOf(child, ancestor) end,
    Count = function() return LuaTag.Count end,
    Capacity = function() return LuaTag.Capacity end,
}

-- ---------------------------------------------------------------------------
-- 网络
-- ---------------------------------------------------------------------------

GF.Net = {
    --- 建 TCP 连接。建连属于冷路径；nil 表示参数非法或通道容量已满。
    ConnectTcp = function(host, port) return LuaNet.ConnectTcp(host, port) end,

    --- 建 KCP 连接。conv 是会话号。
    ConnectKcp = function(host, port, conv) return LuaNet.ConnectKcp(host, port, conv) end,

    --- 建 WebSocket 连接。url 必须是 ws:// 或 wss://。建连属于冷路径。
    ConnectWebSocket = function(url) return LuaNet.ConnectWebSocket(url) end,

    --- 建 HTTP 通道。
    OpenHttp = function(url) return LuaNet.OpenHttp(url) end,

    --- 关闭一个通道。
    CloseChannel = function(channel) return LuaNet.CloseChannel(channel) end,

    --- 按协议号注册消息处理器，回调参数为 (连接编号, 字节数组)。返回凭证，用 Cancel() 注销。
    RegisterHandler = function(messageId, handler)
        return LuaNet.RegisterHandler(messageId, handler)
    end,

    --- 按协议号注销处理器。优先用 RegisterHandler 返回凭证的 Cancel。
    --- @param messageId integer 协议号
    --- @return boolean 注销成功返回 true
    UnregisterHandler = function(messageId) return LuaNet.UnregisterHandler(messageId) end,

    --- 通道生命周期监听，回调参数为 (事件类型, 通道类型, 连接编号, 说明)。
    RegisterListener = function(handler) return LuaNet.RegisterListener(handler) end,

    ChannelCount = function() return LuaNet.ChannelCount end,
    ChannelCapacity = function() return LuaNet.ChannelCapacity end,
}

-- ---------------------------------------------------------------------------
-- RPC
-- ---------------------------------------------------------------------------

GF.Rpc = {
    RegisterMethod = function(path) return LuaRpc.RegisterMethod(path) end,
    GetMethodId = function(path) return LuaRpc.GetMethodId(path) end,
    RegisterHandler = function(path, handler) return LuaRpc.RegisterHandler(path, handler) end,
    CreateClient = function(channel) return LuaRpc.CreateClient(channel) end,
    CloseClient = function(client) return LuaRpc.CloseClient(client) end,
    ClientCount = function() return LuaRpc.ClientCount end,

    --- 一元调用语法糖。成功返回 LuaRpcCall，失败返回 nil。
    --- @param client userdata LuaRpcClient
    --- @param path string 方法路径
    --- @param request string|nil 请求字节
    --- @param onMessage function|nil 响应回调
    --- @param onCompleted function|nil 结束回调
    --- @return userdata|nil LuaRpcCall
    Unary = function(client, path, request, onMessage, onCompleted)
        if client == nil then
            return nil
        end

        return client:Unary(path, request, onMessage, onCompleted)
    end,
}

-- ---------------------------------------------------------------------------
-- 资源
-- ---------------------------------------------------------------------------

GF.Resource = {
    LoadedCount = function() return LuaResource.LoadedCount end,
    PendingCount = function() return LuaResource.PendingCount end,
    CachedInstanceCount = function() return LuaResource.CachedInstanceCount end,
    ActiveInstanceCount = function() return LuaResource.ActiveInstanceCount end,
    IsLoaded = function(key) return LuaResource.IsLoaded(key) end,
    GetRefCount = function(key) return LuaResource.GetRefCount(key) end,

    --- 加载预制体。回调参数是预制体实例；成功后调用方持有一个资源引用，不需要时调用 Release(key)。
    --- @param key string 资源键
    --- @param onLoaded function|nil 成功回调
    --- @param onFailed function|nil 失败回调，参数为错误文本
    LoadPrefabAsync = function(key, onLoaded, onFailed)
        LuaResource.LoadPrefabAsync(key, onLoaded, onFailed)
    end,

    --- 加载任意 Unity 资源（贴图、材质、音频、动画、ScriptableObject 等）。
    --- @param key string 资源键
    --- @param onLoaded function|nil 成功回调，参数是 UnityEngine.Object
    --- @param onFailed function|nil 失败回调
    LoadAnyAsync = function(key, onLoaded, onFailed)
        LuaResource.LoadAnyAsync(key, onLoaded, onFailed)
    end,

    --- 加载文本资源。
    LoadTextAsync = function(key, onLoaded, onFailed)
        LuaResource.LoadTextAsync(key, onLoaded, onFailed)
    end,

    --- 加载字节资源。
    LoadBytesAsync = function(key, onLoaded, onFailed)
        LuaResource.LoadBytesAsync(key, onLoaded, onFailed)
    end,

    --- 预热：加载后立刻归还临时引用，资源在空闲卸载窗口内保持可用；只加载资源，不建实例池。
    --- @param key string 资源键
    --- @param onReady function|nil 成功回调，参数为资源键
    --- @param onFailed function|nil 失败回调
    PrewarmAsync = function(key, onReady, onFailed)
        LuaResource.PrewarmAsync(key, onReady, onFailed)
    end,

    --- 预热预制体实例。
    PrewarmInstancesAsync = function(key, count, poolName, onReady, onFailed)
        LuaResource.PrewarmInstancesAsync(key, count, poolName, onReady, onFailed)
    end,

    --- 立即卸载所有没有引用的资源，可选回收不可达的原生对象。
    --- @param unloadUnusedAssets boolean|nil 省略时按 true 处理
    --- @return integer 卸载的资源数量
    TrimUnused = function(unloadUnusedAssets)
        if unloadUnusedAssets == nil then
            return LuaResource.TrimUnused(true)
        end

        return LuaResource.TrimUnused(unloadUnusedAssets)
    end,

    GetPrefab = function(key) return LuaResource.GetPrefab(key) end,
    GetText = function(key) return LuaResource.GetText(key) end,

    -- 实例池：取、还、清缓存、销毁池。实例归还后再用会被停用。
    -- 池根节点在 GameFramework/PoolSystem 下，按 poolName 分节点；UI 池用 RectTransform，普通池用 Transform。

    --- 同步加载预制体，会阻塞主拍，只能用于启动期或过场；成功后持有一个引用，用完 Release(key)。
    --- @param key string 资源键
    --- @return userdata|nil 预制体
    LoadPrefab = function(key) return LuaResource.LoadPrefab(key) end,

    --- 同步取一个实例，没有时加载并创建。
    Instantiate = function(key, parent) return LuaResource.Instantiate(key, parent) end,

    --- 异步取一个实例，回调参数为实例或错误文本。
    InstantiateAsync = function(key, parent, onLoaded, onFailed)
        LuaResource.InstantiateAsync(key, parent, onLoaded, onFailed)
    end,

    --- 同步取一个实例，没有时加载并创建。
    InstantiateNamed = function(key, parent, poolName)
        return LuaResource.InstantiateNamed(key, parent, poolName)
    end,

    --- 异步取一个实例。
    InstantiateNamedAsync = function(key, parent, poolName, onLoaded, onFailed)
        LuaResource.InstantiateNamedAsync(key, parent, poolName, onLoaded, onFailed)
    end,

    ReturnInstance = function(instance) LuaResource.ReturnInstance(instance) end,
    Release = function(key) LuaResource.Release(key) end,
    ClearInstances = function(key) return LuaResource.ClearInstances(key) end,
    DestroyInstancePool = function(key) return LuaResource.DestroyInstancePool(key) end,
}

-- ---------------------------------------------------------------------------
-- 场景（低层）
-- ---------------------------------------------------------------------------
-- 直接操作 Addressables 场景，不经过状态机，适合叠加的临时场景或过场。
-- 推荐用 GF.SceneFlow 的场景状态机；只有需要手控加载/卸载时才用这一段。

GF.Scene = {
    ActiveSceneName = function() return LuaScene.ActiveSceneName end,
    LoadedCount = function() return LuaScene.LoadedCount end,
    IsLoaded = function(key) return LuaScene.IsLoaded(key) end,
    GetProgress = function(key) return LuaScene.GetProgress(key) end,

    --- 加载场景。回调参数 (场景名, 构建下标)；additive 为 true 时叠加加载。
    --- @param key string 场景键
    --- @param additive boolean|nil 是否叠加加载
    --- @param onLoaded function|nil 成功回调
    --- @param onFailed function|nil 失败回调
    LoadAsync = function(key, additive, onLoaded, onFailed)
        LuaScene.LoadAsync(key, additive == true, onLoaded, onFailed)
    end,

    --- 卸载场景。回调参数：无参数或错误文本。
    UnloadAsync = function(key, onUnloaded, onFailed)
        LuaScene.UnloadAsync(key, onUnloaded, onFailed)
    end,

    SetActive = function(key) return LuaScene.SetActive(key) end,
}

-- ---------------------------------------------------------------------------
-- 场景状态机
-- ---------------------------------------------------------------------------
-- 每个场景登记成一个状态，切换场景就是切换状态，加载/卸载由状态机生命周期驱动。

GF.SceneFlow = {
    -- 切换结果，与 C# SceneTransitionResult 的整数值一致。
    Result = SceneTransitionResult,

    -- 当前状态的场景键；没有当前状态时是空字符串。
    CurrentKey = function() return LuaSceneFlow.CurrentKey end,
    -- 当前状态的场景是否已经加载完成。
    IsReady = function() return LuaSceneFlow.IsReady end,
    -- 当前状态的场景加载进度，0 到 1。
    Progress = function() return LuaSceneFlow.Progress end,
    -- 已登记的场景数量。
    StateCount = function() return LuaSceneFlow.StateCount end,
    -- 场景键是否已经登记。
    Contains = function(key) return LuaSceneFlow.Contains(key) end,

    --- 登记一个场景状态。options 表：
    ---   address          Addressables 地址；省略时用 key，传 "" 表示纯逻辑状态（不加载场景）
    ---   unloadOnExit     离开时是否卸载场景，默认 true
    ---   activateOnLoad   加载完成后是否设为激活场景，默认 true
    ---   onEnter          进入回调，无参数
    ---   onLoaded         加载完成回调，参数 (场景名, 构建下标)
    ---   onFailed         加载失败回调，参数 (错误文本)
    ---   onExit           退出回调，无参数
    ---   onUnloaded       卸载完成回调，无参数
    ---   onUpdate         每拍回调，无参数；帧增量用 GF.Time.DeltaSeconds() 读
    --- 同一个 key 重复登记返回 false。回调按状态机顺序执行：onEnter → onLoaded/onFailed → onExit → onUnloaded。
    --- @param key string 场景键
    --- @param options table|nil 选项表
    --- @return boolean 登记成功返回 true
    Register = function(key, options)
        local opts = options or {}
        local address = opts.address
        if address == nil then
            address = key
        end

        return LuaSceneFlow.Register(
            key,
            address,
            opts.unloadOnExit ~= false,
            opts.activateOnLoad ~= false,
            opts.onEnter,
            opts.onLoaded,
            opts.onFailed,
            opts.onExit,
            opts.onUnloaded,
            opts.onUpdate)
    end,

    --- 注销一个场景状态并释放它的 Lua 回调；正在运行或没有登记时返回 false。
    Unregister = function(key) return LuaSceneFlow.Unregister(key) end,

    --- 按场景键切换，返回 GF.SceneFlow.Result 之一。
    --- 切换过程中再调用会排队（Queued），当前切换完成后按最后一次请求继续。
    Change = function(key) return LuaSceneFlow.Change(key) end,
}

-- ---------------------------------------------------------------------------
-- 界面
-- ---------------------------------------------------------------------------

GF.UI = {
    Layer = UILayer,
    ViewStatus = UIViewStatus,
    Pointer = UIPointer,

    OpenCount = function() return LuaUI.OpenCount end,
    CacheCount = function() return LuaUI.CacheCount end,
    IsOpen = function(key) return LuaUI.IsOpen(key) end,
    CacheSeconds = function() return LuaUI.CacheSeconds end,

    --- 取面板状态整数，取值见 GF.UI.ViewStatus。可以传打开键，也可以传视图表或 C# 视图端口。
    --- @param target string|table|userdata 面板资源键、Lua 视图表或 C# 视图
    --- @return integer
    GetState = function(target)
        if type(target) == "string" then
            return LuaUI.GetState(target)
        end

        return LuaUI.GetState(host_of(target))
    end,

    -- 打开面板。层级由预制体根节点继承的视图基类决定，这里不再传 layer。
    -- 回调参数：Lua 视图表；纯 C# 视图时是 C# 视图对象。
    -- 兼容旧写法 Open(key, layer, onOpened, onFailed)，第二个参数是数字时忽略层级。
    --- @param key string 面板资源键
    --- @param onOpened function|nil 成功回调
    --- @param onFailed function|nil 失败回调
    --- @param legacyOnFailed function|nil 旧写法里的失败回调
    Open = function(key, onOpened, onFailed, legacyOnFailed)
        if type(onOpened) == "number" then
            LuaUI.Open(key, onFailed, legacyOnFailed)
            return
        end

        LuaUI.Open(key, onOpened, onFailed)
    end,

    --- 在回调里打开另一个面板，内部走协程，不递归进当前回调栈。参数与 Open 一致。
    --- @param key string 面板资源键
    --- @param onOpened function|nil 成功回调
    --- @param onFailed function|nil 失败回调
    OpenAsync = function(key, onOpened, onFailed) LuaUI.OpenAsync(key, onOpened, onFailed) end,

    -- 关闭面板；默认隐藏并进入缓存。
    Close = function(key) return LuaUI.Close(key) end,
    -- 关闭并立即卸载，不进入缓存。
    CloseImmediate = function(key) return LuaUI.CloseImmediate(key) end,
    CloseTop = function() return LuaUI.CloseTop() end,

    --- 关闭全部面板。releaseCache 为 true 时连缓存一起卸载。
    --- @param releaseCache boolean|nil 省略时保留缓存
    CloseAll = function(releaseCache)
        if releaseCache == nil then
            LuaUI.CloseAll()
            return
        end

        LuaUI.CloseAll(releaseCache == true)
    end,

    -- -----------------------------------------------------------------------
    -- 视图身份与状态：第一个参数可以传 Lua 视图表，也可以传 self.host
    -- -----------------------------------------------------------------------

    --- 视图打开键。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @return string|nil
    GetKey = function(view) return LuaUI.GetKey(host_of(view)) end,

    --- 视图层级整数，子视图为 -1。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @return integer
    GetLayer = function(view) return LuaUI.GetLayer(host_of(view)) end,

    --- 视图根节点 Transform。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @return userdata|nil
    GetTransform = function(view) return LuaUI.GetTransform(host_of(view)) end,

    --- 视图根节点 GameObject。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @return userdata|nil
    GetGameObject = function(view) return LuaUI.GetGameObject(host_of(view)) end,

    --- 视图挂着的 Lua 控制器表；纯 C# 视图或没有控制器时返回 nil。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @return table|nil
    GetController = function(view) return LuaUI.GetController(host_of(view)) end,

    --- 视图是否正在显示。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @return boolean
    IsShowing = function(view) return LuaUI.IsShowing(host_of(view)) end,

    --- 直接切换视图根的激活状态，不推进状态机。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @param visible boolean 目标状态
    SetVisible = function(view, visible) LuaUI.SetVisible(host_of(view), visible == true) end,

    --- 关闭视图本身。根视图隐藏并进入缓存，子视图从父视图移除并归还对象池。
    --- @param view table|userdata Lua 视图表或 C# 视图
    CloseSelf = function(view) LuaUI.CloseSelf(host_of(view)) end,

    --- 关闭并立即卸载视图，不进入缓存。
    --- @param view table|userdata Lua 视图表或 C# 视图
    CloseSelfImmediate = function(view) LuaUI.CloseSelfImmediate(host_of(view)) end,

    --- 给视图订阅事件，隐藏或卸载时自动取消。回调第一个参数是主题名。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @param topic string 完整主题名
    --- @param handler function 主拍回调
    --- @return boolean 订阅成功返回 true
    Subscribe = function(view, topic, handler)
        return LuaUI.Subscribe(host_of(view), topic, handler)
    end,

    -- -----------------------------------------------------------------------
    -- 子视图
    -- -----------------------------------------------------------------------

    -- 子视图一般用 view:CreateChild；这两个入口给不方便持有视图表的工具代码。
    --- 异步创建子视图，跟随父视图生命周期。
    --- @param view table|userdata 父视图
    --- @param key string 子视图资源键
    --- @param parent userdata|nil 挂载父节点，nil 表示父视图根节点
    --- @param onLoaded function|nil 成功回调
    --- @param onFailed function|nil 失败回调
    CreateChild = function(view, key, parent, onLoaded, onFailed)
        local owner = host_of(view)
        if owner == nil then
            if onFailed ~= nil then
                onFailed("父视图为空。")
            end
            return
        end

        LuaUI.CreateChild(owner, key, parent, onLoaded, onFailed)
    end,

    --- 销毁一个直接子视图。child 可以传 Lua 视图表或 C# 视图。
    --- @param view table|userdata 父视图
    --- @param child table|userdata 子视图
    DestroyChild = function(view, child)
        local owner = host_of(view)
        if owner == nil or child == nil then
            return
        end

        LuaUI.DestroyChild(owner, host_of(child))
    end,

    -- -----------------------------------------------------------------------
    -- 组件查找：只在 OnInit / OnBindComponents / OnShow 里用，不要放进 OnUpdate
    -- -----------------------------------------------------------------------

    --- 按相对路径取 Image。
    FindImage = function(view, path) return LuaUI.FindImage(host_of(view), path) end,
    --- 按相对路径取 RawImage。
    FindRawImage = function(view, path) return LuaUI.FindRawImage(host_of(view), path) end,
    --- 按相对路径取 UGUI Text。
    FindText = function(view, path) return LuaUI.FindText(host_of(view), path) end,
    --- 按相对路径取 Button。
    FindButton = function(view, path) return LuaUI.FindButton(host_of(view), path) end,
    --- 按相对路径取 Toggle。
    FindToggle = function(view, path) return LuaUI.FindToggle(host_of(view), path) end,
    --- 按相对路径取 Slider。
    FindSlider = function(view, path) return LuaUI.FindSlider(host_of(view), path) end,
    --- 按相对路径取 ScrollRect。
    FindScrollRect = function(view, path) return LuaUI.FindScrollRect(host_of(view), path) end,
    --- 按相对路径取 UGUI InputField。
    FindInput = function(view, path) return LuaUI.FindInput(host_of(view), path) end,
    --- 按相对路径取 UGUI Dropdown。
    FindDropdown = function(view, path) return LuaUI.FindDropdown(host_of(view), path) end,
    --- 按相对路径取 CanvasGroup。
    FindCanvasGroup = function(view, path) return LuaUI.FindCanvasGroup(host_of(view), path) end,
    --- 按相对路径取 Animator。
    FindAnimator = function(view, path) return LuaUI.FindAnimator(host_of(view), path) end,
    --- 按相对路径取 RectTransform。
    FindRect = function(view, path) return LuaUI.FindRect(host_of(view), path) end,
    --- 按相对路径取子节点 GameObject。
    FindObject = function(view, path) return LuaUI.FindObject(host_of(view), path) end,

    --- 按相对路径和 C# 类型取组件，给 TMP 等未登记的 Unity 类型使用。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @param path string 相对路径
    --- @param componentType userdata C# System.Type
    --- @return userdata|nil
    FindComponent = function(view, path, componentType)
        return LuaUI.FindComponent(host_of(view), path, componentType)
    end,

    -- -----------------------------------------------------------------------
    -- 控件监听：隐藏时自动移除，重新显示时在 OnShow 里重新绑定
    -- 第二个参数可以是组件，也可以是相对路径；传组件时不再查找节点。
    -- -----------------------------------------------------------------------

    --- 按钮点击。handler 参数是视图表。
    BindButton = function(view, target, handler) LuaUI.BindButton(host_of(view), target, handler) end,
    --- 开关值变化。handler 参数是视图表和布尔值。
    BindToggle = function(view, target, handler) LuaUI.BindToggle(host_of(view), target, handler) end,
    --- 滑条值变化。handler 参数是视图表和浮点值。
    BindSlider = function(view, target, handler) LuaUI.BindSlider(host_of(view), target, handler) end,
    --- 输入框逐字变化。handler 参数是视图表和文本。
    BindInput = function(view, target, handler) LuaUI.BindInput(host_of(view), target, handler) end,
    --- 输入框结束编辑。handler 参数是视图表和最终文本。
    BindInputEndEdit = function(view, target, handler)
        LuaUI.BindInputEndEdit(host_of(view), target, handler)
    end,
    --- 下拉框选项变化。handler 参数是视图表和选项下标。
    BindDropdown = function(view, target, handler) LuaUI.BindDropdown(host_of(view), target, handler) end,
    --- 滚动视图滚动。handler 参数是视图表和归一化位置 Vector2。
    BindScroll = function(view, target, handler) LuaUI.BindScroll(host_of(view), target, handler) end,
    --- TMP 输入框逐字变化。项目没装 TMP 时 C# 写 Warning。
    BindTmpInput = function(view, target, handler) LuaUI.BindTmpInput(host_of(view), target, handler) end,
    --- TMP 下拉框选项变化。项目没装 TMP 时 C# 写 Warning。
    BindTmpDropdown = function(view, target, handler)
        LuaUI.BindTmpDropdown(host_of(view), target, handler)
    end,

    --- 节点指针事件。target 可以传相对路径、GameObject 或组件，eventType 用 GF.UI.Pointer 常量。
    --- @param view table|userdata Lua 视图表或 C# 视图
    --- @param target string|userdata 相对路径、GameObject 或组件
    --- @param pointerType integer GF.UI.Pointer 中的值
    --- @param handler function 主拍回调
    BindPointer = function(view, target, pointerType, handler)
        LuaUI.BindPointer(host_of(view), target, pointerType, handler)
    end,
}

-- ---------------------------------------------------------------------------
-- 音频
-- ---------------------------------------------------------------------------

GF.Audio = {
    Channel = AudioChannel,
    Rolloff = AudioRolloff,

    MasterVolume = function() return LuaAudio.MasterVolume end,
    SetMasterVolume = function(volume) LuaAudio.MasterVolume = volume end,
    PlayingCount = function() return LuaAudio.PlayingCount end,
    MusicGroupCount = function() return LuaAudio.MusicGroupCount end,
    GetChannelVolume = function(channel) return LuaAudio.GetChannelVolume(channel) end,
    SetChannelVolume = function(channel, volume) LuaAudio.SetChannelVolume(channel, volume) end,

    -- 背景音乐分组。分组之间可以同时播放，各自有自己的音量。
    CreateMusicGroup = function(name, volume) return LuaAudio.CreateMusicGroup(name, volume or 1.0) end,
    GetMusicGroup = function(name) return LuaAudio.GetMusicGroup(name) end,
    HasMusicGroup = function(name) return LuaAudio.HasMusicGroup(name) end,
    DestroyMusicGroup = function(group, fadeOutSeconds) return LuaAudio.DestroyMusicGroup(group, fadeOutSeconds or 0.0) end,
    GetMusicGroupVolume = function(group) return LuaAudio.GetMusicGroupVolume(group) end,
    SetMusicGroupVolume = function(group, volume) return LuaAudio.SetMusicGroupVolume(group, volume) end,

    -- 播放背景音乐。group 可以传分组凭证，也可以直接传分组名；分组名不存在时会先创建。
    -- loop 默认 true，fadeInSeconds 同时作为旧曲目的淡出时长，实现交叉淡化。
    --- @param clipKey string 音频资源键
    --- @param group userdata|string 分组凭证或分组名
    --- @param volume number|nil 音量，默认 1
    --- @param loop boolean|nil 是否循环，默认 true
    --- @param fadeInSeconds number|nil 淡入秒数，默认 0
    --- @return userdata AudioHandle
    PlayMusic = function(clipKey, group, volume, loop, fadeInSeconds)
        if type(group) == "string" then
            return LuaAudio.PlayMusicByGroupName(clipKey, group, volume or 1.0, loop ~= false, fadeInSeconds or 0.0)
        end

        return LuaAudio.PlayMusic(clipKey, group, volume or 1.0, loop ~= false, fadeInSeconds or 0.0)
    end,

    StopMusic = function(group, fadeOutSeconds)
        if type(group) == "string" then
            LuaAudio.StopMusicByGroupName(group, fadeOutSeconds or 0.0)
        else
            LuaAudio.StopMusic(group, fadeOutSeconds or 0.0)
        end
    end,

    PauseMusic = function(group)
        if type(group) == "string" then
            LuaAudio.PauseMusicByGroupName(group)
        else
            LuaAudio.PauseMusic(group)
        end
    end,

    ResumeMusic = function(group)
        if type(group) == "string" then
            LuaAudio.ResumeMusicByGroupName(group)
        else
            LuaAudio.ResumeMusic(group)
        end
    end,

    -- 2D 音效。返回播放凭证，可以暂停、恢复、停止和淡出。
    Play = function(clipKey, channel, volume, loop, fadeInSeconds)
        return LuaAudio.Play(clipKey, channel, volume or 1.0, loop == true, fadeInSeconds or 0.0)
    end,

    -- 3D 音效。坐标是世界坐标；rolloff 传 GF.Audio.Rolloff.Logarithmic 或 .Linear；
    -- occlusion 默认 true，靠 AudioListener 到声源的射线判断障碍物。
    PlayAt = function(clipKey, x, y, z, channel, volume, fadeInSeconds, minDistance, maxDistance, rolloff, occlusion)
        return LuaAudio.PlayAt(clipKey, x, y, z, channel, volume or 1.0, fadeInSeconds or 0.0,
            minDistance or 1.0, maxDistance or 30.0, rolloff or 0, occlusion ~= false)
    end,

    -- 3D 音效，跟随一个 Transform。target 传 CS.UnityEngine.Transform 或组件的 transform。
    PlayFollow = function(clipKey, target, channel, volume, fadeInSeconds, minDistance, maxDistance, rolloff, occlusion)
        return LuaAudio.PlayFollow(clipKey, target, channel, volume or 1.0, fadeInSeconds or 0.0,
            minDistance or 1.0, maxDistance or 30.0, rolloff or 0, occlusion ~= false)
    end,

    -- 单个播放控制。handle 来自 Play / PlayAt / PlayFollow / PlayMusic。
    IsPlaying = function(handle) return LuaAudio.IsPlaying(handle) end,
    IsPaused = function(handle) return LuaAudio.IsPaused(handle) end,
    Pause = function(handle) LuaAudio.Pause(handle) end,
    Resume = function(handle) LuaAudio.Resume(handle) end,
    Stop = function(handle, fadeOutSeconds) LuaAudio.Stop(handle, fadeOutSeconds or 0.0) end,
    SetVolume = function(handle, volume) LuaAudio.SetVolume(handle, volume) end,
    FadeTo = function(handle, volume, durationSeconds) LuaAudio.FadeTo(handle, volume, durationSeconds) end,
    SetPitch = function(handle, pitch) LuaAudio.SetPitch(handle, pitch) end,
    SetPosition = function(handle, x, y, z) LuaAudio.SetPosition(handle, x, y, z) end,
    SetFollow = function(handle, target) LuaAudio.SetFollow(handle, target) end,
    SetOcclusion = function(handle, enabled) LuaAudio.SetOcclusion(handle, enabled) end,

    -- 声道和全局控制。暂停游戏时可以用 PauseAll，只暂停 UI 时用 PauseChannel。
    PauseChannel = function(channel) LuaAudio.PauseChannel(channel) end,
    ResumeChannel = function(channel) LuaAudio.ResumeChannel(channel) end,
    StopChannel = function(channel, fadeOutSeconds) LuaAudio.StopChannel(channel, fadeOutSeconds or 0.0) end,
    PauseAll = function() LuaAudio.PauseAll() end,
    ResumeAll = function() LuaAudio.ResumeAll() end,
    StopAll = function(fadeOutSeconds) LuaAudio.StopAll(fadeOutSeconds or 0.0) end,
    SetListener = function(listener) LuaAudio.SetListener(listener) end,
}

-- ---------------------------------------------------------------------------
-- 协程
-- ---------------------------------------------------------------------------

GF.Coroutine = {
    Run = function(routine) return LuaCoroutine.Run(routine) end,
    Stop = function(routine) LuaCoroutine.Stop(routine) end,
    StopAll = function() LuaCoroutine.StopAll() end,
    WaitSeconds = function(seconds) return LuaCoroutine.WaitSeconds(seconds) end,
    WaitNextFrame = function() return LuaCoroutine.WaitNextFrame() end,
    WaitFrames = function(frames) return LuaCoroutine.WaitFrames(frames) end,
}

-- ---------------------------------------------------------------------------
-- 异步任务（顺序写法）
-- ---------------------------------------------------------------------------
-- core.Task 是纯 Lua 的协程包装，本身 require 'GF'，所以这里首次调用时才加载，避免启动期循环 require。

local TaskModule = nil

--- 取 core.Task 模块，第一次调用时 require 并缓存。
--- @return table core.Task 模块
local function task()
    if TaskModule == nil then
        TaskModule = require 'core.Task'
    end

    return TaskModule
end

GF.Task = {
    --- 启动一个任务体，顺序执行到结束；返回带 Cancel / IsDone 的凭证。
    --- @param body function 任务体，无参数
    --- @return table 任务凭证
    Run = function(body) return task().Run(body) end,

    --- 在任务体里等待一次回调式异步；register(done) 返回的凭证在取消时释放。
    --- @param register function 注册函数，签名 register(done)
    --- @return ... any done 收到的参数
    Await = function(register) return task().Await(register) end,

    --- 等待若干秒。
    --- @param seconds number 非负秒数
    --- @return boolean|... 正常等待不返回值；异步槽位满时返回 false
    Sleep = function(seconds) return task().Sleep(seconds) end,

    --- 等待若干拍。
    --- @param frames integer 大于 0 的拍数
    --- @return boolean|... 正常等待不返回值；异步槽位满时返回 false
    SleepFrames = function(frames) return task().SleepFrames(frames) end,

    --- 等待到下一拍。
    --- @return boolean|... 正常等待不返回值；异步槽位满时返回 false
    NextFrame = function() return task().NextFrame() end,

    --- 等待一组注册函数全部完成，重复回调只算一次。
    --- @param registers function[] 注册函数数组
    All = function(registers) return task().All(registers) end,
}

-- ---------------------------------------------------------------------------
-- 性能诊断
-- ---------------------------------------------------------------------------

GF.Diagnostics = {
    Pressure = PerformancePressure,

    OverallPressure = function() return LuaDiagnostics.OverallPressure end,
    CpuPressure = function() return LuaDiagnostics.CpuPressure end,
    GpuPressure = function() return LuaDiagnostics.GpuPressure end,
    MemoryPressure = function() return LuaDiagnostics.MemoryPressure end,
    BudgetFactor = function() return LuaDiagnostics.BudgetFactor end,
    AverageFps = function() return LuaDiagnostics.AverageFps end,
    FrameMilliseconds = function() return LuaDiagnostics.FrameMilliseconds end,
    SampleCount = function() return LuaDiagnostics.SampleCount end,
    IsCpuSupported = function() return LuaDiagnostics.IsCpuSupported end,
    IsGpuSupported = function() return LuaDiagnostics.IsGpuSupported end,
    IsMemorySupported = function() return LuaDiagnostics.IsMemorySupported end,
    IsPressureAtMost = function(limit) return LuaDiagnostics.IsPressureAtMost(limit) end,

    -- 统计快照属于冷路径，不要每拍调用。
    GetStats = function(windowSeconds) return LuaDiagnostics.GetStats(windowSeconds) end,
}

-- ---------------------------------------------------------------------------
-- 对象池
-- ---------------------------------------------------------------------------

GF.Pool = {
    PoolCount = function() return LuaPool.PoolCount end,
    TotalSeconds = function() return LuaPool.TotalSeconds end,
    BudgetFactor = function() return LuaPool.BudgetFactor end,
    PrewarmQueueCount = function() return LuaPool.PrewarmQueueCount end,
    LastPrewarmCount = function() return LuaPool.LastPrewarmCount end,
    TotalPrewarmCreated = function() return LuaPool.TotalPrewarmCreated end,
    BudgetFailureCount = function() return LuaPool.BudgetFailureCount end,
    DestroyAll = function() return LuaPool.DestroyAll() end,
}

-- ---------------------------------------------------------------------------
-- 存档
-- ---------------------------------------------------------------------------
-- 数据形状：读档返回一张表，顶层分节就是表的键，分节里可以继续嵌套表；
-- 保留键 __version 对应业务档版本号。写档会把整张表重建为一份文档，所以要先读再改再写，
-- 才能保留 C# 分节编解码器写下的其它顶层分节。数值写回时整数存成 64 位整数，浮点存成双精度。

GF.Save = {
    -- 读档状态，与 C# SaveLoadStatus 的整数值一致。
    Status = SaveLoadStatus,

    --- 同步读档，返回表；槽位不存在或校验失败返回 nil。会阻塞主拍，游戏内加载用 LoadAsync。
    --- @param slot string 槽位名
    --- @return table|nil 存档表
    Read = function(slot) return LuaSave.Read(slot) end,

    --- 异步读档，回调参数为 (slot, status, data)，失败时 data 为 nil。
    --- @param slot string 槽位名
    --- @param handler function|nil 完成回调
    --- @return boolean 操作入队成功返回 true
    LoadAsync = function(slot, handler) return LuaSave.LoadAsync(slot, handler) end,

    --- 异步写档，回调参数为 (slot, ok)。提交后可以立刻修改 data，写档用的是提交时的副本。
    --- @param slot string 槽位名
    --- @param data table 存档表
    --- @param handler function|nil 完成回调
    --- @return boolean 操作入队成功返回 true
    Write = function(slot, data, handler) return LuaSave.Write(slot, data, handler) end,

    --- 删除一个槽位的两个轮换文件，槽位不存在也算成功。
    Delete = function(slot) return LuaSave.Delete(slot) end,

    --- 单个槽位摘要，读不到返回 nil。键：slot、sequence、version、saved_at_ms、bytes、status、valid。
    Info = function(slot) return LuaSave.Info(slot) end,

    --- 所有槽位摘要，按保存时间从新到旧排列；空目录返回空表。
    List = function() return LuaSave.List() end,
}

return GF
