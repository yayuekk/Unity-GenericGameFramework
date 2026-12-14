-- GameFramework Lua 模块基类。
-- 位置：Assets/GameFramework/Lua/core/Module.lua，模块名 core.Module。
--
-- 职责：定义业务模块的统一形状。一个功能一个模块；模块文件用 Module.define 声明名字、依赖和生命周期钩子，
--   返回的类交给 core.Modules 的模块管理器注册。管理器负责实例化、依赖排序和推进生命周期，本文件只提供
--   模块基类、定义入口、按声明依赖取其它模块，以及随模块生命周期自动回收的订阅 / 计时器登记。
-- 所在层：Lua 业务基础设施，只被 Lua 引用。不注册到 C#、不创建线程、不写全局变量。
-- 谁驱动：core.Modules 的 Modules 管理器。业务代码不要直接 new 模块，也不要手动调用生命周期钩子。
-- 分配：Module.define 在注册期建一个类表；模块实例在 Start 期创建一次；订阅 / 计时器清单在模块启用时建一次，
--   Stop 时整体释放。生命周期钩子和每拍 OnUpdate 本身不分配；订阅、计时器、日志属于装配期冷路径。
-- 线程：只在 Lua 主状态（Unity 主线程）使用，不加锁。
--
-- 用法（模块文件 app/modules/Player.lua）：
--   local Module = require 'core.Module'
--
--   return Module.define {
--       name = 'player',              -- 模块名，全局唯一
--       requires = { 'save' },        -- 必填依赖，缺一个就跳过本模块
--       optional = { 'analytics' },   -- 可选依赖，不存在时 TryGet 返回 nil
--
--       OnInit = function(self)       -- 依赖已初始化；只做自己的状态准备
--       end,
--       OnStart = function(self)      -- 所有模块初始化完成后，按依赖顺序启动
--       end,
--       OnUpdate = function(self, deltaSeconds) -- 可选；由 app.GameLoop 每拍驱动
--       end,
--       OnStop = function(self)       -- 逆依赖顺序停止；之后不能再取其它模块
--       end,
--       OnDispose = function(self)    -- 最后释放；可能发生在 OnInit 失败之后，必须容忍半初始化
--       end,
--   }
--
-- 依赖规则：
--   * 模块之间只能通过 self:Get / self:TryGet / self:Has 取，且名字必须写进 requires 或 optional。
--   * 取模块不会触发加载；对方没启动成功时 Get 抛错、TryGet 返回 nil，本模块继续按自己的方式降级。
--   * 不要通过 ModuleService 从模块内部绕开依赖声明，否则管理器无法为模块排出正确顺序。

local class = require 'core.Class'

local Module = class('Module')

-- ---------------------------------------------------------------------------
-- 状态与常量
-- ---------------------------------------------------------------------------

--- 模块状态。由管理器写入实例的 _state，业务用 IsStarted / GetState 读取。
--- Registered 到 Disposed 是单向推进；Failed 和 Skipped 表示模块没有进入运行态。
Module.State = {
    Registered = 0,
    Initializing = 1,
    Initialized = 2,
    Starting = 3,
    Started = 4,
    Stopping = 5,
    Stopped = 6,
    Failed = 7,
    Skipped = 8,
    Disposed = 9,
}

--- 状态整数到日志文本的映射。只用于诊断输出，热路径直接比较整数。
Module.StateName = {
    [Module.State.Registered] = 'registered',
    [Module.State.Initializing] = 'initializing',
    [Module.State.Initialized] = 'initialized',
    [Module.State.Starting] = 'starting',
    [Module.State.Started] = 'started',
    [Module.State.Stopping] = 'stopping',
    [Module.State.Stopped] = 'stopped',
    [Module.State.Failed] = 'failed',
    [Module.State.Skipped] = 'skipped',
    [Module.State.Disposed] = 'disposed',
}

--- 生命周期钩子名。Module.define 会校验这些键必须是函数；未声明时继承基类空实现。
local HOOKS = { 'OnInit', 'OnStart', 'OnUpdate', 'OnStop', 'OnDispose' }

--- 定义表里的保留键，不复制到模块类上。name / requires / optional 是框架元数据，init / new 属于类库结构。
local RESERVED = {
    name = true,
    requires = true,
    optional = true,
    init = true,
    new = true,
}

--- 模块类名计数。每次 define 生成唯一类名，重复模块名留给管理器报错，避免类库先抛出难懂的重复类名。
local next_definition_id = 0

--- 已经向标签注册表登记过的主题。订阅和发布是冷路径，这里只避免同一个主题反复进 C#。
local registered_topics = {}

--- 把错误转成带调用栈的文本。只在失败路径使用，成功路径不分配。
--- @param err any xpcall 捕获到的错误对象
--- @return string
local function traceback(err)
    return debug.traceback(tostring(err), 2)
end

Module.Traceback = traceback

-- ---------------------------------------------------------------------------
-- 定义
-- ---------------------------------------------------------------------------

--- 校验依赖数组。只接受连续的数字下标，元素是不重复的非空字符串，且不能依赖自己。
--- @param list table|nil 定义表里的 requires 或 optional
--- @param field string 字段名，用于错误文本
--- @param module_name string 当前模块名
--- @return table 规范化后的依赖名数组，调用方持有
local function normalize_dependencies(list, field, module_name)
    local result = {}

    if list == nil then
        return result
    end

    if type(list) ~= 'table' then
        error(string.format("Module.define：模块 '%s' 的 %s 必须是数组。", module_name, field), 3)
    end

    local length = #list
    for key in next, list do
        if type(key) ~= 'number' or key < 1 or key > length or key % 1 ~= 0 then
            error(string.format("Module.define：模块 '%s' 的 %s 必须是连续数组。", module_name, field), 3)
        end
    end

    local seen = {}
    for i = 1, length do
        local dependency = list[i]
        if type(dependency) ~= 'string' or dependency == '' then
            error(string.format("Module.define：模块 '%s' 的 %s[%d] 必须是模块名字符串。", module_name, field, i), 3)
        end

        if dependency == module_name then
            error(string.format("Module.define：模块 '%s' 不能依赖自己。", module_name), 3)
        end

        if seen[dependency] then
            error(string.format("Module.define：模块 '%s' 的 %s 里重复声明了 '%s'。", module_name, field, dependency), 3)
        end

        seen[dependency] = true
        result[i] = dependency
    end

    return result
end

--- 定义一个模块类。模块文件最后返回它的返回值，管理器注册时读取类上的元数据。
--- @param spec table 定义表，必填 name，可选 requires / optional 和五个生命周期钩子
--- @return table 模块类，交给 Modules:Register 或 app.Registry 登记
function Module.define(spec)
    if type(spec) ~= 'table' then
        error("Module.define：需要一个定义表。", 2)
    end

    local name = spec.name
    if type(name) ~= 'string' or name == '' then
        error("Module.define：name 必须是非空字符串。", 2)
    end

    if name:find('^[%w_%.%-]+$') == nil then
        error(string.format("Module.define：模块名 '%s' 只能包含字母、数字、下划线、点和短横线。", name), 2)
    end

    for i = 1, #HOOKS do
        local hook = HOOKS[i]
        local value = spec[hook]
        if value ~= nil and type(value) ~= "function" then
            error(string.format("Module.define：模块 '%s' 的 %s 必须是函数。", name, hook), 2)
        end
    end

    local requires = normalize_dependencies(spec.requires, 'requires', name)
    local optional = normalize_dependencies(spec.optional, 'optional', name)

    -- 声明集合同时供实例校验访问权限和消息提示使用，建一次后不再改。
    local declared = {}
    for i = 1, #requires do
        declared[requires[i]] = true
    end

    for i = 1, #optional do
        local dependency = optional[i]
        if declared[dependency] then
            error(string.format("Module.define：模块 '%s' 的依赖 '%s' 同时出现在 requires 和 optional。", name, dependency), 2)
        end

        declared[dependency] = true
    end

    next_definition_id = next_definition_id + 1
    local module_class = class(string.format('Module(%s)#%d', name, next_definition_id), Module)

    module_class.__module_name = name
    module_class.__module_requires = requires
    module_class.__module_optional = optional
    module_class.__module_declared = declared

    -- 把生命周期钩子和自定义方法复制到类上。name / requires / optional 不复制，避免覆盖实例字段和元数据。
    for key, value in next, spec do
        if not RESERVED[key] then
            module_class[key] = value
        end
    end

    return module_class
end

--- 判断一个值是不是 Module.define 返回的模块类。
--- @param value any
--- @return boolean
function Module.is_module(value)
    if not class.is_class(value) then
        return false
    end

    if rawget(value, '__module_name') == nil then
        return false
    end

    return value:is_subclass_of(Module)
end

-- ---------------------------------------------------------------------------
-- 实例
-- ---------------------------------------------------------------------------

--- 创建模块实例。由 class 的 new 调用，业务和模块文件都不要手动调用。
--- @param manager table 所属的 Modules 管理器，实例期间一直持有
function Module:init(manager)
    local module_class = getmetatable(self)

    self.name = rawget(module_class, '__module_name')
    self._manager = manager
    self._state = Module.State.Registered
    self._declared = rawget(module_class, '__module_declared')
    self._requires = rawget(module_class, '__module_requires')
    self._optional = rawget(module_class, '__module_optional')
    self._tracked = nil
end

--- 取模块名。
--- @return string
function Module:GetName()
    return self.name
end

--- 取当前状态整数，取值见 Module.State。
--- @return integer
function Module:GetState()
    return self._state
end

--- 模块当前是否已经启动。OnStart 成功后为 true，OnStop 开始后为 false。
--- @return boolean
function Module:IsStarted()
    return self._state == Module.State.Started
end

-- ---------------------------------------------------------------------------
-- 依赖访问
-- ---------------------------------------------------------------------------

--- 校验依赖名是否在定义里声明过。没声明就取模块会绕过管理器的排序，所以这里直接报错。
--- @param name string 依赖模块名
--- @param method string 调用方方法名，用于错误文本
local function check_declared(self, name, method)
    if type(name) ~= 'string' or name == '' then
        error(string.format("Module:%s 需要模块名字符串。", method), 3)
    end

    if not self._declared[name] then
        error(string.format(
            "模块 '%s' 没有声明依赖 '%s'；请在 Module.define 的 requires 或 optional 里登记后再调用 %s。",
            self.name, name, method), 3)
    end
end

--- 取一个必填依赖。对方没有启动成功时抛错，避免在半初始化状态下继续跑。
--- @param name string 依赖模块名，必须写在 requires 或 optional 里
--- @return table 依赖模块实例
function Module:Get(name)
    check_declared(self, name, 'Get')

    local instance = self._manager:Get(name)
    if instance == nil then
        error(string.format(
            "模块 '%s' 依赖 '%s'，但它当前不可用（%s）。",
            self.name, name, self._manager:Describe(name)), 2)
    end

    return instance
end

--- 取一个依赖，不可用时返回 nil。名字仍必须提前声明；通常用于 optional。
--- @param name string 依赖模块名，必须写在 requires 或 optional 里
--- @return table|nil
function Module:TryGet(name)
    check_declared(self, name, 'TryGet')
    return self._manager:Get(name)
end

--- 依赖当前是否可用。等价于 TryGet(name) ~= nil，但读起来更直接。
--- @param name string 依赖模块名，必须写在 requires 或 optional 里
--- @return boolean
function Module:Has(name)
    check_declared(self, name, 'Has')
    return self._manager:Get(name) ~= nil
end

-- ---------------------------------------------------------------------------
-- 事件：模块内部主题自动带前缀，Stop / Dispose 时自动取消
-- ---------------------------------------------------------------------------

--- 把模块内主题拼成全名。模块 A 的 "changed" 是 "Module.A.changed"，不同模块不会撞名。
--- @param topic string 模块内主题
--- @return string
function Module:EventTopic(topic)
    return string.format('Module.%s.%s', self.name, topic)
end

--- 订阅本模块命名空间下的事件。回调收到的第一个参数仍是完整主题名。
--- 凭证登记在模块上，OnStop 和 OnDispose 时自动 Cancel，业务不需要手动反注册。
--- @param topic string 模块内主题，不能为空
--- @param handler function 主拍回调，参数为 (完整主题名, ...)
--- @return userdata|nil 取消凭证；标签登记失败时可能为 nil
function Module:Subscribe(topic, handler)
    if type(topic) ~= 'string' or topic == '' then
        error("Module:Subscribe 需要非空的模块内主题。", 2)
    end

    return self:_SubscribeFull(self:EventTopic(topic), handler)
end

--- 订阅全局主题，不自动加模块前缀，但仍登记在模块上并在 Stop 时取消。
--- 跨模块通信优先用 Subscribe + Publish；需要接框架事件（例如 Event.UI.*）时用这个。
--- @param topic string 完整主题名，不能为空
--- @param handler function 主拍回调，参数为 (主题名, ...)
--- @return userdata|nil 取消凭证
function Module:SubscribeGlobal(topic, handler)
    if type(topic) ~= "string" or topic == '' then
        error("Module:SubscribeGlobal 需要非空主题。", 2)
    end

    return self:_SubscribeFull(topic, handler)
end

--- 发布本模块命名空间下的事件。
--- @param topic string 模块内主题
--- @param ... any 事件参数
--- @return integer 接收者数量，失败时为 0
function Module:Publish(topic, ...)
    if type(topic) ~= "string" or topic == '' then
        error("Module:Publish 需要非空的模块内主题。", 2)
    end

    return self:_PublishFull(self:EventTopic(topic), ...)
end

--- 发布全局事件。主题名由调用方负责，不会自动加模块前缀。
--- @param topic string 完整主题名
--- @param ... any 事件参数
--- @return integer 接收者数量
function Module:PublishGlobal(topic, ...)
    if type(topic) ~= "string" or topic == '' then
        error("Module:PublishGlobal 需要非空主题。", 2)
    end

    return self:_PublishFull(topic, ...)
end

--- 订阅实现。主题第一次出现时向标签注册表登记，事件桥要求主题已登记。
--- @param topic string 完整主题名
--- @param handler function 主拍回调
--- @return userdata|nil
function Module:_SubscribeFull(topic, handler)
    if type(handler) ~= "function" then
        error("模块事件订阅需要函数回调。", 2)
    end

    local runtime = self._manager:_GetRuntime()
    if runtime.event == nil then
        error("模块系统没有事件服务；请检查 Modules.new 的 runtime 配置。", 2)
    end

    if not registered_topics[topic] then
        registered_topics[topic] = true
        if runtime.tag ~= nil then
            runtime.tag.Register(topic)
        end
    end

    local token = runtime.event.Subscribe(topic, handler)
    if token ~= nil then
        self:Track(token)
    end

    return token
end

--- 发布实现。
--- @param topic string 完整主题名
--- @param ... any 事件参数
--- @return integer
function Module:_PublishFull(topic, ...)
    local runtime = self._manager:_GetRuntime()
    if runtime.event == nil then
        error("模块系统没有事件服务；请检查 Modules.new 的 runtime 配置。", 2)
    end

    if not registered_topics[topic] then
        registered_topics[topic] = true
        if runtime.tag ~= nil then
            runtime.tag.Register(topic)
        end
    end

    return runtime.event.Publish(topic, ...)
end

-- ---------------------------------------------------------------------------
-- 计时器：登记在模块上，Stop / Dispose 时自动取消
-- ---------------------------------------------------------------------------

--- 延迟一次回调，登记在模块上。模块停止时未触发的回调会被取消。
--- @param seconds number 延迟秒数，不能为负
--- @param handler function 主拍回调，无参数
--- @return userdata|nil 取消凭证
function Module:Delay(seconds, handler)
    if type(seconds) ~= "number" or seconds < 0 then
        error("Module:Delay 需要非负的秒数。", 2)
    end

    if type(handler) ~= "function" then
        error("Module:Delay 需要函数回调。", 2)
    end

    local runtime = self._manager:_GetRuntime()
    if runtime.async == nil then
        error("模块系统没有异步服务；请检查 Modules.new 的 runtime 配置。", 2)
    end

    return self:Track(runtime.async.Delay(seconds, handler))
end

--- 延迟若干拍回调，登记在模块上。
--- @param frames integer 延迟拍数，必须大于 0
--- @param handler function 主拍回调，无参数
--- @return userdata|nil 取消凭证
function Module:DelayFrames(frames, handler)
    if type(frames) ~= "number" or frames <= 0 then
        error("Module:DelayFrames 需要大于 0 的拍数。", 2)
    end

    if type(handler) ~= "function" then
        error("Module:DelayFrames 需要函数回调。", 2)
    end

    local runtime = self._manager:_GetRuntime()
    if runtime.async == nil then
        error("模块系统没有异步服务；请检查 Modules.new 的 runtime 配置。", 2)
    end

    return self:Track(runtime.async.DelayFrames(frames, handler))
end

--- 固定间隔循环，登记在模块上。回调抛错会停止这个循环，与 GF.Async.Every 的行为一致。
--- @param seconds number 间隔秒数，必须大于 0
--- @param handler function 主拍回调，无参数
--- @return table|nil 带 Cancel 的循环凭证
function Module:Every(seconds, handler)
    if type(seconds) ~= "number" or seconds <= 0 then
        error("Module:Every 需要大于 0 的秒数。", 2)
    end

    if type(handler) ~= "function" then
        error("Module:Every 需要函数回调。", 2)
    end

    local runtime = self._manager:_GetRuntime()
    if runtime.every == nil then
        error("模块系统没有循环服务；请检查 Modules.new 的 runtime 配置。", 2)
    end

    return self:Track(runtime.every(seconds, handler))
end

--- 登记框架计时器（整秒 / 整分 / 整小时的 Schedule），随模块停止自动取消。
--- @param timerType integer GF.Time.TimerType 中的值（Second / Minute / Hour）
--- @param repeatCount integer 重复次数，-1 表示无限
--- @param handler function 主拍回调，无参数
--- @return userdata|nil 取消凭证
function Module:Timer(timerType, repeatCount, handler)
    if type(handler) ~= "function" then
        error("Module:Timer 需要函数回调。", 2)
    end

    local runtime = self._manager:_GetRuntime()
    if runtime.time == nil then
        error("模块系统没有时间服务；请检查 Modules.new 的 runtime 配置。", 2)
    end

    return self:Track(runtime.time.Schedule(timerType, repeatCount, handler))
end

-- ---------------------------------------------------------------------------
-- 凭证登记
-- ---------------------------------------------------------------------------

--- 登记一个带 Cancel / Dispose 的凭证，模块停止或释放时统一取消。
--- 也可以登记 GF.Async.Every 返回的带 Cancel 的 Lua 表。
--- @param handle table|userdata|nil 凭证
--- @return table|userdata|nil 原样返回，方便写成 self:Track(...) 的表达式
function Module:Track(handle)
    if handle == nil then
        return nil
    end

    local kind = type(handle)
    if kind ~= "table" and kind ~= "userdata" then
        error("Module:Track 需要带 Cancel 或 Dispose 的凭证。", 2)
    end

    local tracked = self._tracked
    if tracked == nil then
        tracked = {}
        self._tracked = tracked
    end

    tracked[#tracked + 1] = handle
    return handle
end

--- 取凭证的取消方法。C# 凭证和 GF.Async.Every 返回的 Lua 表都用 Cancel。
--- @param handle table|userdata 已登记的凭证
--- @return function|nil
local function release_method(handle)
    return handle.Cancel or handle.Dispose
end

--- 取消全部登记凭证。由管理器在 OnStop 之后和 OnDispose 之后调用，重复调用是空操作。
--- 单个取消失败不会中断其余凭证，也不会向上抛错。
function Module:_ReleaseTracked()
    local tracked = self._tracked
    if tracked == nil then
        return
    end

    self._tracked = nil

    for i = #tracked, 1, -1 do
        local handle = tracked[i]
        -- 先取方法再调用：取方法本身也可能因为凭证已经释放而抛错，不能让一处分失败中断整轮清理。
        local found, method = pcall(release_method, handle)
        if found and method ~= nil then
            pcall(method, handle)
        end
    end
end

-- ---------------------------------------------------------------------------
-- 生命周期钩子：由 Modules 管理器调用，业务不要手动调用
-- ---------------------------------------------------------------------------

--- 初始化钩子。依赖已经初始化完成，此时可以做自己的状态准备。
--- 不要在这里打开界面、切场景或等异步结果；那些放到 OnStart。
function Module:OnInit()
end

--- 启动钩子。所有存活模块都完成 OnInit 后，按依赖顺序调用一次。
--- 可以在这里取依赖、订阅事件、启动计时器。
function Module:OnStart()
end

--- 每拍钩子。只在模块 Started 时由 Modules:Update 调用，由 app.GameLoop 驱动。
--- 热路径，禁止分配、查找组件、拼字符串和创建闭包。
--- @param deltaSeconds number 本拍秒数
function Module:OnUpdate(deltaSeconds)
end

--- 停止钩子。按依赖的逆序调用；之后本模块不再可被 Get 取到。
--- 事件和计时器会在本钩子之后自动取消，需要先保存状态就在这里做。
function Module:OnStop()
end

--- 释放钩子。最后调用一次，之后模块实例不再被管理器持有。
--- OnInit 失败时也会调用，所以必须容忍半初始化状态，释放前先判空。
function Module:OnDispose()
end

return Module
