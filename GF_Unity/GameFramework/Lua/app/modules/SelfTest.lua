-- GameFramework Lua 启动自检模块。
-- 位置：Assets/GameFramework/Lua/app/modules/SelfTest.lua，模块名 app.modules.SelfTest。
--
-- 职责：验证 Lua 门面从启动到运行期都可用——标签登记、事件订阅与派发、1 秒计时器、0.5 秒异步、
--   诊断读取。它同时是模块系统的用法示例：事件和计时器都登记在模块上，模块停止时自动取消。
-- 所在层：Lua 业务示例，只依赖 core.Module 和 GF 门面。
-- 谁驱动：core.Modules 按 app.Registry 注册后调用 OnInit / OnStart / OnStop。
-- 分配：闭包和字符串只出现在 OnStart 这一次装配；OnUpdate 不参与，不产生每拍分配。
-- 线程：只在 Lua 主状态（Unity 主线程）使用。

local Module = require 'core.Module'
local GF = require 'GF'

return Module.define {
    name = 'selftest',

    --- 初始化：模块实例刚创建，依赖已初始化。只做字段准备，不订阅、不启动计时器。
    OnInit = function(self)
        self.event_count = 0
        GF.Log.Info("[模块] selftest 初始化。")
    end,

    --- 启动：按依赖顺序在所有模块初始化完成后调用一次。这里集中做自检。
    OnStart = function(self)
        local topic = 'GameFramework.Boot.Ping'
        local registered = GF.Tag.Register(topic)
        GF.Log.Info("自检：标签登记 %s，标签总数 %d", tostring(registered), GF.Tag.Count())

        -- 订阅和计时器都登记在模块上，selftest 停止时由 Module 基类统一取消。
        self:SubscribeGlobal(topic, function(name, text, value)
            self.event_count = self.event_count + 1
            GF.Log.Info("自检：收到事件 %s -> %s = %s", name, tostring(text), tostring(value))
        end)

        self:PublishGlobal(topic, "hello", 42)
        GF.Log.Info("自检：事件派发次数 %d", self.event_count)

        self:Timer(GF.Time.TimerType.Second, 1, function()
            GF.Log.Info("自检：1 秒计时器触发，累计拍数 %d，帧率 %.1f", GF.Time.FrameCount(), GF.Diagnostics.AverageFps())
        end)

        self:Delay(0.5, function()
            GF.Log.Info("自检：0.5 秒异步完成，当前异步数 %d", GF.Async.PendingCount())
        end)

        GF.Log.Info(
            "自检：诊断 CPU=%s GPU=%s 内存=%s，总体压力 %d，预算 %.2f",
            tostring(GF.Diagnostics.IsCpuSupported()),
            tostring(GF.Diagnostics.IsGpuSupported()),
            tostring(GF.Diagnostics.IsMemorySupported()),
            GF.Diagnostics.OverallPressure(),
            GF.Diagnostics.BudgetFactor()
        )
    end,

    --- 停止：管理器按逆序调用，之后本模块不再可被取到。事件和计时器在本钩子之后自动取消。
    OnStop = function(self)
        GF.Log.Info("[模块] selftest 停止。")
    end,

    --- 释放：最后调用一次。自检不持有其它资源，这里只留一条日志确认生命周期完整。
    OnDispose = function(self)
        GF.Log.Info("[模块] selftest 释放。")
    end,
}
