-- GameFramework Lua UI 视图基类。
-- 位置：Assets/GameFramework/Lua/core/ui/View.lua，模块名 core.ui.View。
--
-- 职责：MVC 里的 V。持有 C# 视图端口，转发组件查找、事件订阅、控件监听、子视图创建和关闭；
--   本身不保存业务数据，也不直接访问 Model。业务派生 UIView 或 UIChildView。
--
-- 命名约定（整个 UI 目录统一遵守）：
--   * 方法、生命周期钩子：PascalCase，例如 FindImage、BindButton、GetController、OnShow。
--   * 公开属性、字段：小写开头 camelCase，例如 self.host、self.transform、self.state。
--   * 私有属性、字段、方法：下划线开头，例如 self._controller。
--   * 类名：PascalCase，例如 UIView、UI_Main、UI_MainController。
--
-- 生命周期（全部由 C# 的 UIViewBase 推进，业务不要手动调用）：
--   OnStateChanged(Loading) → OnInit() → OnStateChanged(Loaded) → OnShow(fromCache)
--   → OnUpdate(deltaSeconds) 每拍 → OnHide(willCache) → OnUnload()
--   隐藏时框架自动清空事件、控件监听和子视图；重新显示时在 OnShow 里重新登记。
--
-- 分配：视图表在 C# 实例化成功后创建一次，卸载时释放；组件查找、绑定和子视图创建属于冷路径，
--   每拍 OnUpdate 里禁止查找组件、拼字符串和创建闭包。线程：只在 Lua 主状态（Unity 主线程）使用。

local class = require 'core.Class'

local GF = require 'GF'

local UIView = class('UIView')

--- 视图状态常量，与 C# 的 UIViewStatus 一一对应。
--- 用法：if self.state == UIView.State.Showing then ... end
--- 也可以直接调用 self:IsShowing() / self:GetState()。
UIView.State = {
    None = 0,
    Loading = 1,
    Loaded = 2,
    Showing = 3,
    Hidden = 4,
    Unloading = 5,
    Unloaded = 6,
    Failed = 7,
}

--- EventTrigger 事件编号，配合 self:BindPointer 使用。
--- 用法：self:BindPointer("Obj_Close", UIView.Pointer.Click, function(view) ... end)
UIView.Pointer = {
    Enter = 0,
    Exit = 1,
    Down = 2,
    Up = 3,
    Click = 4,
    Drag = 5,
    Drop = 6,
    Scroll = 7,
    UpdateSelected = 8,
    Select = 9,
    Deselect = 10,
    Move = 11,
    InitializePotentialDrag = 12,
    BeginDrag = 13,
    EndDrag = 14,
    Submit = 15,
    Cancel = 16,
}

--- 创建视图表。由 C# 的 LuaUIBridge 调用，业务不直接 new。
--- @param host userdata C# UIViewBase 派生组件
function UIView:init(host)
    self.host = host
    self.transform = GF.UI.GetTransform(host)
    self.gameObject = GF.UI.GetGameObject(host)
    self.key = GF.UI.GetKey(host)
    self.layer = GF.UI.GetLayer(host)
    self.state = UIView.State.None
    self._controller = nil
end

--------------------------------------------------------------------------------------------------
-- 生命周期钩子
--------------------------------------------------------------------------------------------------

--- 初始化钩子。实例创建后执行一次，此时组件还没绑定；适合准备本地状态和一次性 C# 引用。
--- 需要访问界面控件时写在 OnBindComponents（由生成器维护）或 OnShow 里。
function UIView:OnInit()
end

--- 组件绑定钩子。实例创建后执行一次，函数体由编辑器工具生成在 GF_UI_BIND 标记段内，不要手改。
--- 生成的写法：self.close = self:FindButton("Btn_Close")，字段名小写开头。
function UIView:OnBindComponents()
end

--- 状态变化钩子。每次 C# 状态推进都会收到，用于观察加载、显示、隐藏和卸载。
--- @param status integer UIView.State 中的值
function UIView:OnStateChanged(status)
    self.state = status
end

--- 显示钩子。每次显示都会执行，包括从缓存复活；事件和控件监听要在这里重新登记。
--- @param fromCache boolean true 表示从隐藏缓存复活，没有重新加载资源
function UIView:OnShow(fromCache)
end

--- 隐藏钩子。此时事件和子视图还没被清空，可以在这里保存状态或停止计时器。
--- @param willCache boolean true 表示隐藏后进入缓存，false 表示马上卸载
function UIView:OnHide(willCache)
end

--- 每拍钩子。只在显示中执行，禁止分配、查找组件和拼字符串。
--- @param deltaSeconds number 本拍秒数
function UIView:OnUpdate(deltaSeconds)
end

--- 卸载钩子。之后 Lua 表、事件和子视图全部释放，不要再访问界面对象。
function UIView:OnUnload()
end

--------------------------------------------------------------------------------------------------
-- 状态与身份
--------------------------------------------------------------------------------------------------

--- 当前状态整数，取值见 UIView.State。值由 OnStateChanged 缓存，查询不跨到 C#。
--- @return integer
function UIView:GetState()
    return self.state
end

--- 是否正在显示。
--- @return boolean
function UIView:IsShowing()
    return self.state == UIView.State.Showing
end

--- 是否是子视图（不占七个层级）。界面卸载后按缓存字段判断。
--- @return boolean
function UIView:IsChild()
    return self.layer == -1
end

--- 视图打开键，通常是预制体资源键。
--- @return string
function UIView:GetKey()
    return self.key
end

--- 视图层级，取值见 C# 的 UILayer；子视图为 -1。
--- @return integer
function UIView:GetLayer()
    return self.layer
end

--- 取常驻控制器表。第一次访问时向桥查询，之后复用。
--- @return table|nil
function UIView:GetController()
    if self._controller == nil then
        self._controller = GF.UI.GetController(self.host)
    end

    return self._controller
end

--- 取模型表。视图不直接持有模型，这里只是转发控制器，业务里推荐写
--- local model = self:GetController():GetModel()，避免视图绕过控制器。
--- @return table|nil
function UIView:GetModel()
    local controller = self:GetController()
    return controller == nil and nil or controller:GetModel()
end

--- 切换视图根的激活状态，只影响显示，不推进状态机。临时隐藏局部节点用 self:SetActive 更合适。
--- @param visible boolean
function UIView:SetVisible(visible)
    GF.UI.SetVisible(self.host, visible)
end

--- 设置节点激活状态。传路径时相对视图根节点查找，找不到时 C# 写 Error 并忽略；
--- 传组件或 GameObject 时直接用，不再查找。
--- @param target string|userdata 相对路径、GameObject，或任意组件（按它所在的节点切换）
--- @param active boolean 目标激活状态
function UIView:SetActive(target, active)
    if target == nil then
        return
    end

    if type(target) == "string" then
        local node = GF.UI.FindObject(self.host, target)
        if node ~= nil then
            node:SetActive(active)
        end

        return
    end

    -- GameObject 和组件都有 transform，用 transform.gameObject 统一取到节点，不区分类型。
    target.transform.gameObject:SetActive(active)
end

--------------------------------------------------------------------------------------------------
-- 事件与控件监听：全部在隐藏时自动清理，重新显示时在 OnShow 里重新绑定
--
-- 绑定函数的第一个参数既可以是路径字符串，也可以是已经取到的组件：
--   self:BindButton("Panel/Btn_Close", handler)   -- 每次绑定按路径查找一次
--   self:BindButton(self.close, handler)          -- 用 OnBindComponents 缓存的组件，不再查找
-- 推荐第二种：生成代码已经把组件绑定到 self.xxx，路径只在生成时拼一次。
--------------------------------------------------------------------------------------------------

--- 订阅全局事件。主题名必须已经在标签注册表登记，视图隐藏或卸载时自动取消。
--- @param topic string 点分主题名，例如 "Event.UI.BagChanged"
--- @param handler function 回调，第一个参数是视图表，后面是事件参数
--- @return boolean 订阅成功返回 true
function UIView:On(topic, handler)
    if type(handler) ~= "function" then
        error("UIView:On 需要函数回调", 2)
    end

    local view = self
    return GF.UI.Subscribe(self.host, topic, function(topicName, ...)
        handler(view, ...)
    end)
end

--- 给按钮绑定点击回调，隐藏时自动移除。
--- @param target string|userdata 按钮相对路径，或 FindButton / 生成代码里取到的 Button
--- @param handler function 回调，第一个参数是视图表
function UIView:BindButton(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindButton(self.host, target, handler)
end

--- 给开关绑定值变化回调，隐藏时自动移除。
--- @param target string|userdata 开关节点的相对路径，或取到的 Toggle
--- @param handler function 回调，参数是视图表和布尔值
function UIView:BindToggle(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindToggle(self.host, target, handler)
end

--- 给滑条绑定值变化回调，隐藏时自动移除。
--- @param target string|userdata 滑条节点的相对路径，或取到的 Slider
--- @param handler function 回调，参数是视图表和浮点值
function UIView:BindSlider(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindSlider(self.host, target, handler)
end

--- 给滚动视图绑定滚动回调，隐藏时自动移除。
--- @param target string|userdata 滚动视图节点的相对路径，或取到的 ScrollRect
--- @param handler function 回调，参数是视图表和归一化位置 Vector2
function UIView:BindScroll(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindScroll(self.host, target, handler)
end

--- 给 UGUI 输入框绑定文本变化回调，隐藏时自动移除。逐字触发，注意不要在回调里重建界面。
--- @param target string|userdata 输入框相对路径，或取到的 InputField
--- @param handler function 回调，参数是视图表和文本
function UIView:BindInput(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindInput(self.host, target, handler)
end

--- 给 UGUI 输入框绑定结束编辑回调，回车或失去焦点时触发一次。
--- @param target string|userdata 输入框相对路径，或取到的 InputField
--- @param handler function 回调，参数是视图表和最终文本
function UIView:BindInputEndEdit(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindInputEndEdit(self.host, target, handler)
end

--- 给 UGUI 下拉框绑定选项变化回调，隐藏时自动移除。
--- @param target string|userdata 下拉框相对路径，或取到的 Dropdown
--- @param handler function 回调，参数是视图表和选项下标
function UIView:BindDropdown(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindDropdown(self.host, target, handler)
end

--- 给 TMP 输入框绑定文本变化回调，隐藏时自动移除。项目没装 TMP 时 C# 写 Warning。
--- @param target string|userdata 输入框相对路径，或取到的 TMP_InputField
--- @param handler function 回调，参数是视图表和文本
function UIView:BindTmpInput(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindTmpInput(self.host, target, handler)
end

--- 给 TMP 下拉框绑定选项变化回调，隐藏时自动移除。项目没装 TMP 时 C# 写 Warning。
--- @param target string|userdata 下拉框相对路径，或取到的 TMP_Dropdown
--- @param handler function 回调，参数是视图表和选项下标
function UIView:BindTmpDropdown(target, handler)
    if target == nil then
        return
    end

    GF.UI.BindTmpDropdown(self.host, target, handler)
end

--- 给节点绑定指针事件，隐藏时自动移除。编号用 UIView.Pointer 常量。
--- @param target string|userdata 节点相对路径、GameObject，或任意已取到的组件（按它所在的节点挂载）
--- @param pointerType integer UIView.Pointer 中的值
--- @param handler function 无参回调，第一个参数是视图表
function UIView:BindPointer(target, pointerType, handler)
    if target == nil then
        return
    end

    GF.UI.BindPointer(self.host, target, pointerType, handler)
end

--------------------------------------------------------------------------------------------------
-- 组件查找：只在 OnBindComponents 和 OnShow 里使用，不要在 OnUpdate 里查找
--------------------------------------------------------------------------------------------------

--- 按路径取 Image。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindImage(path)
    return GF.UI.FindImage(self.host, path)
end

--- 按路径取 RawImage。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindRawImage(path)
    return GF.UI.FindRawImage(self.host, path)
end

--- 按路径取 UGUI Text。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindText(path)
    return GF.UI.FindText(self.host, path)
end

--- 按路径取 Button。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindButton(path)
    return GF.UI.FindButton(self.host, path)
end

--- 按路径取 Toggle。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindToggle(path)
    return GF.UI.FindToggle(self.host, path)
end

--- 按路径取 Slider。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindSlider(path)
    return GF.UI.FindSlider(self.host, path)
end

--- 按路径取 ScrollRect。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindScrollRect(path)
    return GF.UI.FindScrollRect(self.host, path)
end

--- 按路径取 UGUI InputField。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindInput(path)
    return GF.UI.FindInput(self.host, path)
end

--- 按路径取 UGUI Dropdown。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindDropdown(path)
    return GF.UI.FindDropdown(self.host, path)
end

--- 按路径取 CanvasGroup，做整体淡入淡出和交互开关。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindCanvasGroup(path)
    return GF.UI.FindCanvasGroup(self.host, path)
end

--- 按路径取 Animator。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindAnimator(path)
    return GF.UI.FindAnimator(self.host, path)
end

--- 按路径取 RectTransform。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindRect(path)
    return GF.UI.FindRect(self.host, path)
end

--- 按路径取子节点 GameObject。
--- @param path string 相对路径
--- @return userdata|nil
function UIView:FindObject(path)
    return GF.UI.FindObject(self.host, path)
end

--- 按路径和 C# 类型取组件，给 TMP 等 Unity 程序集未直接引用的类型使用。
--- @param path string 相对路径
--- @param componentType userdata C# System.Type，例如 typeof(CS.TMPro.TextMeshProUGUI)
--- @return userdata|nil
function UIView:FindComponent(path, componentType)
    return GF.UI.FindComponent(self.host, path, componentType)
end

--------------------------------------------------------------------------------------------------
-- 子视图与关闭
--------------------------------------------------------------------------------------------------

--- 异步创建子视图。子视图跟随父视图生命周期，父视图隐藏或卸载时自动销毁并归还实例池。
--- 子视图不接受缓存：父视图重新显示时会重新创建。
--- @param key string 子视图资源键
--- @param parent userdata|nil 挂载父节点，nil 表示当前视图根节点
--- @param onLoaded function|nil 成功回调，参数是子视图的 Lua 表或 C# 视图
--- @param onFailed function|nil 失败回调，参数是错误文本
function UIView:CreateChild(key, parent, onLoaded, onFailed)
    GF.UI.CreateChild(self.host, key, parent, onLoaded, onFailed)
end

--- 销毁一个直接子视图。参数可以是 Lua 视图表或 C# 视图。
--- @param child table|userdata 子视图
function UIView:DestroyChild(child)
    if child == nil then
        return
    end

    local target = child.host or child
    GF.UI.DestroyChild(self.host, target)
end

--- 关闭自己。根视图隐藏并进入缓存，子视图从父视图移除并归还对象池。
function UIView:Close()
    GF.UI.CloseSelf(self.host)
end

--- 关闭自己并立即卸载，不进入缓存。用于确认框、一次性弹窗等不需要复用的界面。
function UIView:CloseImmediate()
    GF.UI.CloseSelfImmediate(self.host)
end

return UIView
