-- GameFramework Lua 场景状态机模块。
-- 位置：Assets/GameFramework/Lua/app/modules/SceneMachine.lua，模块名 app.modules.SceneMachine。
--
-- 职责：把「一个场景一个状态」收成一张 Lua 状态表，启动期统一登记到 GF.SceneFlow，
--   业务只调用 Change(key) 切换场景。场景的加载、卸载、激活和失败回滚由 C# 的 SceneFlowService 驱动，
--   本模块只做三件事：登记状态、转发切换、把生命周期回调转给状态表。
-- 所在层：Lua 业务模块，只依赖 core.Module 和 GF 门面；不直接持有 Addressables 句柄。
-- 谁驱动：core.Modules 按 app.Registry 注册后调用 OnInit / OnStart / OnStop；
--   状态的 OnUpdate 由 C# 场景状态机每拍调用，不需要场景里挂 app.GameLoop。
-- 分配：状态表、每份登记的回调闭包在 OnStart 的登记阶段各建一次，属于启动期长生命；
--   切换和登记属于冷路径；OnUpdate 每拍只做一次空检查和一次 Lua 调用，不分配。
-- 线程：只在 Lua 主状态（Unity 主线程）使用，C# 侧回调也在主拍。
--
-- 怎么加一个场景状态：
--   1. 在下面 STATES 数组里加一张表，key 是切换名，必须唯一。
--   2. address 填 Addressables 场景地址；省略时等于 key；填 '' 表示纯逻辑状态，不加载场景。
--   3. 只写需要用的回调，没写的生命周期直接跳过。
--   4. 真实场景要先在 Addressables 里登记并 Build，否则加载会走到 OnFailed。
--   5. 启动流程在 Boot 状态：预热键写在 BOOT_PREWARM，最短停留写 BOOT_MIN_SECONDS，
--      跑完自动 Change('Main')；启动中途被切走时 OnExit 取消任务。
--
-- 业务切换：
--   local ModuleService = require 'core.ModuleService'
--   local result = ModuleService.Get('scenemachine'):Change('Main')
--   if result ~= GF.SceneFlow.Result.Started then ... end

local Module = require 'core.Module'
local Task = require 'core.Task'
local GF = require 'GF'

-- 切换结果整数到文本。只在写日志时用，属于冷路径。
local RESULT = GF.SceneFlow.Result
local RESULT_NAME = {
    [RESULT.Started] = 'Started',
    [RESULT.AlreadyCurrent] = 'AlreadyCurrent',
    [RESULT.NotFound] = 'NotFound',
    [RESULT.Rejected] = 'Rejected',
    [RESULT.Queued] = 'Queued',
    [RESULT.Unavailable] = 'Unavailable',
    [RESULT.Invalid] = 'Invalid',
}

--- 场景状态表。数组顺序只决定登记顺序，不决定切换顺序。
--- 每个状态是一张表：
---   key            切换名，必填，全局唯一
---   address        Addressables 场景地址；省略时等于 key；'' 表示纯逻辑状态
---   unloadOnExit   离开时是否卸载场景，默认 true
---   activateOnLoad 加载完成后是否设为激活场景，默认 true
---   生命周期回调（都可省略）：
---     OnEnter(machine, state)                                  进入状态
---     OnLoaded(machine, state, sceneName, buildIndex)          场景加载完成；纯逻辑状态收到 (nil, -1)
---     OnFailed(machine, state, errorText)                      加载失败
---     OnExit(machine, state)                                   准备离开
---     OnUnloaded(machine, state)                               场景卸载完成
---     OnUpdate(machine, state, deltaSeconds)                   每拍；热路径，禁止分配
---
--- 状态表在登记之后可以挂运行期字段（例如 Boot 的 state.task / state.progress）。
--- 一个 key 只会有一份登记，所以状态表本身就是这条状态的实例，不需要另外建对象。
---
--- Boot / Main / Battle 默认都是纯逻辑状态，工程里还没有对应的 Addressables 场景。
--- 场景资产登记好以后，把 address 改成场景地址或地址键即可，业务代码不需要改变。

--- 启动期要预热的资源键。空表表示不预热；填进去的键会按顺序串行预热，失败只写 Warning。
local BOOT_PREWARM = {
    -- 'UI_Main',
}

--- 启动画面最短停留秒数。资源全都在缓存里时，至少让启动界面显示这么久，避免一闪而过。
local BOOT_MIN_SECONDS = 0.5

--- 串行预热 BOOT_PREWARM 里的资源。单个失败只写 Warning，不阻断启动。
--- 只能在 Boot 状态的任务体里调用；属于冷路径，允许等待和分配日志文本。
--- @param state table Boot 状态表，读取 BOOT_PREWARM 并写 progress
local function boot_prewarm(state)
    for i = 1, #BOOT_PREWARM do
        local key = BOOT_PREWARM[i]
        Task.Await(function(done)
            GF.Resource.PrewarmAsync(key, function()
                state.progress = i / state.total
                done()
            end, function(errorText)
                GF.Log.Warning("[场景] 预热 '%s' 失败：%s", key, tostring(errorText))
                state.progress = i / state.total
                done()
            end)
        end)
    end
end

--- 启动画面最短停留。预热已经结束时也要让 Boot 至少停留 BOOT_MIN_SECONDS 秒。
--- 只能在 Boot 状态的任务体里调用。
--- @param state table Boot 状态表，写 progress
local function boot_wait(state)
    local minimum = BOOT_MIN_SECONDS
    if type(minimum) ~= 'number' or minimum < 0 then
        minimum = 0
    end

    if minimum > 0 then
        Task.Sleep(minimum)
    end

    state.progress = 1
end

local STATES = {
    -- 启动状态：纯逻辑状态，不加载场景，负责预热和等待，然后切到 Main。
    {
        key = 'Boot',
        address = '',
        unloadOnExit = false,
        activateOnLoad = false,

        --- 进入启动状态：起一个任务串行做预热和最短等待，最后切到 Main。
        --- 切场景发生在任务里，所以 OnExit 取消任务时任务体已经跑完。
        OnEnter = function(machine, state)
            GF.Log.Info("[场景] 启动流程开始。")

            -- 有加载界面时在这里打开；预制体要先登记进 Addressables 并带上打开键。
            -- GF.UI.Open('UI_Loading')

            state.progress = 0
            state.total = #BOOT_PREWARM + 1

            state.task = machine:Track(Task.Run(function()
                boot_prewarm(state)
                boot_wait(state)
                machine:Change('Main')
            end))
        end,

        --- 每拍：把 state.progress 写进加载界面。热路径，只能读字段和调用已有引用。
        OnUpdate = function(machine, state, deltaSeconds)
            -- 有加载界面时把 state.progress（0..1）刷进进度条，例如：
            -- state.bar.fillAmount = state.progress
            -- 禁止在这里 Find 组件或拼字符串。
        end,

        --- 离开启动状态：取消还没跑完的启动任务，避免任务在别的状态里又切一次场景。
        OnExit = function(machine, state)
            machine:CancelBoot(state)
            GF.Log.Info("[场景] 启动流程结束。")

            -- 打开过加载界面就在这里关掉。
            -- GF.UI.Close('UI_Loading')
        end,
    },
    {
        key = 'Main',
        address = '',

        OnEnter = function(machine, state)
            GF.Log.Info("[场景] 进入 '%s'。", state.key)
        end,

        OnExit = function(machine, state)
            GF.Log.Info("[场景] 离开 '%s'。", state.key)
        end,
    },
    {
        key = 'Battle',
        address = '',

        OnEnter = function(machine, state)
            GF.Log.Info("[场景] 进入 '%s'。", state.key)
        end,

        OnExit = function(machine, state)
            GF.Log.Info("[场景] 离开 '%s'。", state.key)
        end,
    },
}

--- 调用一个状态回调。回调抛错只写 Error，不把异常抛回 C# 状态机。
--- 成功路径不分配；失败路径才拼日志文本，属于冷路径。
--- @param handler function|nil 状态上的回调
--- @param machine table 本模块实例
--- @param state table 状态定义表
--- @param ... any 回调参数
local function invoke(handler, machine, state, ...)
    if handler == nil then
        return
    end

    local ok, err = xpcall(handler, Module.Traceback, machine, state, ...)
    if not ok then
        GF.Log.Error("[场景] 状态 '%s' 的回调失败：%s", tostring(state.key), tostring(err))
    end
end

--- 把状态定义转成 GF.SceneFlow.Register 需要的选项表。
--- 六份闭包在登记时各建一次，之后一直复用；纯逻辑状态不会收到 onLoaded 的场景名。
--- @param machine table 本模块实例
--- @param state table 状态定义表
--- @return table 选项表，交给 GF.SceneFlow.Register 读一次
local function build_options(machine, state)
    return {
        address = state.address,
        unloadOnExit = state.unloadOnExit,
        activateOnLoad = state.activateOnLoad,

        onEnter = function()
            invoke(state.OnEnter, machine, state)
        end,

        onLoaded = function(sceneName, buildIndex)
            invoke(state.OnLoaded, machine, state, sceneName, buildIndex)
        end,

        onFailed = function(errorText)
            invoke(state.OnFailed, machine, state, errorText)
        end,

        onExit = function()
            invoke(state.OnExit, machine, state)
        end,

        onUnloaded = function()
            invoke(state.OnUnloaded, machine, state)
        end,

        onUpdate = function()
            local handler = state.OnUpdate
            if handler == nil then
                return
            end

            invoke(handler, machine, state, GF.Time.DeltaSeconds())
        end,
    }
end

local SceneMachine = Module.define {
    name = 'scenemachine',

    -- 启动后自动进入的状态；nil 表示只登记、等业务自己调用 Change。
    initialKey = 'Boot',

    --- 初始化：只建登记表，不碰 C# 场景流程。依赖已经初始化，但其它模块还没有 Start。
    OnInit = function(self)
        self.states = {}
        self.registered = 0
        GF.Log.Info("[场景] 状态机初始化。")
    end,

    --- 启动：登记 STATES 里的全部状态，然后进入 initialKey。
    --- 单个状态登记失败只写 Error，其余状态继续登记；初始状态失败时停在当前场景。
    OnStart = function(self)
        for i = 1, #STATES do
            self:Register(STATES[i])
        end

        if self.initialKey ~= nil then
            self:Change(self.initialKey)
        end
    end,

    --- 停止：只清 Lua 侧登记表。C# 场景流程在组合根关闭时统一释放所有脚本回调。
    OnStop = function(self)
        self.states = nil
        self.registered = 0
        GF.Log.Info("[场景] 状态机停止。")
    end,
}

--- 登记一个场景状态。运行期也可以调用；同一个 key 只能登记一次。
--- @param self table 模块实例
--- @param state table 状态定义表，必须带非空 key
--- @return boolean 登记成功返回 true；参数非法、key 重复或 C# 登记失败返回 false
function SceneMachine:Register(state)
    if self.states == nil then
        GF.Log.Error("[场景] 状态机已经停止，不能再登记状态。")
        return false
    end

    if type(state) ~= 'table' then
        GF.Log.Error("[场景] Register 需要一个状态定义表。")
        return false
    end

    local key = state.key
    if type(key) ~= 'string' or key == '' then
        GF.Log.Error("[场景] 状态定义缺少非空的 key。")
        return false
    end

    if self.states[key] ~= nil then
        GF.Log.Warning("[场景] 状态 '%s' 已经登记，忽略重复定义。", key)
        return false
    end

    if state.address ~= nil and type(state.address) ~= 'string' then
        GF.Log.Error("[场景] 状态 '%s' 的 address 必须是字符串，'' 表示纯逻辑状态。", key)
        return false
    end

    if not GF.SceneFlow.Register(key, build_options(self, state)) then
        GF.Log.Error("[场景] 状态 '%s' 登记到场景流程失败。", key)
        return false
    end

    self.states[key] = state
    self.registered = self.registered + 1
    GF.Log.Info("[场景] 登记状态 '%s'，当前共 %d 个。", key, self.registered)
    return true
end

--- 注销一个没有在运行的状态。正在运行的场景不能注销，先切到别的状态。
--- @param self table 模块实例
--- @param key string 场景键
--- @return boolean 注销成功返回 true
function SceneMachine:Unregister(key)
    if self.states == nil or type(key) ~= 'string' or self.states[key] == nil then
        return false
    end

    if not GF.SceneFlow.Unregister(key) then
        GF.Log.Warning("[场景] 状态 '%s' 正在运行或没有登记，不能注销。", tostring(key))
        return false
    end

    self.states[key] = nil
    self.registered = self.registered - 1
    GF.Log.Info("[场景] 注销状态 '%s'，当前共 %d 个。", tostring(key), self.registered)
    return true
end

--- 按场景键切换状态。切换过程中重复调用会排队，C# 侧按最后一次请求继续。
--- @param self table 模块实例
--- @param key string 场景键
--- @return integer GF.SceneFlow.Result 中的结果码，可直接和 GF.SceneFlow.Result 比较
function SceneMachine:Change(key)
    if self.states == nil then
        GF.Log.Error("[场景] 状态机已经停止，不能切换场景。")
        return RESULT.Unavailable
    end

    if type(key) ~= 'string' or key == '' then
        GF.Log.Warning("[场景] Change 需要非空的场景键。")
        return RESULT.NotFound
    end

    local previous = GF.SceneFlow.CurrentKey()
    local result = GF.SceneFlow.Change(key)
    local name = RESULT_NAME[result] or tostring(result)

    if result == RESULT.Started then
        GF.Log.Info("[场景] 切换 '%s' -> '%s'。", previous == '' and '(无)' or previous, key)
    elseif result == RESULT.Queued then
        GF.Log.Info("[场景] 切换请求 '%s' 已排队。", tostring(key))
    elseif result ~= RESULT.AlreadyCurrent then
        GF.Log.Warning("[场景] 切换 '%s' 失败：%s。", tostring(key), name)
    end

    return result
end

--- 取消还在运行的启动任务。Boot 的 OnExit 调用；没有任务时是空操作。
--- @param self table 模块实例
--- @param state table Boot 状态表
function SceneMachine:CancelBoot(state)
    local task = state.task
    state.task = nil

    if task ~= nil then
        task:Cancel()
    end
end

--- 场景键是否已经登记。C# 侧还有 C# 状态时也会返回 true，Lua 只负责自己登记的那部分。
--- @param self table 模块实例
--- @param key string 场景键
--- @return boolean
function SceneMachine:Contains(key)
    if self.states == nil then
        return false
    end

    return self.states[key] ~= nil
end

--- 当前状态键；没有当前状态时是空字符串。
--- @param self table 模块实例
--- @return string
function SceneMachine:CurrentKey()
    return GF.SceneFlow.CurrentKey()
end

--- 当前状态的场景是否已经加载完成。纯逻辑状态在 onEnter 之后即为 true。
--- @param self table 模块实例
--- @return boolean
function SceneMachine:IsReady()
    return GF.SceneFlow.IsReady()
end

--- 当前状态的场景加载进度，0 到 1。
--- @param self table 模块实例
--- @return number
function SceneMachine:Progress()
    return GF.SceneFlow.Progress()
end

return SceneMachine
