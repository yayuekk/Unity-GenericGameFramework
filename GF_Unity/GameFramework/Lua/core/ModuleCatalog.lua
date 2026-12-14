-- GameFramework Lua 模块清单。
-- 位置：Assets/GameFramework/Lua/core/ModuleCatalog.lua，模块名 core.ModuleCatalog。
--
-- 职责：把两处来源合并成一份启动期注册列表：
--   1. app/Registry 里手写的模块路径，保证启动必需模块一定在；
--   2. Addressables 里打了 lua.module 标签的脚本地址，按约定把正斜杠换成点就是模块名。
--   这样新增 Addressables 模块只要放脚本、打标签，不必再改 app/Registry；
--   标签没打上或 Addressables 不可用时退回手写清单，启动不受影响。
-- 所在层：Lua 业务基础设施，只依赖 core 自己的约定；GF 在调用时取，避免启动期循环 require。
-- 谁驱动：Main 启动期调用一次 Collect，把结果交给 Modules:RegisterAll。
-- 分配：结果数组、去重表和地址换算得到的模块名都在启动期建一次，属于启动期长生命；
--   运行期不再调用。地址换算只在 Collect 里发生。
-- 线程：只在 Lua 主状态（Unity 主线程）调用，不加锁。

local Catalog = {}

--- 自动发现的模块标签。必须与 C# 的 LuaScriptLabels.Module 逐字一致。
Catalog.ModuleLabel = 'lua.module'

--- 把 Addressables 地址换算成模块名：正斜杠换点，大小写保持原样。
--- 地址 app/modules/Player 对应模块 app.modules.Player。
--- @param address string Addressables 地址，不得为 nil
--- @return string 模块名
function Catalog.ToModuleName(address)
    return (string.gsub(address, '/', '.'))
end

--- 合并手写清单和自动发现的模块路径。重复路径只保留第一次出现的，
--- 手写清单在前，自动发现在后；启动顺序仍由模块声明的 requires 拓扑排序决定。
--- @return table 模块路径数组，调用方持有
function Catalog.Collect()
    local list = {}
    local seen = {}

    local function append(path)
        if type(path) ~= 'string' or path == '' or seen[path] then
            return
        end

        seen[path] = true
        list[#list + 1] = path
    end

    local static = require 'app.Registry'
    if type(static) == 'table' then
        for i = 1, #static do
            append(static[i])
        end
    end

    local GF = require 'GF'
    local script = GF.Script
    if script ~= nil and script.ListModuleAddresses ~= nil then
        local addresses = script.ListModuleAddresses(Catalog.ModuleLabel)
        if type(addresses) == 'table' then
            for i = 1, #addresses do
                append(Catalog.ToModuleName(addresses[i]))
            end
        end
    end

    return list
end

return Catalog
