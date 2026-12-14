-- GameFramework Lua UI 控制器基类。
-- 位置：Assets/GameFramework/Lua/core/ui/Controller.lua，模块名 core.ui.Controller。
--
-- 职责：MVC 里的 C，也是唯一能改 Model 的地方。常驻单例，跨界面隐藏和卸载保留；
--   视图只能通过 GetController() 拿到它，再由它读写 Model。
--
-- 命名约定：
--   * 方法、钩子：PascalCase，例如 GetModel、OnViewStatusChanged、OnUpdate。
--   * 公开字段：小写开头，例如 self.view、self.host、self.model、self.state。
--   * 私有字段：下划线开头，例如 self._events。
--
-- 关系：
--   self.view  → Lua 视图表（可以调用视图方法，例如 self.view:SetVisible(false)）
--   self.host  → C# UIViewBase（Transform、GameObject、层级、IsChild 等）
--   self.model → Model 单例（数据读写都走这里，视图不直接持有）
--   self.state → 当前视图状态整数，取值见 UIView.State
--
-- 生命周期：第一次 Attach 时 OnInit；状态变化时依次收到
--   _OnStatus(status) → OnViewStatusChanged(status) → OnViewShown / OnViewHidden / OnViewUnloaded / OnViewFailed；
--   显示中每拍 OnUpdate；Lua 关闭时 _OnShutdown() → OnShutdown()。
--
-- 分配：单例在第一次打开界面时创建，属于常驻分配；事件订阅在隐藏、卸载和关闭时统一取消。
-- 线程：只在 Lua 主状态（Unity 主线程）使用，不建线程、不加锁。

local class = require 'core.Class'

local GF = require 'GF'

local UIController = class('UIController')

--- 取控制器单例。每个派生类一份，第一次调用时创建。调用写法：UI_MainController:Instance()
--- @return table 控制器实例
function UIController:Instance()
    local cls = self
    local instance = rawget(cls, "__instance")
    if instance == nil then
        instance = cls.new()
        rawset(cls, "__instance", instance)
    end

    return instance
end

--- 创建控制器实例。由 Instance 调用，业务不直接 new。
function UIController:init()
    self.view = nil
    self.host = nil
    self.model = nil
    self.state = 0
    self._events = nil
end

--------------------------------------------------------------------------------------------------
-- 生命周期钩子
--------------------------------------------------------------------------------------------------

--- 初始化钩子。第一次绑定界面时执行一次，此时 self.view、self.host、self.model 已经可用。
function UIController:OnInit()
end

--- 状态变化钩子。需要区分状态时重写这个；只关心某一种变化时可以改用下面的快捷钩子。
--- @param status integer 0 None、1 Loading、2 Loaded、3 Showing、4 Hidden、5 Unloading、6 Unloaded、7 Failed
function UIController:OnViewStatusChanged(status)
end

--- 界面开始显示时执行，对应状态 Showing。
function UIController:OnViewShown()
end

--- 界面隐藏时执行，对应状态 Hidden。控制器保留，下次显示会再次收到 OnViewShown。
function UIController:OnViewHidden()
end

--- 界面卸载时执行，对应状态 Unloaded。此后 self.view 和 self.host 为 nil，模型保留。
function UIController:OnViewUnloaded()
end

--- 界面初始化失败时执行，对应状态 Failed。
function UIController:OnViewFailed()
end

--- 每拍更新钩子，只在界面显示中执行。
--- @param deltaSeconds number 本拍秒数
function UIController:OnUpdate(deltaSeconds)
end

--- 关闭钩子。Lua 桥关闭时执行一次，之后控制器表和函数引用释放。
function UIController:OnShutdown()
end

--------------------------------------------------------------------------------------------------
-- 关系访问
--------------------------------------------------------------------------------------------------

--- 取视图表。界面卸载后返回 nil。
--- @return table|nil
function UIController:GetView()
    return self.view
end

--- 取 C# 视图。界面卸载后返回 nil。
--- @return userdata|nil
function UIController:GetHost()
    return self.host
end

--- 取模型表。视图不能直接持有模型，只能通过控制器调用这里。
--- @return table|nil
function UIController:GetModel()
    return self.model
end

--- 取当前视图状态整数，取值见 UIView.State。
--- @return integer
function UIController:GetState()
    return self.state
end

--- 界面当前是否显示中。
--- @return boolean
function UIController:IsShowing()
    return self.state == 3
end

--------------------------------------------------------------------------------------------------
-- 事件
--------------------------------------------------------------------------------------------------

--- 订阅事件，界面隐藏或控制器关闭时自动取消。控制器事件跟随界面显示周期。
--- @param topic string 点分主题名
--- @param handler function 回调，第一个参数是控制器本身
--- @return userdata|nil 取消凭证
function UIController:On(topic, handler)
    if type(handler) ~= "function" then
        error("UIController:On 需要函数回调", 2)
    end

    local controller = self
    local token = GF.Event.Subscribe(topic, function(topicName, ...)
        handler(controller, ...)
    end)

    if token ~= nil then
        if self._events == nil then
            self._events = {}
        end

        self._events[#self._events + 1] = token
    end

    return token
end

--- 取消全部控制器事件订阅。隐藏、卸载和关闭时框架自动调用，业务一般不需要手动调。
function UIController:ClearEvents()
    local events = self._events
    if events == nil then
        return
    end

    for i = 1, #events do
        events[i]:Cancel()
    end

    self._events = nil
end

--------------------------------------------------------------------------------------------------
-- C# 桥入口：只由 LuaUIBridge 调用，业务不要覆盖
--------------------------------------------------------------------------------------------------

--- 状态变化基础函数。由 C# 桥调用，先清理事件并广播快捷钩子，再交给派生类覆盖的回调。
--- @param status integer 新状态
function UIController:_OnStatus(status)
    if status == 4 or status == 6 then
        self:ClearEvents()
    end

    self.state = status
    self:OnViewStatusChanged(status)

    if status == 3 then
        self:OnViewShown()
    elseif status == 4 then
        self:OnViewHidden()
    elseif status == 6 then
        self:OnViewUnloaded()
    elseif status == 7 then
        self:OnViewFailed()
    end
end

--- 关闭基础函数。由 C# 桥调用，先清理事件，再交给派生类覆盖的回调。
function UIController:_OnShutdown()
    self:ClearEvents()
    self:OnShutdown()
    self.view = nil
    self.host = nil
    self.model = nil
end

return UIController
