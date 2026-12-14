-- GameFramework Lua 子视图基类。
-- 位置：Assets/GameFramework/Lua/core/ui/ChildView.lua，模块名 core.ui.ChildView。
--
-- 职责：父视图内部的小界面基类，例如背包格子、列表项。不占七个层级，由父视图通过
--   UIView:CreateChild 创建，跟随父视图显示、隐藏和销毁。子视图同样有完整生命周期、事件袋、
--   组件绑定和子视图树，可以继续创建更小的子视图。
--
-- 注意：子视图永远不进入界面缓存；父视图隐藏时子视图被卸载并归还实例池，父视图重新显示时重新创建。
-- 分配：随父视图创建和销毁，实例由资源模块的实例池回收。线程：只在 Lua 主状态（Unity 主线程）使用。

local class = require 'core.Class'

local UIView = require 'core.ui.View'

local UIChildView = class('UIChildView', UIView)

--- 创建子视图表。由 C# 的 LuaUIBridge 调用，业务不直接 new。
--- @param host userdata C# UIViewBase 派生组件
function UIChildView:init(host)
    UIView.init(self, host)
end

--- 销毁自己并从父视图列表移除。父视图关闭时框架会自动调用，不需要手动清理。
function UIChildView:Destroy()
    self:Close()
end

return UIChildView
