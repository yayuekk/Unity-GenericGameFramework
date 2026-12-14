-- GameFramework Lua 入口。
-- GameFramework.XLua 在 Unity 运行时启动完成后执行 require 'Main'；AppStart 也会补一次 require，
-- 两次都命中 Lua 的模块缓存，入口只执行一次。
--
-- 脚本来源顺序：Addressables（地址就是模块路径），然后 persistentDataPath/GameFramework/Lua（热更），
-- 编辑器里再读 Assets/GameFramework/Lua（工程源码），最后 streamingAssetsPath/GameFramework/Lua（随包副本）。
-- 模块名里的点会换成目录分隔符，例如 require 'app.modules.Player' 对应 app/modules/Player.lua。
-- 文件名和模块名最后一段用 PascalCase，首字母大写，与类名一致；命名空间目录（core、app、sample）保持小写。
--
-- 启动流程（只做三件事，业务全部下沉到模块）：
--   1. 取出 GF 门面。
--   2. 建模块管理器并安装到 ModuleService，登记 core.ModuleCatalog 合并出的模块清单，统一 Start。
--   3. 返回 GF。之后每拍由场景里的 app.GameLoop 驱动模块 OnUpdate，业务退出由它释放模块。
--
-- 模块清单由 core.ModuleCatalog 合并两处：app/Registry 里手写的启动必需模块，以及 Addressables
-- 里打了 lua.module 标签的脚本。新增普通功能仍然不在本文件加代码：新建模块文件，写进 app/Registry，
-- 或把脚本放进 modules 目录并打标签由 Addressables 自动发现。
-- 运行期才挂载的动态模块不经过本文件，业务通过 ModuleService.AddAsync / Remove 增删。
-- 模块之间只通过 self:Get / self:TryGet 取，且名字要写进 requires 或 optional。

local GF = require 'GF'
local Modules = require 'core.Modules'
local ModuleService = require 'core.ModuleService'
local ModuleCatalog = require 'core.ModuleCatalog'

GF.Log.Info("[GameFramework] Lua 入口启动，%s", _VERSION or "unknown")

local manager = Modules.new()
ModuleService.Install(manager)

local registered, failed = manager:RegisterAll(ModuleCatalog.Collect())
GF.Log.Info("[GameFramework] 模块注册：成功 %d，失败 %d。", registered, failed)

if not manager:Start() then
    -- Start 已经按模块写过失败原因；这里只提示存在降级，不阻断其它模块。
    GF.Log.Warning("[GameFramework] 有模块没有启动成功，详见上面的日志；其余模块继续运行。")
end

return GF
