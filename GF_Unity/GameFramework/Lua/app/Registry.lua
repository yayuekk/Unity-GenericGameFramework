-- GameFramework Lua 模块注册表。
-- 位置：Assets/GameFramework/Lua/app/Registry.lua，模块名 app.Registry。
--
-- 职责：按顺序列出启动期一定要登记的模块文件路径。Main 通过 core.ModuleCatalog 把这份清单
--   和 Addressables 里打了 lua.module 标签的脚本合并，再逐个 require 并登记，最后统一 Start。
--   这里的顺序只决定注册日志和同层模块的先后；真正的启动顺序由模块自己声明的 requires 拓扑排序决定。
-- 所在层：Lua 业务入口，只被 core.ModuleCatalog 读取。
-- 谁驱动：Main 启动期调用 ModuleCatalog.Collect()，内部 require 本文件。
-- 分配：数组和字符串常量在 require 时建立一次，属于启动期长生命，之后只读。
-- 线程：只在 Lua 主状态（Unity 主线程）读取，不加锁。
--
-- 新增功能模块的步骤（任选一种）：
--   1. 写进本数组：在模块目录新建 lua 文件，文件名用 PascalCase，最后 return Module.define { ... }，
--      再把 Lua 模块路径加到这里。脚本放 Addressables 还是工程目录都可以，require 会按来源链查找。
--   2. 交给自动发现：把脚本放进 modules 目录（例如 Assets/Scripts/lua/app/modules/Player.lua），
--      在 GameFramework/Lua Addressables 配置里登记一次，脚本会带 lua.module 标签，
--      启动期自动合并，不需要改本文件。
--   3. 运行期动态模块：不要写进本数组，用 ModuleService.AddAsync(path, onDone, onFailed) 挂载，
--      用 ModuleService.Remove(name) 卸载。
--
-- 删除功能模块：从数组里去掉路径即可。其它模块对它的 requires 会让管理器在启动时报告缺失依赖，
-- 并只跳过依赖它的模块，不会影响剩下的模块。

return {
    'app.modules.SelfTest',
    'app.modules.SceneMachine',
    'Assets/Scripts/lua/Module/GameModule',
}
