-- GameFramework Lua 异步任务（协程）包装。
-- 位置：Assets/GameFramework/Lua/core/Task.lua，模块名 core.Task。
--
-- 职责：把 GF 的回调式异步（GF.Async.Delay / DelayFrames / NextFrame，以及任何
--   「注册完成回调、返回取消凭证」的接口）写成顺序代码。任务体在一个 Lua 协程里运行，
--   调 Task.Await 时挂起，完成回调在主拍恢复协程；取消后不再恢复。
-- 所在层：Lua 业务基础设施，只被 Lua 引用。不建线程，不建 C# 对象，不写全局变量。
-- 谁驱动：C# 的 AsyncSystem 每拍派发完成回调，回调进入本模块恢复协程；业务只调用 Run / Await。
-- 分配：任务表、取消回调、每次 await 的完成闭包和结果表都在创建任务的冷路径分配；
--   恢复路径只做一次协程 resume，不新建表、不拼字符串。热路径每拍不要反复建任务。
-- 线程：只在 Lua 主状态（Unity 主线程）使用，不加锁；所有恢复都发生在主拍。
--
-- 用法（顺序逻辑）：
--   local Task = require 'core.Task'
--   local GF = require 'GF'
--
--   local handle = Task.Run(function()
--       Task.Sleep(1.0)
--       local prefab = Task.Await(function(done)
--           GF.Resource.LoadPrefabAsync('UI/Main', done)
--       end)
--       GF.Log.Info("一秒后拿到 %s", tostring(prefab))
--   end)
--
--   handle:Cancel()   -- 取消后任务体停在当前 await，不再继续
--
-- 规则：
--   * Task.Await 只能在 Task.Run 的任务体里调用，在任务体外调用直接抛错。
--   * 完成回调可以同步触发（注册函数返回前就调用），此时不走 resume，直接返回回调参数。
--   * 注册函数返回的凭证会被取消时释放；返回 nil 表示这次等待不可取消（例如资源加载）。
--   * 取消只停止当前等待，不会回滚任务体已经执行的部分，也不会级联取消任务体里新起的任务。
--   * 模块里用 self:Track(Task.Run(...)) 登记，模块停止时自动取消；界面关闭时由视图自己取消。

local GF = require 'GF'

local Task = {}

local unpack = table.unpack

--- 取消哨兵。取消后如果任务体还能继续执行，用它中止并让 Run 的恢复包装忽略。
local Cancelled = {}

--- 正在执行的任务：协程 -> 运行状态。协程结束或取消时删除，避免长期持有。
--- @type table<thread, table>
local runners = {}

--- 任务的运行状态。
--- @class TaskRunner
--- @field thread thread 任务体所在的协程
--- @field cancelled boolean 是否已经取消
--- @field wait table|userdata|nil 当前等待凭证，没有等待时为 nil

--- 解除协程到运行状态的映射。重复调用是空操作。
--- @param runner TaskRunner 运行状态
local function detach(runner)
    local thread = runner.thread
    if thread ~= nil then
        runners[thread] = nil
    end
end

--- 释放一个取消凭证。支持 C# userdata 和 GF.Async.Every 返回的 Lua 表，单个失败只写 Warning。
--- @param handle table|userdata|nil 凭证
local function release(handle)
    if handle == nil then
        return
    end

    local method = handle.Cancel or handle.Dispose
    if method == nil then
        return
    end

    local ok, err = pcall(method, handle)
    if not ok then
        GF.Log.Warning("Task 取消凭证失败：%s", tostring(err))
    end
end

--- 结束运行状态：解除映射、释放协程和等待引用。协程已结束时调用是空操作。
--- @param runner TaskRunner 运行状态
local function finish(runner)
    detach(runner)
    runner.thread = nil
    runner.wait = nil
end

--- 恢复任务协程一次，并处理结束与异常。异常写 Error 日志，不向回调调用方抛出。
--- @param runner TaskRunner 运行状态
--- @param ... any 传给协程的值
local function resume(runner, ...)
    local thread = runner.thread
    if thread == nil or coroutine.status(thread) == "dead" then
        return
    end

    local ok, err = coroutine.resume(thread, ...)

    if not ok then
        finish(runner)
        if err ~= Cancelled then
            GF.Log.Error("Task 任务体异常：%s", tostring(err))
        end
        return
    end

    if coroutine.status(thread) == "dead" then
        finish(runner)
    end
end

--- 取消任务：取消当前等待凭证、释放协程并停止恢复。重复调用是空操作。
--- @param runner TaskRunner 运行状态
local function cancel(runner)
    if runner.cancelled then
        return
    end

    runner.cancelled = true

    local wait = runner.wait
    finish(runner)
    release(wait)
end

--- 启动一个任务体。任务体内部用 Task.Await / Task.Sleep 表达顺序等待。
--- @param body function 任务体，无参数。内部抛错会写 Error 日志并结束任务。
--- @return table 凭证表，字段 Cancel 取消任务，字段 IsDone 查询是否已经结束
function Task.Run(body)
    if type(body) ~= "function" then
        error("Task.Run 需要一个函数任务体。", 2)
    end

    local runner = {
        thread = coroutine.create(body),
        cancelled = false,
        wait = nil,
    }

    runners[runner.thread] = runner
    resume(runner)

    return {
        Cancel = function()
            cancel(runner)
        end,
        IsDone = function()
            return runner.thread == nil or coroutine.status(runner.thread) == "dead"
        end,
    }
end

--- 在任务体里等待一次回调式异步。
--- @param register function 注册函数，签名 register(done)；done 可以在返回前同步调用。
---   register 的返回值会作为等待凭证保存，取消时调用它的 Cancel 或 Dispose。
--- @return ... any done 收到的参数；任务已被取消时不会返回
function Task.Await(register)
    if type(register) ~= "function" then
        error("Task.Await 需要一个注册函数，签名 register(done)。", 2)
    end

    local thread = coroutine.running()
    local runner = thread ~= nil and runners[thread] or nil
    if runner == nil then
        error("Task.Await 只能在 Task.Run 的任务体里调用。", 2)
    end
    if runner.cancelled then
        error(Cancelled, 0)
    end

    local completed = false
    local handle = nil
    local sync = nil

    local function done(...)
        if completed then
            return
        end

        completed = true
        runner.wait = nil

        if runner.cancelled or coroutine.status(thread) == "dead" then
            return
        end

        if coroutine.status(thread) == "suspended" then
            resume(runner, ...)
        else
            -- 同步完成：注册函数还没返回，协程仍在运行，不能 resume；先接住参数由 Await 返回。
            sync = { n = select("#", ...), ... }
        end
    end

    handle = register(done)

    if completed then
        local result = sync
        sync = nil
        if result == nil then
            return
        end
        return unpack(result, 1, result.n)
    end

    runner.wait = handle
    return coroutine.yield()
end

--- 等待若干秒。到点后在主拍恢复任务体。
--- @param seconds number 延迟秒数，必须是非负数
--- @return boolean|... 正常等待不返回值；异步槽位已满时返回 false，任务不会挂起
function Task.Sleep(seconds)
    if type(seconds) ~= "number" or seconds < 0 then
        error("Task.Sleep 需要非负秒数。", 2)
    end

    return Task.Await(function(done)
        local call = GF.Async.Delay(seconds, done)
        if call == nil then
            GF.Log.Warning("Task.Sleep 没有可用的异步槽位，跳过等待。")
            done(false)
        end
        return call
    end)
end

--- 等待若干拍。到点后在主拍恢复任务体。
--- @param frames integer 等待拍数，必须大于 0
--- @return boolean|... 正常等待不返回值；异步槽位已满时返回 false，任务不会挂起
function Task.SleepFrames(frames)
    if type(frames) ~= "number" or frames <= 0 then
        error("Task.SleepFrames 需要大于 0 的拍数。", 2)
    end

    return Task.Await(function(done)
        local call = GF.Async.DelayFrames(frames, done)
        if call == nil then
            GF.Log.Warning("Task.SleepFrames 没有可用的异步槽位，跳过等待。")
            done(false)
        end
        return call
    end)
end

--- 等待到下一拍。在下一拍的主拍恢复任务体。
--- @return boolean|... 正常等待不返回值；异步槽位已满时返回 false，任务不会挂起
function Task.NextFrame()
    return Task.Await(function(done)
        local call = GF.Async.NextFrame(done)
        if call == nil then
            GF.Log.Warning("Task.NextFrame 没有可用的异步槽位，跳过等待。")
            done(false)
        end
        return call
    end)
end

--- 等待一组回调式异步全部完成。任意一个完成回调重复触发只算一次。
--- @param registers function[] 注册函数数组，每项签名 register(done)
--- @return ... 全部完成时不返回值；任务被取消时不会返回
function Task.All(registers)
    if type(registers) ~= "table" then
        error("Task.All 需要一个注册函数数组。", 2)
    end

    local count = #registers
    if count == 0 then
        return
    end

    return Task.Await(function(done)
        local finished = {}
        local remaining = count

        for i = 1, count do
            local register = registers[i]
            if type(register) ~= "function" then
                error(string.format("Task.All 第 %d 项不是函数。", i), 0)
            end

            local index = i
            register(function()
                if finished[index] then
                    return
                end

                finished[index] = true
                remaining = remaining - 1
                if remaining == 0 then
                    done()
                end
            end)
        end
    end)
end

return Task
