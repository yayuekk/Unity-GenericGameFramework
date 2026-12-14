-- GameFramework Lua 行为基类。
-- 位置：Assets/GameFramework/Lua/core/Behaviour.lua，模块名 core.Behaviour。
--
-- 职责：MonoBehaviour 在 Lua 侧的对应类。C# 的 LuaBehaviour 组件在 GameObject 实例化后
--   require 本模块派生出的类，调用 Class.new(host, bindings) 创建实例，然后按 Unity 生命周期
--   推进 Awake / OnEnable / Start / Update / LateUpdate / FixedUpdate / OnDisable / OnDestroy。
--
-- 绑定数据：C# 检视面板里的 key/value 在创建实例时快照成 self.bindings。对象分类的值是 UnityEngine.Object；
--   值分类（Int / Float / Bool / String / Color / Vector2 / Vector3 / Vector4 / Quaternion / 曲线 / Rect）
--   在 Lua 侧分别是 number / boolean / string 或结构体 userdata，可以直接读字段或传给 Unity 接口。
--   self:Get(key) 读快照；self:GetAll(key) 只向 C# 查同一键上的对象引用（冷路径，会分配一张 Lua 表）。
--
-- 命名约定：生命周期钩子与 MonoBehaviour 同名，用 PascalCase；公开字段 camelCase；
--   私有字段和方法下划线开头。业务类派生本类后只覆盖需要的方法。
--
-- 分配与线程：实例表和 bindings 表在 C# 创建实例时分配一次；生命周期回调每拍执行，
--   禁止在 Update / LateUpdate / FixedUpdate 里查找组件、拼字符串或创建闭包。
--   只在 Unity 主线程（Lua 主状态）使用，库本身不加锁。

local class = require 'core.Class'

local LuaBehaviour = class('LuaBehaviour')

--- 创建实例。由 C# 的 LuaBehaviour 桥调用，业务不要自己 new。
--- @param host userdata C# 的 LuaBehaviour 组件
--- @param bindings table C# 传来的 key -> UnityEngine.Object 快照
function LuaBehaviour:init(host, bindings)
    self.host = host
    self.transform = host.transform
    self.gameObject = host.gameObject
    self.bindings = bindings or {}
end

--------------------------------------------------------------------------------------------------
-- 绑定取值
--------------------------------------------------------------------------------------------------

--- 按键取绑定值。只读创建实例时的快照，C# 侧之后改列表不会更新这里。
--- 对象分类返回 UnityEngine.Object；Int / Float 返回 number，Bool 返回 boolean，String 返回 string，
--- Color / Vector2 / Vector3 / Vector4 / Quaternion / Rect / 曲线返回 userdata。
--- @param key string 检视面板里填的键
--- @return any 绑定值；没有该键时返回 nil
function LuaBehaviour:Get(key)
    return self.bindings[key]
end

--- 键上是否有绑定值。数字、文本、布尔和结构体绑定同样返回 true。
--- @param key string 检视面板里填的键
--- @return boolean 存在且不为 nil 时返回 true
function LuaBehaviour:Has(key)
    return self.bindings[key] ~= nil
end

--- 取同一键上的全部对象引用（只含对象分类，值分类不参与）。向 C# 查询并转换成 1 开头的 Lua 表，
--- 属于冷路径，每次都会分配；每拍读取请改用 Get。
--- @param key string 检视面板里填的键
--- @return table 对象数组；没有匹配时返回空表
function LuaBehaviour:GetAll(key)
    local source = self.host:GetBindings(key)
    if source == nil then
        return {}
    end

    local result = {}
    local length = source.Length
    for i = 0, length - 1 do
        result[i + 1] = source[i]
    end

    return result
end

--------------------------------------------------------------------------------------------------
-- 生命周期钩子：由 C# 的 LuaBehaviour 推进，业务不要手动调用
--------------------------------------------------------------------------------------------------

--- 初始化钩子。实例创建后执行一次，早于 OnEnable 和 Start；绑定快照已经可用。
function LuaBehaviour:Awake()
end

--- 启用钩子。每次组件启用执行一次，和 OnDisable 成对。
function LuaBehaviour:OnEnable()
end

--- 第一次启动钩子。只执行一次，晚于 Awake 和第一次 OnEnable；适合取组件和登记事件。
function LuaBehaviour:Start()
end

--- 每拍钩子。禁止分配、查找组件和拼字符串。
--- @param deltaSeconds number 本拍秒数
function LuaBehaviour:Update(deltaSeconds)
end

--- 每拍晚更新钩子。在 Update 之后执行，禁止分配。
function LuaBehaviour:LateUpdate()
end

--- 固定步长钩子。用于物理相关更新，禁止分配。
--- @param fixedDeltaSeconds number 固定步长秒数
function LuaBehaviour:FixedUpdate(fixedDeltaSeconds)
end

--- 停用钩子。每次组件停用执行一次，和 OnEnable 成对。
function LuaBehaviour:OnDisable()
end

--- 销毁钩子。之后 Lua 实例表和绑定表会被释放，不要再访问 host、transform 或 gameObject。
function LuaBehaviour:OnDestroy()
end

return LuaBehaviour
