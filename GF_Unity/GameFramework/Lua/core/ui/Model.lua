-- GameFramework Lua UI 模型基类。
-- 位置：Assets/GameFramework/Lua/core/ui/Model.lua，模块名 core.ui.Model。
--
-- 职责：MVC 里的 M。常驻单例，保存界面数据和数据级事件；不持有视图，也不知道任何控件。
--   View 不能直接访问 Model：所有读写都必须经过 Controller，Controller 用 self.model 拿到这张表。
--
-- 命名约定：
--   * 方法：PascalCase，例如 GetItems、SetItems、On。
--   * 公开字段：小写开头，例如 self.state、self.items。
--   * 私有字段：下划线开头，例如 self._events、self._cache。
--
-- 数据写法建议：
--   * 字段只在 OnShutdown 或明确的 Reset 里清空，不要跟着界面隐藏清空。
--   * 数据变化后由 Controller 主动刷新 View；需要跨界面广播时用 self:On("Event.X", handler)。
--   * 禁止在 Model 里保存 Lua 视图表、C# 组件或 Transform。
--
-- 生命周期：第一次创建时 OnInit；视图状态变化由控制器转发到 _OnStatus → OnViewStatusChanged；
--   Lua 关闭时 _OnShutdown() → OnShutdown()。
-- 分配：单例在第一次打开界面时创建，属于常驻分配；数据事件订阅在关闭时统一取消。
-- 线程：只在 Lua 主状态（Unity 主线程）使用。

local class = require 'core.Class'

local GF = require 'GF'

local UIModel = class('UIModel')

--- 取模型单例。每个派生类一份，第一次调用时创建。调用写法：UI_MainModel:Instance()
--- @return table 模型实例
function UIModel:Instance()
    local cls = self
    local instance = rawget(cls, "__instance")
    if instance == nil then
        instance = cls.new()
        rawset(cls, "__instance", instance)
    end

    return instance
end

--- 创建模型实例。由 Instance 调用，业务不直接 new。
function UIModel:init()
    self.state = 0
    self._events = nil
end

--------------------------------------------------------------------------------------------------
-- 生命周期钩子
--------------------------------------------------------------------------------------------------

--- 初始化钩子。只执行一次，适合拉配置、注册数据事件和准备缓存。
function UIModel:OnInit()
end

--- 视图状态变化钩子。参数是 C# UIViewStatus 的整数值，由控制器转发。
--- @param status integer 0 None、1 Loading、2 Loaded、3 Showing、4 Hidden、5 Unloading、6 Unloaded、7 Failed
function UIModel:OnViewStatusChanged(status)
end

--- 关闭钩子。Lua 桥关闭时执行一次，之后模型表和事件引用释放。
function UIModel:OnShutdown()
end

--- 取当前视图状态整数，取值见 UIView.State。
--- @return integer
function UIModel:GetState()
    return self.state
end

--------------------------------------------------------------------------------------------------
-- 事件
--------------------------------------------------------------------------------------------------

--- 订阅数据事件，模型关闭时自动取消。数据事件跟随模型常驻，不随界面隐藏清理。
--- @param topic string 点分主题名
--- @param handler function 回调，第一个参数是模型本身
--- @return userdata|nil 取消凭证
function UIModel:On(topic, handler)
    if type(handler) ~= "function" then
        error("UIModel:On 需要函数回调", 2)
    end

    local model = self
    local token = GF.Event.Subscribe(topic, function(topicName, ...)
        handler(model, ...)
    end)

    if token ~= nil then
        if self._events == nil then
            self._events = {}
        end

        self._events[#self._events + 1] = token
    end

    return token
end

--- 取消全部数据事件订阅。模型关闭时框架自动调用，业务一般不需要手动调。
function UIModel:ClearEvents()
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

--- 状态变化基础函数。由 C# 桥调用，设置状态后交给派生类覆盖的回调。
--- @param status integer 新状态
function UIModel:_OnStatus(status)
    self.state = status
    self:OnViewStatusChanged(status)
end

--- 关闭基础函数。由 C# 桥调用，先清理事件，再交给派生类覆盖的回调。
function UIModel:_OnShutdown()
    self:ClearEvents()
    self:OnShutdown()
end

return UIModel
