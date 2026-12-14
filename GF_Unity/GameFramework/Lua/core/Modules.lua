-- GameFramework Lua 模块管理器。
-- 位置：Assets/GameFramework/Lua/core/Modules.lua，模块名 core.Modules。
--
-- 职责：把 Module.define 返回的模块类登记进来，解析 requires / optional 依赖，按拓扑顺序推进
--   初始化 -> 启动 -> 每拍 -> 停止 -> 释放。一个模块失败只影响依赖它的模块，其余模块继续启动。
--   启动期之外还提供运行期挂载：Add / AddPath / AddAsync 在管理器已启动时立即初始化并启动模块，
--   Remove 按逆序停止并释放单个模块。
-- 所在层：Lua 业务基础设施，只依赖 core.Class 和 core.Module；事件、计时器、日志通过 runtime 表注入，
--   默认在第一次需要时从 GF 门面取，测试可以传自己的 runtime。
-- 谁驱动：Main 负责创建、注册和 Start；app.GameLoop 每拍调用 Update；组合根退出时调用 Dispose；
--   动态模块由业务或 UI 通过 ModuleService 的 AddAsync / Remove 驱动。
-- 分配：注册、依赖解析和日志属于启动期冷路径；Update 只遍历已缓存的表，不分配；
--   只有模块抛错时才格式化错误文本。动态挂载属于冷路径，允许 require、读脚本和分配日志文本。
-- 线程：只在 Lua 主状态（Unity 主线程）使用，不加锁。
--
-- 用法：
--   local Modules = require 'core.Modules'
--   local ModuleCatalog = require 'core.ModuleCatalog'
--   local manager = Modules.new()
--   manager:RegisterAll(ModuleCatalog.Collect())
--   manager:Start()
--   -- 之后每拍
--   manager:Update(GF.Time.DeltaSeconds())
--   -- 运行期动态挂载
--   manager:AddAsync('app.modules.Battle', onDone, onFailed)
--
-- 失败隔离：
--   * require 失败、重复注册、缺少必填依赖：只记日志，不影响其它模块。
--   * 依赖成环：环上的模块标记 skipped，环外的模块继续。
--   * OnInit / OnStart / OnStop / OnDispose 抛错：捕获后记日志，模块标记 failed，依赖它的模块跳过。
--   * OnUpdate 抛错：只停掉这个模块的 Update，其余模块每拍照常。

local class = require 'core.Class'
local Module = require 'core.Module'

local Modules = class('Modules')

-- 没有日志服务时的空实现。测试或极简宿主没有装日志时模块系统仍能跑。
local function noop()
end

local NOOP_LOG = {
    Debug = noop,
    Info = noop,
    Warning = noop,
    Error = noop,
    Fatal = noop,
}

--- 默认 runtime。只在宿主没有显式传 runtime 时调用一次，之后缓存到 _runtime。
--- GF 是 Lua 侧唯一门面，模块系统不直接把 GF 写死在每个方法里。
--- @return table runtime 表
local function load_default_runtime()
    local GF = require 'GF'

    return {
        log = GF.Log,
        event = GF.Event,
        tag = GF.Tag,
        time = GF.Time,
        async = GF.Async,
        every = GF.Async.Every,
        resource = GF.Resource,
    }
end

-- ---------------------------------------------------------------------------
-- 创建与配置
-- ---------------------------------------------------------------------------

--- 创建管理器。一个进程通常只建一个，由 Main 持有并交给 ModuleService。
--- @param options table|nil 可选项
--- @param options.runtime table|nil 自定义 runtime；提供 log / event / tag / time / async / every 中需要的部分
function Modules:init(options)
    local opts = options or {}

    self._runtime = opts.runtime
    self._entries = {}
    self._order = {}
    self._start_order = nil
    self._update_list = nil
    self._update_count = 0
    self._created = {}
    self._phase = 'registered'
    self._started_count = 0
    self._failed_count = 0
    self._skipped_count = 0
    self._update_dirty = false
end

--- 取 runtime。没传时从 GF 门面取一次并缓存。
--- @return table
function Modules:_GetRuntime()
    local runtime = self._runtime
    if runtime == nil then
        runtime = load_default_runtime()
        self._runtime = runtime
    end

    return runtime
end

--- 取日志服务，没装时返回空实现。
--- @return table
function Modules:_Log()
    local runtime = self:_GetRuntime()
    return runtime.log or NOOP_LOG
end

-- ---------------------------------------------------------------------------
-- 注册
-- ---------------------------------------------------------------------------

--- 建一个管理器条目。启动期注册和运行期挂载共用，调用方负责把条目写进 _entries 和 _order。
--- @param definition table Module.define 返回的模块类
--- @return table entry 新条目，尚未登记到管理器
function Modules:_CreateEntry(definition)
    local requires = rawget(definition, '__module_requires')
    local required = {}
    for i = 1, #requires do
        required[requires[i]] = true
    end

    return {
        name = rawget(definition, '__module_name'),
        class = definition,
        instance = nil,
        state = Module.State.Registered,
        error = nil,
        requires = requires,
        optional = rawget(definition, '__module_optional'),
        required = required,
        deps = nil,
        visit = 0,
        update = nil,
    }
end

--- 登记一个模块类。只能在 Start 之前调用，同一模块名只能登记一次。
--- 运行期添加模块用 Modules:Add；本方法不改变已经启动的管理器。
--- @param definition table Module.define 返回的模块类
--- @return boolean 始终返回 true；失败时抛错
function Modules:Register(definition)
    if self._phase ~= 'registered' then
        error("模块只能在 Start 之前登记；运行期添加请用 Modules:Add。", 2)
    end

    if not Module.is_module(definition) then
        error("Modules:Register 需要 Module.define 返回的模块类。", 2)
    end

    local name = rawget(definition, '__module_name')
    if self._entries[name] ~= nil then
        error(string.format("模块 '%s' 重复注册。", name), 2)
    end

    local entry = self:_CreateEntry(definition)
    self._entries[name] = entry
    self._order[#self._order + 1] = entry
    return true
end

--- 添加一个模块。启动期只登记；管理器已经启动时立即校验依赖、初始化并启动，进入每拍列表。
--- 失败只返回 false 和原因，不改变其它模块；失败条目会从注册表移除，修好后可以重试。
--- @param definition table Module.define 返回的模块类
--- @return boolean ok
--- @return string|nil error 失败原因
function Modules:Add(definition)
    if self._phase ~= 'registered' and self._phase ~= 'started' then
        return false, '模块管理器已经停止或释放，不能再添加模块。'
    end

    if not Module.is_module(definition) then
        return false, 'Modules:Add 需要 Module.define 返回的模块类。'
    end

    local name = rawget(definition, '__module_name')
    if self._entries[name] ~= nil then
        return false, string.format("模块 '%s' 已经存在。", name)
    end

    local entry = self:_CreateEntry(definition)
    self._entries[name] = entry
    self._order[#self._order + 1] = entry

    if self._phase == 'registered' then
        return true
    end

    if not self:_MountEntry(entry) then
        return false, entry.error or '模块挂载失败。'
    end

    self:_CountStates()
    return true
end

--- 把路径登记为模块。require 已经在缓存里时直接复用；运行期的动态模块优先用 AddAsync，
--- 避免同步读取脚本卡住主拍。
--- @param path string Lua 模块路径，例如 'app.modules.player'
--- @return boolean ok
--- @return string|nil error 失败原因
function Modules:Load(path)
    if type(path) ~= 'string' or path == '' then
        return false, '模块路径必须是非空字符串。'
    end

    local loaded, definition = pcall(require, path)
    if not loaded then
        return false, string.format("require '%s' 失败：%s", path, tostring(definition))
    end

    local added, err = self:Add(definition)
    if not added then
        return false, err
    end

    return true
end

--- 运行期挂载一个模块，脚本还没加载时异步从 Addressables 取，不阻塞主拍。
--- 模块地址按约定等于模块路径把点换成斜杠，例如 app.modules.Player -> app/modules/Player。
--- 脚本已经在 Lua 缓存里时退化为同步加载；地址取不到时退回 require，覆盖编辑器源码和热更目录。
--- 加载成功会写入 package.loaded，后续 require 直接命中。
--- @param path string Lua 模块路径，例如 'app.modules.Player'
--- @param onDone function|nil 挂载成功回调，参数是模块类
--- @param onFailed function|nil 失败回调，参数是错误文本
--- @return boolean 已经开始加载返回 true；参数或状态不合法返回 false 且同步调用 onFailed
function Modules:AddAsync(path, onDone, onFailed)
    if type(path) ~= 'string' or path == '' then
        if onFailed ~= nil then
            onFailed('模块路径必须是非空字符串。')
        end
        return false
    end

    if self._phase ~= 'registered' and self._phase ~= 'started' then
        if onFailed ~= nil then
            onFailed('模块管理器已经停止或释放，不能再添加模块。')
        end
        return false
    end

    -- 已经 require 过的模块不重复执行脚本，直接走同步路径。
    if package.loaded[path] ~= nil then
        local ok, err = self:Load(path)
        if not ok then
            if onFailed ~= nil then
                onFailed(err)
            end
            return false
        end

        if onDone ~= nil then
            onDone(package.loaded[path])
        end
        return true
    end

    local runtime = self:_GetRuntime()
    local resource = runtime.resource
    if resource == nil then
        if onFailed ~= nil then
            onFailed('模块系统没有资源服务，无法异步加载脚本。')
        end
        return false
    end

    local address = string.gsub(path, '%.', '/')
    local manager = self

    local ok = pcall(resource.LoadTextAsync, address, function(text)
        resource.Release(address)

        if type(text) ~= 'string' or text == '' then
            if onFailed ~= nil then
                onFailed(string.format("脚本 '%s' 内容为空。", address))
            end
            return
        end

        local chunk, compileError = load(text, '@' .. path)
        if chunk == nil then
            if onFailed ~= nil then
                onFailed(string.format("脚本 '%s' 编译失败：%s", path, tostring(compileError)))
            end
            return
        end

        local executed, definition = pcall(chunk)
        if not executed then
            if onFailed ~= nil then
                onFailed(string.format("脚本 '%s' 执行失败：%s", path, tostring(definition)))
            end
            return
        end

        if not Module.is_module(definition) then
            if onFailed ~= nil then
                onFailed(string.format("脚本 '%s' 没有返回 Module.define 的模块类。", path))
            end
            return
        end

        package.loaded[path] = definition

        local added, addError = manager:Add(definition)
        if not added then
            package.loaded[path] = nil
            if onFailed ~= nil then
                onFailed(addError)
            end
            return
        end

        if onDone ~= nil then
            onDone(definition)
        end
    end, function(errorText)
        -- 地址不在 Addressables 时退回 require：脚本可能只在编辑器源码或热更目录里。
        local loaded, definition = pcall(require, path)
        if loaded and Module.is_module(definition) then
            package.loaded[path] = definition

            local added, addError = manager:Add(definition)
            if added then
                if onDone ~= nil then
                    onDone(definition)
                end
                return
            end

            package.loaded[path] = nil
            errorText = addError or errorText
        end

        if onFailed ~= nil then
            onFailed(errorText)
        end
    end)

    if not ok then
        if onFailed ~= nil then
            onFailed(string.format("加载脚本 '%s' 失败。", address))
        end
        return false
    end

    return true
end

--- 卸载一个模块。启动期只是移除登记；运行期先 OnStop 再 OnDispose，并从每拍列表移除。
--- 被其它已初始化或已启动模块 requires 的模块不能卸载；optional 依赖不阻止卸载。
--- @param name string 模块名
--- @return boolean ok
--- @return string|nil error 失败原因
function Modules:Remove(name)
    if type(name) ~= 'string' or name == '' then
        return false, '模块名必须是非空字符串。'
    end

    if self._phase ~= 'registered' and self._phase ~= 'started' then
        return false, '模块管理器已经停止或释放。'
    end

    local entry = self._entries[name]
    if entry == nil then
        return false, string.format("模块 '%s' 没有登记。", name)
    end

    if self._phase == 'started' then
        local order = self._order
        for i = 1, #order do
            local other = order[i]
            local state = other.state
            if other ~= entry and other.required[name]
                and (state == Module.State.Started or state == Module.State.Initialized) then
                return false, string.format("模块 '%s' 仍被 '%s' 依赖，不能卸载。", name, other.name)
            end
        end

        self:_UnmountEntry(entry)
    end

    self:_UnregisterEntry(entry)
    self:_CountStates()
    return true
end

--- 批量登记。数组元素可以是模块路径，也可以是已经定义好的模块类。
--- 单个失败会写 Error 日志并继续，返回本次成功和失败的数量。
--- @param list table 模块路径或模块类的数组
--- @return integer registered 成功数量
--- @return integer failed 失败数量
function Modules:RegisterAll(list)
    if type(list) ~= "table" then
        error("Modules:RegisterAll 需要数组。", 2)
    end

    local registered = 0
    local failed = 0
    local log = self:_Log()

    for i = 1, #list do
        local item = list[i]
        local ok
        local err

        if type(item) == "string" then
            ok, err = self:Load(item)
        else
            ok, err = pcall(self.Register, self, item)
            if not ok then
                err = tostring(err)
            end
        end

        if ok then
            registered = registered + 1
        else
            failed = failed + 1
            log.Error("[模块] 注册失败 %s：%s", tostring(item), err)
        end
    end

    return registered, failed
end

-- ---------------------------------------------------------------------------
-- 查询
-- ---------------------------------------------------------------------------

--- 取一个已经初始化的模块实例。未注册、跳过、失败、停止和释放后都返回 nil。
--- 模块内部请用 self:Get / self:TryGet，那里会校验依赖声明。
--- @param name string 模块名
--- @return table|nil
function Modules:Get(name)
    if type(name) ~= "string" then
        return nil
    end

    local entry = self._entries[name]
    if entry == nil then
        return nil
    end

    local state = entry.state
    if state == Module.State.Initialized or state == Module.State.Started then
        return entry.instance
    end

    return nil
end

--- 取模块状态整数，没有这个模块时返回 nil。
--- @param name string 模块名
--- @return integer|nil
function Modules:GetState(name)
    local entry = self._entries[name]
    if entry == nil then
        return nil
    end

    return entry.state
end

--- 取模块的失败原因。没有失败、没有这个模块或错误为空时返回 nil。
--- @param name string 模块名
--- @return string|nil
function Modules:GetError(name)
    local entry = self._entries[name]
    if entry == nil then
        return nil
    end

    return entry.error
end

--- 描述模块当前状态，用于错误提示和诊断。会分配字符串，属于冷路径。
--- @param name string 模块名
--- @return string
function Modules:Describe(name)
    local entry = self._entries[name]
    if entry == nil then
        return '未注册'
    end

    local state_name = Module.StateName[entry.state] or tostring(entry.state)
    if entry.error ~= nil then
        return string.format('%s：%s', state_name, entry.error)
    end

    return state_name
end

--- 已登记的模块名，按注册顺序返回。新表由调用方持有，属于冷路径。
--- @return table
function Modules:Names()
    local names = {}
    local order = self._order
    for i = 1, #order do
        names[i] = order[i].name
    end

    return names
end

--- 当前阶段：registered / starting / started / stopped / disposed。
--- @return string
function Modules:GetPhase()
    return self._phase
end

--- 统计快照，包含每个模块的状态和错误。会分配表，属于诊断冷路径，不要每拍调用。
--- @return table
function Modules:Stats()
    local order = self._order
    local modules = {}
    local started = 0
    local failed = 0
    local skipped = 0
    local stopped = 0
    local initialized = 0

    for i = 1, #order do
        local entry = order[i]
        local state = entry.state

        if state == Module.State.Started then
            started = started + 1
        elseif state == Module.State.Initialized then
            initialized = initialized + 1
        elseif state == Module.State.Failed then
            failed = failed + 1
        elseif state == Module.State.Skipped then
            skipped = skipped + 1
        elseif state == Module.State.Stopped or state == Module.State.Disposed then
            stopped = stopped + 1
        end

        modules[i] = {
            name = entry.name,
            state = state,
            state_name = Module.StateName[state],
            error = entry.error,
        }
    end

    return {
        phase = self._phase,
        total = #order,
        started = started,
        initialized = initialized,
        failed = failed,
        skipped = skipped,
        stopped = stopped,
        modules = modules,
    }
end

-- ---------------------------------------------------------------------------
-- 依赖解析
-- ---------------------------------------------------------------------------

--- 报告一个依赖环，并把当前递归栈上的模块都标记为 skipped。
--- @param entry table 环回到的模块条目
--- @param stack table 当前递归栈
function Modules:_ReportCycle(entry, stack)
    local names = {}
    for i = 1, #stack do
        names[#names + 1] = stack[i].name
    end

    names[#names + 1] = entry.name
    local message = '模块依赖出现环：' .. table.concat(names, ' -> ')

    self:_Log().Error('[模块] %s', message)

    for i = 1, #stack do
        local item = stack[i]
        item.visit = 3
        if item.state == Module.State.Registered then
            item.state = Module.State.Skipped
            item.error = message
        end
    end
end

--- 深度优先访问一个模块，依赖先入 order。返回 false 表示这个模块被跳过。
--- @param entry table 模块条目
--- @param order table 拓扑结果数组，由调用方持有
--- @param stack table 当前递归栈
--- @return boolean usable
function Modules:_Visit(entry, order, stack)
    local visit = entry.visit
    if visit == 1 then
        self:_ReportCycle(entry, stack)
        return false
    end

    if visit == 2 then
        return true
    end

    if visit ~= 0 then
        return false
    end

    entry.visit = 1
    stack[#stack + 1] = entry

    local deps = entry.deps
    local usable = true

    for i = 1, #deps do
        local dependency = deps[i]
        if not self:_Visit(dependency, order, stack) then
            if entry.required[dependency.name] then
                usable = false
            end
        end
    end

    stack[#stack] = nil

    if not usable then
        if entry.state == Module.State.Registered then
            entry.state = Module.State.Skipped
            entry.error = '必填依赖不可用。'
        end

        entry.visit = 3
        return false
    end

    entry.visit = 2
    order[#order + 1] = entry
    return true
end

--- 解析依赖并生成启动顺序。缺失的必填依赖和环只跳过相关模块，不阻断其它模块。
--- @return table 拓扑顺序数组，依赖在前
function Modules:_Resolve()
    local order = self._order
    local total = #order

    for i = 1, total do
        local entry = order[i]
        entry.visit = 0
        entry.deps = {}
    end

    for i = 1, total do
        local entry = order[i]
        local deps = entry.deps

        for j = 1, #entry.requires do
            local dependency = self._entries[entry.requires[j]]
            if dependency == nil then
                if entry.state == Module.State.Registered then
                    entry.state = Module.State.Skipped
                    entry.error = string.format("缺少必填依赖 '%s'。", entry.requires[j])
                end

                entry.visit = 3
            else
                deps[#deps + 1] = dependency
            end
        end

        for j = 1, #entry.optional do
            local dependency = self._entries[entry.optional[j]]
            if dependency ~= nil then
                deps[#deps + 1] = dependency
            end
        end
    end

    local resolved = {}
    local stack = {}

    for i = 1, total do
        local entry = order[i]
        if entry.visit ~= 3 then
            self:_Visit(entry, resolved, stack)
        end
    end

    self._start_order = resolved
    return resolved
end

--- 检查全部必填依赖是否处于指定状态。启动顺序保证依赖一定在前面处理过。
--- @param entry table 模块条目
--- @param state integer 期望的 Module.State
--- @return boolean
function Modules:_DependenciesInState(entry, state)
    local requires = entry.requires
    for i = 1, #requires do
        local dependency = self._entries[requires[i]]
        if dependency == nil or dependency.state ~= state then
            return false
        end
    end

    return true
end

--- 同步写模块实例的状态，保证管理器条目和 self:GetState() 一致。
--- @param entry table 模块条目
--- @param state integer 新状态
function Modules:_SetState(entry, state)
    entry.state = state
    if entry.instance ~= nil then
        entry.instance._state = state
    end
end

--- 从数组里移除一个条目。线性查找，只在卸载这种冷路径调用。
--- @param list table|nil 条目数组，可为 nil
--- @param entry table 要移除的条目
local function remove_entry(list, entry)
    if list == nil then
        return
    end

    for i = #list, 1, -1 do
        if list[i] == entry then
            table.remove(list, i)
            return
        end
    end
end

--- 只把条目从注册表移除，不触碰模块实例。挂载失败和卸载都走这里，
--- 同时清掉创建顺序和每拍顺序里的残留引用，Dispose 不会重复处理它。
--- @param entry table 模块条目
function Modules:_UnregisterEntry(entry)
    local name = entry.name
    if self._entries[name] == entry then
        self._entries[name] = nil
    end

    remove_entry(self._order, entry)
    remove_entry(self._created, entry)
    remove_entry(self._start_order, entry)
end

--- 把模块追加进每拍列表。只在已启动的管理器里调用。
--- @param entry table 已进入 Started 的模块条目
function Modules:_AppendUpdate(entry)
    local list = self._update_list
    if list == nil then
        return
    end

    list[#list + 1] = entry
    self._update_count = #list
end

--- 重建每拍列表，去掉已经卸载或停止的条目。每拍最多在发生过卸载时执行一次。
function Modules:_CompactUpdateList()
    local list = self._update_list
    self._update_dirty = false

    if list == nil then
        self._update_count = 0
        return
    end

    local write = 0
    for i = 1, #list do
        local entry = list[i]
        if entry.update ~= nil and entry.state == Module.State.Started then
            write = write + 1
            list[write] = entry
        end
    end

    for i = #list, write + 1, -1 do
        list[i] = nil
    end

    self._update_count = write
end

-- ---------------------------------------------------------------------------
-- 生命周期
-- ---------------------------------------------------------------------------

--- 释放一个初始化失败的实例。OnDispose 必须能容忍半初始化状态。
--- @param entry table 模块条目
function Modules:_DisposeEntry(entry)
    local instance = entry.instance
    if instance == nil then
        return
    end

    entry.instance = nil
    instance:_ReleaseTracked()

    local ok, err = xpcall(instance.OnDispose, Module.Traceback, instance)
    -- OnDispose 里如果又登记了凭证，这里再清一次，保证失败模块不把句柄带进 GC。
    instance:_ReleaseTracked()

    if not ok then
        self:_Log().Error("[模块] '%s' 初始化失败后的 OnDispose 也失败：%s", entry.name, tostring(err))
    end
end

--- 运行期挂载一个条目：校验依赖已启动，然后初始化、启动并进入每拍列表。
--- 失败时回滚条目并释放已经创建的实例，返回 false 且把原因写进 entry.error。
--- @param entry table 已登记进管理器的模块条目
--- @return boolean 挂载成功返回 true
function Modules:_MountEntry(entry)
    local requires = entry.requires
    for i = 1, #requires do
        local dependencyName = requires[i]
        local dependency = self._entries[dependencyName]
        if dependency == nil then
            entry.state = Module.State.Skipped
            entry.error = string.format("缺少必填依赖 '%s'。", dependencyName)
            self:_UnregisterEntry(entry)
            self:_Log().Error("[模块] '%s' 动态挂载失败：%s", entry.name, entry.error)
            return false
        end

        if dependency.state ~= Module.State.Started then
            entry.state = Module.State.Skipped
            entry.error = string.format("必填依赖 '%s' 尚未启动。", dependencyName)
            self:_UnregisterEntry(entry)
            self:_Log().Error("[模块] '%s' 动态挂载失败：%s", entry.name, entry.error)
            return false
        end
    end

    local created, instance = xpcall(entry.class.new, Module.Traceback, self)
    if not created then
        entry.state = Module.State.Failed
        entry.error = tostring(instance)
        self:_Log().Error("[模块] '%s' 动态挂载时实例创建失败：%s", entry.name, entry.error)
        self:_UnregisterEntry(entry)
        return false
    end

    entry.instance = instance
    self._created[#self._created + 1] = entry
    self:_SetState(entry, Module.State.Initializing)

    local initialized, initError = xpcall(instance.OnInit, Module.Traceback, instance)
    if not initialized then
        entry.state = Module.State.Failed
        entry.error = tostring(initError)
        self:_DisposeEntry(entry)
        self:_Log().Error("[模块] '%s' 动态挂载的 OnInit 失败：%s", entry.name, entry.error)
        self:_UnregisterEntry(entry)
        return false
    end

    self:_SetState(entry, Module.State.Initialized)

    local started, startError = xpcall(instance.OnStart, Module.Traceback, instance)
    if not started then
        entry.state = Module.State.Failed
        entry.error = tostring(startError)
        self:_Log().Error("[模块] '%s' 动态挂载的 OnStart 失败：%s", entry.name, entry.error)

        -- 尽力停掉 OnStart 里已经拿到的资源；失败不影响其它模块。
        xpcall(instance.OnStop, Module.Traceback, instance)
        self:_DisposeEntry(entry)
        self:_UnregisterEntry(entry)
        return false
    end

    self:_SetState(entry, Module.State.Started)
    if self._start_order ~= nil then
        -- 依赖一定已经在数组里，追加到末尾就满足「停止按启动逆序」。
        self._start_order[#self._start_order + 1] = entry
    end

    if rawget(entry.class, 'OnUpdate') ~= nil then
        entry.update = instance.OnUpdate
        self:_AppendUpdate(entry)
    end

    self:_Log().Info("[模块] '%s' 已动态挂载。", entry.name)
    return true
end

--- 运行期卸载一个条目：状态机逆序停止，回收模块登记的凭证并释放实例。
--- 已经失败或已经释放的条目只清引用，不重复调用生命周期钩子。
--- @param entry table 已登记进管理器的模块条目
function Modules:_UnmountEntry(entry)
    local instance = entry.instance
    if instance == nil then
        entry.state = Module.State.Disposed
        return
    end

    if entry.state == Module.State.Started then
        self:_SetState(entry, Module.State.Stopping)
        local ok, err = xpcall(instance.OnStop, Module.Traceback, instance)
        if not ok then
            self:_Log().Error("[模块] '%s' OnStop 失败：%s", entry.name, tostring(err))
        end
    end

    self:_SetState(entry, Module.State.Stopped)
    instance:_ReleaseTracked()

    entry.instance = nil
    local ok, err = xpcall(instance.OnDispose, Module.Traceback, instance)
    -- OnDispose 里如果又登记了凭证，这里再清一次，保证卸载后不留句柄。
    instance:_ReleaseTracked()

    if not ok then
        self:_Log().Error("[模块] '%s' OnDispose 失败：%s", entry.name, tostring(err))
    end

    self:_SetState(entry, Module.State.Disposed)

    entry.update = nil
    self._update_dirty = true
    self:_Log().Info("[模块] '%s' 已卸载。", entry.name)
end

--- 初始化一个模块：创建实例并调用 OnInit。失败只标记本模块，依赖它的模块在后续检查里跳过。
--- @param entry table 模块条目
function Modules:_InitializeEntry(entry)
    if entry.state == Module.State.Skipped then
        return
    end

    if not self:_DependenciesInState(entry, Module.State.Initialized) then
        entry.state = Module.State.Skipped
        entry.error = '必填依赖初始化失败。'
        return
    end

    local created, instance = xpcall(entry.class.new, Module.Traceback, self)
    if not created then
        entry.state = Module.State.Failed
        entry.error = tostring(instance)
        self:_Log().Error("[模块] '%s' 实例创建失败：%s", entry.name, entry.error)
        return
    end

    entry.instance = instance
    self._created[#self._created + 1] = entry
    self:_SetState(entry, Module.State.Initializing)

    local initialized, err = xpcall(instance.OnInit, Module.Traceback, instance)
    if not initialized then
        self:_SetState(entry, Module.State.Failed)
        entry.error = tostring(err)
        self:_DisposeEntry(entry)
        self:_Log().Error("[模块] '%s' OnInit 失败：%s", entry.name, entry.error)
        return
    end

    self:_SetState(entry, Module.State.Initialized)
end

--- 启动一个模块：依赖都 Started 时调用 OnStart。失败时尽力 OnStop 并取消已登记的凭证。
--- @param entry table 模块条目
function Modules:_StartEntry(entry)
    if entry.state ~= Module.State.Initialized then
        return
    end

    if not self:_DependenciesInState(entry, Module.State.Started) then
        entry.state = Module.State.Skipped
        entry.error = '必填依赖启动失败。'
        return
    end

    local instance = entry.instance
    self:_SetState(entry, Module.State.Starting)

    local started, err = xpcall(instance.OnStart, Module.Traceback, instance)
    if not started then
        self:_SetState(entry, Module.State.Failed)
        entry.error = tostring(err)
        self:_Log().Error("[模块] '%s' OnStart 失败：%s", entry.name, entry.error)

        -- 尽力停掉 OnStart 里已经拿到的资源；失败不影响其它模块。
        xpcall(instance.OnStop, Module.Traceback, instance)
        instance:_ReleaseTracked()
        return
    end

    self:_SetState(entry, Module.State.Started)
end

--- 重新统计各状态数量，只用于启动日志。
function Modules:_CountStates()
    local order = self._order
    local started = 0
    local failed = 0
    local skipped = 0

    for i = 1, #order do
        local state = order[i].state
        if state == Module.State.Started then
            started = started + 1
        elseif state == Module.State.Failed then
            failed = failed + 1
        elseif state == Module.State.Skipped then
            skipped = skipped + 1
        end
    end

    self._started_count = started
    self._failed_count = failed
    self._skipped_count = skipped
end

--- 注册完成后统一启动。重复调用是空操作；有模块失败时仍启动其余健康模块，并返回 false。
--- @return boolean 全部模块都进入 Started 时返回 true
function Modules:Start()
    if self._phase == 'started' then
        return true
    end

    if self._phase ~= 'registered' then
        self:_Log().Warning('[模块] 管理器已经停止或释放，不能再次 Start。')
        return false
    end

    self._phase = 'starting'
    local order = self:_Resolve()
    self._created = {}

    for i = 1, #order do
        self:_InitializeEntry(order[i])
    end

    for i = 1, #order do
        self:_StartEntry(order[i])
    end

    -- 只把真正覆盖了 OnUpdate 的模块放进每拍列表，基类的空实现不进入。
    local update_list = {}
    for i = 1, #order do
        local entry = order[i]
        if entry.state == Module.State.Started and rawget(entry.class, 'OnUpdate') ~= nil then
            entry.update = entry.instance.OnUpdate
            update_list[#update_list + 1] = entry
        end
    end

    self._update_list = update_list
    self._update_count = #update_list
    self._update_dirty = false
    self._phase = 'started'
    self:_CountStates()

    self:_Log().Info('[模块] 启动完成：共 %d，成功 %d，失败 %d，跳过 %d。',
        #self._order, self._started_count, self._failed_count, self._skipped_count)

    return self._failed_count == 0 and self._skipped_count == 0
end

--- 每拍推进已启动模块的 OnUpdate。单个模块抛错时只停掉它的每拍调用，其余模块继续。
--- 热路径：不创建表、不拼字符串；只有模块抛错时才写日志。
--- 发生过运行期卸载时，本拍开头先重建一次列表，之后每拍只遍历数组。
--- @param deltaSeconds number 本拍秒数
function Modules:Update(deltaSeconds)
    if self._phase ~= 'started' then
        return
    end

    if self._update_dirty then
        self:_CompactUpdateList()
    end

    local list = self._update_list
    local total = self._update_count

    for i = 1, total do
        local entry = list[i]
        if entry.state == Module.State.Started and entry.instance ~= nil then
            local update = entry.update
            if update ~= nil then
                local ok, err = xpcall(update, Module.Traceback, entry.instance, deltaSeconds)
                if not ok then
                    entry.update = nil
                    self._update_dirty = true
                    self:_Log().Error("[模块] '%s' OnUpdate 失败，后续不再调用：%s", entry.name, tostring(err))
                end
            end
        end
    end
end

--- 按启动顺序的逆序停止模块。先调 OnStop，再取消模块登记的事件和计时器。
--- 已经失败或跳过的模块不进入 OnStop。重复调用是空操作。
function Modules:Stop()
    if self._phase ~= 'started' then
        return
    end

    local order = self._start_order
    if order ~= nil then
        for i = #order, 1, -1 do
            local entry = order[i]
            local instance = entry.instance
            if instance ~= nil then
                local state = entry.state
                if state == Module.State.Started then
                    self:_SetState(entry, Module.State.Stopping)
                    local ok, err = xpcall(instance.OnStop, Module.Traceback, instance)
                    if not ok then
                        self:_Log().Error("[模块] '%s' OnStop 失败：%s", entry.name, tostring(err))
                    end
                end

                if entry.state == Module.State.Stopping or state == Module.State.Initialized then
                    self:_SetState(entry, Module.State.Stopped)
                end

                instance:_ReleaseTracked()
            end
        end
    end

    self._phase = 'stopped'
end

--- 停止并释放全部模块实例。按创建顺序的逆序调用 OnDispose，之后管理器不能再 Start。
--- 单个模块的 OnStop / OnDispose 抛错不会中断其余模块的释放。
function Modules:Dispose()
    if self._phase == 'disposed' then
        return
    end

    self:Stop()

    local created = self._created
    if created ~= nil then
        for i = #created, 1, -1 do
            local entry = created[i]
            local instance = entry.instance
            if instance ~= nil then
                entry.instance = nil
                instance:_ReleaseTracked()

                local ok, err = xpcall(instance.OnDispose, Module.Traceback, instance)
                instance:_ReleaseTracked()

                if not ok then
                    self:_Log().Error("[模块] '%s' OnDispose 失败：%s", entry.name, tostring(err))
                end

                self:_SetState(entry, Module.State.Disposed)
            end
        end
    end

    self._created = nil
    self._start_order = nil
    self._update_list = nil
    self._update_count = 0
    self._update_dirty = false
    self._phase = 'disposed'
end

return Modules
