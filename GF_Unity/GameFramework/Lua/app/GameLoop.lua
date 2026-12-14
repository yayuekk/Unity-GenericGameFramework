-- GameFramework Lua 游戏循环驱动。
-- 位置：Assets/GameFramework/Lua/app/GameLoop.lua，模块名 app.GameLoop。
--
-- 职责：把 Unity 的每拍 Update 转给 ModuleService.Update，让模块的 OnUpdate 生命周期跑起来。
--   它不是模块，不参与注册；挂在场景常驻对象的 LuaBehaviour 上，检视面板的 Lua 模块填 app.GameLoop。
-- 所在层：Lua 业务入口，依赖 core.Behaviour 和 core.ModuleService。
-- 谁驱动：C# 的 LuaBehaviour 按 MonoBehaviour 顺序调用 Update；对象销毁时调用 OnDestroy。
-- 分配：Update 只做一次 ModuleService.Update 转发，不分配。
-- 线程：只在 Unity 主线程回调，不加锁。
--
-- 说明：没有挂这个驱动时模块的 OnInit / OnStart / OnStop / OnDispose 仍然正常，只有 OnUpdate 不会触发。
--   需要每拍逻辑的模块必须确认场景里挂了这个脚本。

local class = require 'core.Class'
local LuaBehaviour = require 'core.Behaviour'
local ModuleService = require 'core.ModuleService'

local GameLoop = class('GameLoop', LuaBehaviour)

--- 每拍把时间增量转给模块管理器。未安装模块系统时是空操作，不会报错。
--- 禁止在这里做业务逻辑，业务放进各模块的 OnUpdate。
--- @param deltaSeconds number 本拍秒数
function GameLoop:Update(deltaSeconds)
    ModuleService.Update(deltaSeconds)
end

--- 对象销毁意味着应用级驱动结束，逆序停止并释放模块。
--- OnDispose 里抛出的错误由管理器捕获，不会影响 LuaBehaviour 的销毁流程。
function GameLoop:OnDestroy()
    ModuleService.Shutdown()
    LuaBehaviour.OnDestroy(self)
end

return GameLoop
