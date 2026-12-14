-- GameFramework Lua UI 基础库入口。
-- 位置：Assets/GameFramework/Lua/core/ui/Init.lua，模块名 core.ui。
--
-- 职责：把四个 UI 基类和状态常量集中导出，业务可以写
--   local ui = require 'core.ui'
--   local MyView = class('MyView', ui.View)
-- 也可以直接 require 具体模块。本文件不创建实例、不订阅事件。
-- 线程：只在 Lua 主状态（Unity 主线程）使用。

local UIView = require 'core.ui.View'
local UIChildView = require 'core.ui.ChildView'
local UIController = require 'core.ui.Controller'
local UIModel = require 'core.ui.Model'

return {
    View = UIView,
    ChildView = UIChildView,
    Controller = UIController,
    Model = UIModel,
    State = UIView.State,
}
