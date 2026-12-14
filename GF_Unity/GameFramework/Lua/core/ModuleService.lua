-- GameFramework Lua 模块访问门面。
-- 位置：Assets/GameFramework/Lua/core/ModuleService.lua，模块名 core.ModuleService。
--
-- 职责：给「不是模块」的代码（UI 视图 / 控制器、LuaBehaviour、调试工具）一个取模块的静态入口。
--   模块之间不要用这里，模块内部用 self:Get / self:TryGet，管理器才能校验依赖声明。
--   运行期动态模块也走这里：Add / AddPath / AddAsync 挂载，Remove 卸载。
-- 所在层：Lua 业务基础设施，只依赖 core.Modules 提供的管理器接口，不创建管理器也不持有模块实例。
-- 谁驱动：Main 启动期 Install 一次；app.GameLoop 每拍调用 Update；退出时调用 Shutdown 逆序释放模块；
--   业务代码在运行期调用 AddAsync / Remove 挂卸动态模块。
-- 分配：Get / TryGet / Update 只是一次字段读取和转发，不分配；错误提示在失败路径才拼字符串。
-- 线程：只在 Lua 主状态（Unity 主线程）使用，不加锁。

local Service = {}

--- 当前安装的管理器。只由 Install 写入，Shutdown 清空；不持有模块实例本身。
local current = nil

--- 安装管理器。同一实例重复安装是空操作；换成另一个实例前必须先 Shutdown。
--- @param manager table core.Modules 的 Modules 实例
function Service.Install(manager)
    if manager == nil or type(manager.Get) ~= "function" or type(manager.Describe) ~= "function" then
        error("ModuleService.Install 需要 core.Modules 的模块管理器。", 2)
    end

    if current ~= nil and current ~= manager then
        error("ModuleService 已经安装；先调用 ModuleService.Shutdown() 再换新的管理器。", 2)
    end

    current = manager
end

--- 是否已经安装管理器。
--- @return boolean
function Service.IsInstalled()
    return current ~= nil
end

--- 取当前管理器。未安装时抛错，用于需要管理器本身的高级场景。
--- @return table
function Service.GetManager()
    if current == nil then
        error("模块系统没有安装；先由 Main 调用 ModuleService.Install(manager)。", 2)
    end

    return current
end

--- 运行期挂载一个模块类。管理器已经启动时立即初始化并启动。
--- @param definition table Module.define 返回的模块类
--- @return boolean ok
--- @return string|nil error 失败原因
function Service.Add(definition)
    if current == nil then
        return false, "模块系统没有安装；先由 Main 调用 ModuleService.Install(manager)。"
    end

    return current:Add(definition)
end

--- 运行期挂载一个模块路径，脚本已经加载过时直接复用。
--- @param path string Lua 模块路径，例如 'app.modules.Player'
--- @return boolean ok
--- @return string|nil error 失败原因
function Service.AddPath(path)
    if current == nil then
        return false, "模块系统没有安装；先由 Main 调用 ModuleService.Install(manager)。"
    end

    return current:Load(path)
end

--- 运行期异步挂载一个模块路径，脚本没缓存时从 Addressables 取，不阻塞主拍。
--- @param path string Lua 模块路径，例如 'app.modules.Player'
--- @param onDone function|nil 成功回调，参数是模块类
--- @param onFailed function|nil 失败回调，参数是错误文本
--- @return boolean 已经开始加载返回 true
function Service.AddAsync(path, onDone, onFailed)
    if current == nil then
        if onFailed ~= nil then
            onFailed("模块系统没有安装；先由 Main 调用 ModuleService.Install(manager)。")
        end
        return false
    end

    return current:AddAsync(path, onDone, onFailed)
end

--- 运行期卸载一个模块。被其它运行中模块依赖时返回 false，不改变任何状态。
--- @param name string 模块名
--- @return boolean ok
--- @return string|nil error 失败原因
function Service.Remove(name)
    if current == nil then
        return false, "模块系统没有安装；先由 Main 调用 ModuleService.Install(manager)。"
    end

    return current:Remove(name)
end

--- 卸载并释放模块。先清引用再 Dispose，模块的 OnDispose 里再访问 ModuleService 会得到「未安装」。
--- 重复调用是空操作。
function Service.Shutdown()
    local manager = current
    current = nil

    if manager ~= nil then
        manager:Dispose()
    end
end

--- 取一个必须存在的模块。未安装或模块不可用时抛错。
--- @param name string 模块名
--- @return table
function Service.Get(name)
    if current == nil then
        error("模块系统没有安装；先由 Main 调用 ModuleService.Install(manager)。", 2)
    end

    local instance = current:Get(name)
    if instance == nil then
        error(string.format("模块 '%s' 当前不可用（%s）。", tostring(name), current:Describe(name)), 2)
    end

    return instance
end

--- 取一个模块，未安装或不可用时返回 nil。适合可选功能。
--- @param name string 模块名
--- @return table|nil
function Service.TryGet(name)
    if current == nil then
        return nil
    end

    return current:Get(name)
end

--- 模块是否可用。
--- @param name string 模块名
--- @return boolean
function Service.Has(name)
    return Service.TryGet(name) ~= nil
end

--- 每拍推进模块。由 app.GameLoop 的 LuaBehaviour 调用；未安装时是空操作。
--- @param deltaSeconds number 本拍秒数
function Service.Update(deltaSeconds)
    if current ~= nil then
        current:Update(deltaSeconds)
    end
end

--- 统计快照，转发给当前管理器。会分配表，属于诊断冷路径；未安装时返回 nil。
--- @return table|nil
function Service.Stats()
    if current == nil then
        return nil
    end

    return current:Stats()
end

return Service
