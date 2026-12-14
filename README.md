# GameFramework 使用文档

Unity 2022.3 游戏框架。底层算法与运行时不引用第三方库，编译成 DLL，Unity 客户端和专用服务器共用同一份实现。业务逻辑放在 Lua，通过 xLua 热更。

更细的规格在仓库 `Docs/`。冲突时以 `Docs/00-架构与文档规划.md` 为准。本文只讲怎么用。

---

## 1. 分层

依赖只有一个方向：上层引用下层。下层不出现上层的类型。

| 层      | 程序集                                         | 干什么                                                       |
| ------- | ---------------------------------------------- | ------------------------------------------------------------ |
| Core    | `GameFramework.Core` / `.Net` / `.Diagnostics` | 日志、时间、计时器、状态机、池、事件、标签、缓存、异步、线程、网络帧、诊断。不知道 Unity，不知道谁在驱动主循环 |
| Runtime | `GameFramework.Runtime`                        | 把 Core 组装成可启动的框架。宿主端口、模块生命周期、每拍 `Tick`、`<模块>Service` 静态入口 |
| Unity   | `GameFramework.Unity`                          | Addressables、场景、音频、UI、协程、HTTP（`UnityWebRequest`）、GPU 采样、PlayerLoop |
| XLua    | `GameFramework.XLua` + `XLua`                  | Lua 虚拟机、绑定白名单、脚本加载、回调桥                     |
| Lua     | `Assets/GameFramework/Lua`                     | 业务。只 `require 'GF'`，不直接写 `CS.GameFramework.*`       |

服务器和 Unity 是 Runtime 的两个宿主，并列。服务器不经过 Unity，也不经过 XLua。

---

## 2. 工程与构建

```text
GameFramework/                 底层 C#，netstandard2.1，C# 9
  GameFramework.sln
  build.ps1                    构建并复制共享 DLL
  GameFramework.Core/
  GameFramework.Core.Net/
  GameFramework.Core.Diagnostics/
  GameFramework.Runtime/
  *Demo/                       net9 控制台自检，不进 Unity
GF_Home/                       Unity 工程
  Assets/GameFramework/Dll/    共享 DLL 的唯一落点
  Assets/GameFramework/Lua/    框架 Lua
  Assets/Scripts/lua/          业务 Lua（可被脚本源兜底加载）
Docs/                          规格，不是给策划看的使用说明
```

改了 Core / Runtime 之后必须重新出 DLL，Unity 不会编译那四个工程：

```powershell
cd GameFramework
.\build.ps1              # 构建并复制到 GF_Home/Assets/GameFramework/Dll
.\build.ps1 -RunDemo     # 再跑各模块控制台自检
```

进 Unity 的只有四个 DLL：`GameFramework.Core`、`Core.Net`、`Core.Diagnostics`、`Runtime`。Demo 工程不复制。

编辑器版本：Unity **2022.3.62f2**。Addressables **1.22.3**。

---

## 3. 启动：不用自己 new 框架

进入播放模式后，`UnityRuntimeBootstrap` 在 `BeforeSceneLoad` 自动装配日志、宿主端口、采样器、`GameRuntime` 和各服务模块，并把 `Tick` 插到 `Update` 最前面。退出时逆序拆除。

业务侧（场景里的 `GameManager`、Lua 的 `AppStart`）只使用已经装好的静态入口，不要再造一套主循环去驱动计时器、事件和网络。

C# 侧先看服务是否已安装：

```csharp
if (!AsyncService.IsInitialized)
{
    Log.Error("异步服务未安装");
    return;
}
```

Lua 侧入口：

```lua
local GF = require 'GF'
GF.Log.Info("进入游戏")
```

`GF` 是文件内 `local`，不要写成全局。

---

## 4. 怎么拿服务

| 问题                         | 约定                                                         |
| ---------------------------- | ------------------------------------------------------------ |
| 日志                         | 全层 `Log.Info(...)` 或 `this.Debug(...)`。Lua 用 `GF.Log`   |
| 计时器、事件、网络、池、存档 | C#：`<模块>Service`，例如 `TimeService`、`EventService`、`NetService`。Lua：`GF.<模块>` |
| 谁调用 Tick                  | 只有组合根 / PlayerLoop。业务不自己 `Tick` 这些模块          |
| 取消                         | 计时器、异步、加载、网络请求都返回可取消句柄。Lua 调 `Cancel()` 或 `Dispose()` |
| 线程                         | IO 可以离开主拍。碰到 Unity API、Lua、状态机必须回到主拍。回调都在主拍 |

热路径禁止 LINQ、闭包、`params`、装箱。业务 Lua 不受这条 C# 约束，但每帧回调里不要建大表。

---

## 5. 日志

```csharp
Log.Info("玩家 {0} 进入", playerId);
this.Debug("进入流程");                 // 通道名是当前类名
Log.Channel("Net.Kcp").Info("...");
```

```lua
GF.Log.Info("玩家 %s 进入", playerId)
local net = GF.Log.Channel("Net.Kcp")
```

默认通道不可静音。级别：Debug / Info / Warning / Error / Fatal。Unity 里进 Console；服务器宿主写控制台（文件滚动尚未做）。

---

## 6. 时间与计时器

`TimeService` 提供帧间隔、累计时间。一次性、循环回调走计时器，由 Runtime 每拍 `Tick`，不用 `System.Threading.Timer`。

```csharp
TimeService.Schedule(2.0, callback);   // 具体重载以 TimeService 为准
```

```lua
local timer = GF.Time.Schedule(2, function()
    GF.Log.Info("两秒到")
end)
timer:Cancel()
```

整分 / 整点 / 整天用 `GF.Time` 的边界事件，不要自己用循环计时器去对齐墙钟。

---

## 7. 异步

Core 的异步不是 `Task` 调度器，也不提供 `async/await`。完成回调在主拍派发。工作线程作业走 `AsyncService.RunOnWorker`，改游戏状态必须回到主拍。

```csharp
AsyncService.Delay(0.5d, probe);   // probe 实现回调接口，不要在热路径写闭包
```

Lua 可以把回调写成顺序代码：

```lua
local Task = GF.Task   -- 首次访问才 require core.Task
Task.Run(function()
    Task.Sleep(0.5)
    GF.Log.Info("半秒后，仍在主拍")
end)
```

取消后协程停在等待点。模块里用模块提供的 `Track` 登记，模块停止时一并取消。

---

## 8. 事件与标签

主题是点分标签，和标签系统共用注册表，统一 `Event.` 前缀，例如 `Event.Player.Died`。比较只比整数 `TagId`。

标签表默认在 `Assets/Resources/GameFramework/TagSettings.asset`，编辑器窗口可以增删、连带改名。启动时整表登记进 `TagService`。

```lua
local sub = GF.Event.Subscribe("Event.Player.Died", function(...)
    -- 主拍
end)
sub:Dispose()
```

订阅必须释放，否则 Lua 函数会被桥一直拿着。`UnityEventListener` 可以在 Inspector 填主题名，随 GameObject 销毁自动退订。

参数最多 15 个内联参数。不要在事件回调里再同步抛同一条会环回来的事件。

---

## 9. 对象池

引用类型进池。`List` / `Dictionary` / `HashSet` / `Queue` / `Stack` / `StringBuilder` 有内置池。值类型不进池。

Unity 预制体实例池走资源模块：池根在常驻节点 `GameFramework/PoolSystem` 下，按池名区分 Transform / RectTransform。业务不要自己 `Instantiate` 后不管回收。

---

## 10. 网络

四个通道共用一套二进制帧：TCP、KCP（自研，不引用 kcp2k）、HTTP、WebSocket。业务按协议号收发，不直接碰 Socket。

```lua
GF.Net.ConnectWebSocket(url)   -- 立即返回；握手结果走通道事件
```

约束：

- 地址必须是 `ws` 或 `wss`。文本帧会关掉通道。
- WebGL 没有 `ClientWebSocket`，连不上。
- HTTP 在 Unity 上走 `UnityWebRequest`，不走 BCL `HttpClient`。
- TCP / KCP 两端同一套 `Socket` 实现。

RPC 占用协议号 `0xFFFE`，方法路径形如 `/package.Service/Method`，支持一元和流式。原有协议号消息仍然保留。Lua 入口是 `GF.Rpc`。

收发回调在主拍。凭证用完 `Dispose`。

---

## 11. 存档

按槽位 A/B 轮换落盘，路径来自宿主（Unity 用 `persistentDataPath`）。Lua 用 `GF.Save`。加载结果看 `GF.Save` 的状态枚举：成功、不存在、损坏、过大、版本不支持等。损坏时会回退到另一份，不要在业务里自己拼文件路径。

退出前需要落盘时走框架的刷盘接口，不要在 `OnApplicationQuit` 里直接写文件。

---

## 12. 资源、场景、音频、UI

这些只在 Unity 层。C# 静态门面：`ResourceService`、`SceneService`、`SceneFlowService`、`AudioService`、`UIService`。Lua 对应 `GF.Resource`、`GF.Scene`、`GF.SceneFlow`、`GF.Audio`、`GF.UI`。

资源键是 Addressables 地址。加载返回租约，用完释放。预制体从池里取、还回池，不要 `Destroy` 池化实例。

场景流程：一个场景一个状态。进入时加载，离开时卸载。业务侧推荐 Lua 模块 `app.modules.SceneMachine`：在文件顶部的 `STATES` 里声明 `key` / `address` 和进入、加载完、失败、离开回调，再 `Change('Main')`。`address` 为空时是纯逻辑状态，场景进 Addressables 之后只改地址，切换代码不变。

音频四个声道：Music、Effect、Voice、UI。背景音乐按分组交叉淡化。3D 播放传位置或跟随目标，遮挡由框架算。

UI：`GameFramework.prefab` 上七层 Canvas（Background、Normal、Window、Popup、Tips、Guide、Top）。打开界面：

```lua
GF.UI.Open("UI_Main")
-- 或带失败回调
GF.UI.Open("UI_Main", nil, function(err)
    GF.Log.Error("打开失败 %s", err)
end)
```

`Open` 的成功回调可以省略。改过 `LuaUI` 的 C# 签名后必须菜单执行一次 **XLua / Generate Code**，否则 Lua 里新方法是 `nil`（已生成 Wrap 的类型不会反射回退）。

视图脚本里绑定组件用 `FindImage` / `BindButton` 等，第一个参数可以是 Lua 视图表或 `self.host`。子节点名不是 Addressables 地址，不要把 `Img_Test` 传给 `CreateChild`。

---

## 13. Lua 业务怎么写

### 13.1 类

```lua
local Class = require 'core.Class'

local Rotator = Class("Rotator", require 'core.Behaviour')

function Rotator:Start()
    local speed = self:Get("speed")
end

return Rotator
```

文件名 PascalCase，和类名一致。`class` 名必须和 `LuaBehaviour` 上填的脚本名一致。

### 13.2 挂到 GameObject

预制体加 `LuaBehaviour`，脚本名填类名（例如 `Rotator`）。检视面板按分类绑对象、组件或数值。Lua 里 `self:Get(key)` 读取。生命周期与 MonoBehaviour 同名。

### 13.3 模块

一个功能一个模块，不要把战斗逻辑写进 `Main.lua`。

```lua
local Module = require 'core.Module'

return Module.define {
    name = "app.modules.Bag",
    requires = { "app.modules.Player" },
    OnInit = function(self) end,
    OnStart = function(self) end,
    OnUpdate = function(self, dt) end,
    OnStop = function(self) end,
    OnDispose = function(self) end,
}
```

`Main.lua` 用清单启动：手写 `app/Registry.lua`，再加上 Addressables 里打了 `lua.module` 标签的脚本。运行期挂载：

```lua
ModuleService.AddAsync("app.modules.Bag")
ModuleService.Remove("app.modules.Bag")  -- 仍被别的模块 requires 时会拒绝
```

模块登记的订阅和计时器在停止时回收。依赖失败会被隔离，不会把整个启动打崩，但要看日志里的失败计数。

### 13.4 脚本从哪加载

顺序：Addressables（地址即模块路径，如 `core/Class`）→ `persistentDataPath/GameFramework/Lua` → 编辑器 `Assets/GameFramework/Lua` → 编辑器 `Assets/Scripts` → `streamingAssetsPath/GameFramework/Lua`。

`.lua` 由导入器变成 `TextAsset`。菜单 **GameFramework / Lua Addressables 配置** 负责分组、地址和标签。热更包应先于本地包生效。

可热更：Lua 与 Addressables 内容。不可热更：Core、Runtime、Unity、XLua 的 C#。

---

## 14. 状态机（C#）

流程类逻辑（启动 → 运行 → 关闭）用 Core 的 `StateMachine<T>`。转移由状态自己决定，没有一张全局转移表。

```csharp
var flow = new StateMachine<AppFlowContext>(context, stateCapacity: 3);
flow.Register(new BootState());
flow.ChangeState<BootState>();
// Update 里：
flow.Tick(Time.deltaTime);
flow.LateTick(Time.deltaTime);
```

退出时先 `ChangeState` 到关闭状态，再 `Dispose`，这样 `OnEnter` / `OnExit` / `OnDispose` 都能走到。不要在状态回调里释放状态机。

场景切换不要再用这套手写状态机各加载一次场景，用第 12 节的 SceneFlow。

---

## 15. 性能读数

```csharp
float budget = DiagnosticsService.GetBudgetFactor();
int loadCount = Math.Max(1, (int)(baseCount * budget));
```

```lua
local pressure = GF.Diagnostics.OverallPressure()
```

编辑器里 `GameManager` 会挂屏幕面板 `PerformanceOverlay`。首次统计要等约 1 秒采样窗口，刚进游戏读不到 P95 是正常的。

压力升高时减加载量、减特效，不要在业务里自己 `Profiler`。

---

## 16. 新增一个 C# 模块时

1. 在 `Docs/00` 登记所属程序集。
2. 写规格。原语放 Core；两边都要用、又要组合端口的放 Runtime；只有 Unity 能做的放 Unity 层。
3. 在 `GameFramework/` 下建工程并加入解决方案，不要把 Core 源码放进 `Assets`。
4. 公开入口做成 `<模块>Service`，由组合根 `Initialize` 一次。
5. `.\build.ps1`，确认 DLL 在 `Assets/GameFramework/Dll/`。
6. 若 Lua 要调用，加 `LuaXxx` 桥和 `GF.Xxx`，然后 **XLua / Generate Code**。

---

## 17. 常见问题

| 现象                                                | 原因                                                         |
| --------------------------------------------------- | ------------------------------------------------------------ |
| Lua 报 `attempt to call a nil value (field 'Open')` | C# 桥加了方法但没重新 Generate Code                          |
| `No Location found for Key=Img_Test`                | 把界面节点名当成了 Addressables 地址                         |
| WebSocket 在 WebGL 上失败                           | 不支持，需要别的传输，当前没有                               |
| 改了 Core 播放器行为不变                            | 没跑 `build.ps1`，Unity 仍在用旧 DLL                         |
| 事件或计时器退出后还回调                            | 没 `Cancel` / `Dispose`，或模块没 Track                      |
| 服务器工程引用失败                                  | Core 是 netstandard2.1，不要把 Unity 类型或 net9 API 写进 Core |

---

## 18. 文档索引

| 文件                        | 内容                           |
| --------------------------- | ------------------------------ |
| `Docs/00-架构与文档规划.md` | 约束与模块边界                 |
| `Docs/01-工程与依赖.md`     | 解决方案、构建                 |
| `Docs/02-性能与编码约定.md` | 热路径、分配                   |
| `Docs/03-Runtime.md`        | 组合根与静态门面               |
| `Docs/04-Core-*.md`         | 各 Core 模块规格               |
| `Docs/05-Net.md`            | 帧、通道、RPC                  |
| `Docs/06-Unity.md`          | 资源、场景、音频、LuaBehaviour |
| `Docs/07-XLua.md`           | 绑定、GF 门面、模块系统        |
| `Docs/09-Save.md`           | 存档                           |
| `Docs/10-UI.md`             | UI 层级与视图                  |
| `Docs/进度.md`              | 做到哪、下一步                 |
