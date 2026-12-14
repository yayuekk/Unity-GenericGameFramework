-- GameFramework Lua 面向对象基础库。
-- 位置：Assets/GameFramework/Lua/core/Class.lua，模块名 core.Class。
-- 纯 Lua 5.3 实现，只依赖标准库；不引用 C#、不创建线程、不读文件、不创建全局变量。
--
-- 职责：
--   * 用元表链提供单继承：实例读成员时沿「实例 -> 类 -> 父类 -> ... -> Object」查找，
--     子类定义同名方法即覆盖父类方法，调用时动态决定走哪一份实现，这就是多态。
--   * 类本身是普通 Lua 表，可以放静态字段和静态方法；`Dog.new(...)` 与 `Dog(...)` 都能创建实例。
--   * 用 init 作为构造钩子；new 调用它，忽略返回值。
--   * 提供实例和类的自省：get_class / get_name / get_base / is_instance_of / is_subclass_of。
--   * 提供 `class.private()`，让模块用弱键表持有实例私有状态，外部拿不到字段名。
--
-- 分配：
--   * 类定义、父类元方法复制、注册表和类元表属于启动期冷路径，一个类只做一次。
--   * 实例创建分配一张实例表（以及 init 里自己创建的对象），这是业务自己的选择。
--   * 方法调用、继承查找、is_instance_of / is_subclass_of 不分配；不要在这些路径上拼字符串。
--
-- 线程：只在 Lua 状态所属的线程（主拍）使用，库本身不加锁。
--
-- 用法：
--   local class = require 'core.Class'
--
--   local Animal = class("Animal")
--   function Animal:init(name) self.name = name end
--   function Animal:speak() return self.name .. " 叫了一声" end
--
--   local Dog = class("Dog", Animal)
--   function Dog:init(name, breed)
--       Animal.init(self, name)               -- 显式调用父类实现
--       self.breed = breed
--   end
--   function Dog:speak() return Animal.speak(self) .. "（汪）" end
--
--   local dog = Dog.new("Rex", "柴犬")        -- 等价于 Dog("Rex", "柴犬")
--   print(dog:speak())                        -- 多态：走 Dog:speak
--   print(dog:is_instance_of(Animal))         -- true
--
-- 约定：
--   * 所有类默认继承内部根类 Object；Object 也登记在注册表里，可以用 "Object" 查找。
--   * 以下键由库保留，不能放进成员表或混入：__index、__name、__base、__is_class、__id、new。
--   * 以 __ 开头的其它键会被当作实例元方法，在定义子类时从父类复制一份。所以给父类补
--     __tostring / __eq 等元方法要在定义子类之前完成，之后补的不会同步到已有子类。
--   * Lua 没有访问修饰符。封装靠「只暴露公开面」：私有函数和状态放在模块 local 里，
--     或用闭包持有；`_` 前缀只是团队约定，运行期不阻止访问。

local Class = {}

-- 类名 -> 类表。只用于按名字查找和重复定义检查；类本身是长生命，不需要弱引用。
local registry = {}

-- 实例编号。只给默认 __tostring 用，从 1 开始递增。
local next_instance_id = 0

-- 库保留键。成员表和 class.include 都不能覆盖，否则实例查找链会被破坏。
local STRUCTURAL_KEYS = {
    __index = true,
    __name = true,
    __base = true,
    __is_class = true,
    __id = true,
    new = true,
}

--- 判断一个值是不是由本库定义的类。
--- @param value any
--- @return boolean
local function is_class(value)
    return type(value) == "table" and rawget(value, "__is_class") == true
end

--- 把类或类名字符串解析成类表。参数非法时抛错，方便定位调用方。
--- @param value any 类表或已登记的类名
--- @param argument_name string|nil 出错时代入的参数名
--- @return table
local function resolve_class(value, argument_name)
    if is_class(value) then
        return value
    end

    if type(value) == "string" then
        local found = registry[value]
        if found ~= nil then
            return found
        end

        error(string.format("%s：没有名为 '%s' 的类", argument_name or "class", value), 3)
    end

    error(string.format("%s：需要类表或类名字符串，实际是 %s", argument_name or "class", type(value)), 3)
end

--- 创建实例并调用 init。由每个类的 new 和类元表的 __call 共用。
--- @param cls table 已经定义好的类
--- @param ... any 传给 init 的参数
--- @return table 新实例
local function create_instance(cls, ...)
    next_instance_id = next_instance_id + 1

    local instance = setmetatable({ __id = next_instance_id }, cls)
    local init = instance.init

    if init ~= nil then
        if type(init) ~= "function" then
            error(string.format("class：类 '%s' 的 init 不是函数", rawget(cls, "__name") or "?"), 2)
        end

        init(instance, ...)
    end

    return instance
end

--- 把父类的实例元方法复制到新类。
--- Lua 查元方法时只看实例元表本身的原始字段，不会沿类继承链走；所以每个新类都要复制一份。
--- @param target table 新类
--- @param base table 父类
local function inherit_metamethods(target, base)
    -- 用 next 直接遍历原始字段，避免父类自定义 __pairs 时漏掉元方法。
    for key, value in next, base do
        if type(key) == "string" and key:sub(1, 2) == "__" and not STRUCTURAL_KEYS[key] then
            target[key] = value
        end
    end
end

-- ---------------------------------------------------------------------------
-- 根类 Object
-- ---------------------------------------------------------------------------
-- 所有类的默认父类。实例从这里得到自省方法和默认的 tostring。
-- Object 自身也是类表，但不对外给业务直接实例化。

local Object = {}

Object.__index = Object
Object.__is_class = true
Object.__name = "Object"

--- 取值的类。实例返回自己的类，类表返回自身。
--- @param self table 实例或类
--- @return table|nil
function Object:get_class()
    if rawget(self, "__is_class") == true then
        return self
    end

    return getmetatable(self)
end

--- 取类名。实例返回自己的类名，类表返回自己的名字。
--- @param self table 实例或类
--- @return string|nil
function Object:get_name()
    local cls = self

    if rawget(self, "__is_class") ~= true then
        cls = getmetatable(self)
    end

    if type(cls) == "table" then
        return rawget(cls, "__name")
    end

    return nil
end

--- 取父类。实例返回自己类的父类，类表返回自己的父类。
--- @param self table 实例或类
--- @return table|nil
function Object:get_base()
    local cls = self

    if rawget(self, "__is_class") ~= true then
        cls = getmetatable(self)
    end

    if type(cls) == "table" then
        return rawget(cls, "__base")
    end

    return nil
end

--- 判断实例是否属于某个类或它的后代。target 可以传类表或已登记的类名。
--- @param self table 实例
--- @param target table|string 目标类
--- @return boolean
function Object:is_instance_of(target)
    local wanted = resolve_class(target, "is_instance_of")
    local cls = getmetatable(self)

    while type(cls) == "table" do
        if cls == wanted then
            return true
        end

        cls = rawget(cls, "__base")
    end

    return false
end

--- 判断是不是某个类的严格子类（不包含自身）。实例也可以调用，会先取它的类。
--- @param self table 实例或类
--- @param target table|string 目标类
--- @return boolean
function Object:is_subclass_of(target)
    local wanted = resolve_class(target, "is_subclass_of")
    local cls = self

    if rawget(self, "__is_class") ~= true then
        cls = getmetatable(self)
    end

    if type(cls) ~= "table" then
        return false
    end

    cls = rawget(cls, "__base")

    while type(cls) == "table" do
        if cls == wanted then
            return true
        end

        cls = rawget(cls, "__base")
    end

    return false
end

--- 默认的实例文本。子类可以自己定义 __tostring 覆盖。
--- @param self table 实例
--- @return string
function Object:__tostring()
    local cls = getmetatable(self)
    local name = "Object"

    if type(cls) == "table" then
        local declared = rawget(cls, "__name")
        if declared ~= nil then
            name = declared
        end
    end

    return string.format("%s#%d", name, rawget(self, "__id") or 0)
end

registry["Object"] = Object

-- ---------------------------------------------------------------------------
-- 类定义
-- ---------------------------------------------------------------------------

--- 定义一个新类。也可以直接写 `class(name, base, members)`，模块本身可调用。
--- @param name string 类名，必须非空且未定义过
--- @param base table|nil 父类；省略时继承 Object
--- @param members table|nil 追加成员表，按原样复制到类上；不能包含保留键
--- @return table 新的类表
function Class.define(name, base, members)
    if type(name) ~= "string" or name == "" then
        error("class：类名必须是非空字符串", 2)
    end

    if registry[name] ~= nil then
        error(string.format("class：类名 '%s' 已经定义过，不能重复定义", name), 2)
    end

    if base == nil then
        base = Object
    elseif not is_class(base) then
        error(string.format("class：'%s' 的父类必须是 class(...) 返回的类表", name), 2)
    end

    local cls = {}
    cls.__index = cls
    cls.__is_class = true
    cls.__name = name
    cls.__base = base

    -- 先把父类的实例元方法复制过来，再挂成员表和元表。
    inherit_metamethods(cls, base)

    -- 每个类持有自己的 new，保证 Dog.new(...) 不需要冒号也能拿到正确的类。
    -- 冒号调用会多传一个类表，这里直接报错，避免构造函数收到意料之外的第一个参数。
    cls.new = function(...)
        local first = ...
        if first == cls then
            error(string.format("class：请用 %s.new(...) 或 %s(...)，不要用 %s:new(...)", name, name, name), 2)
        end

        return create_instance(cls, ...)
    end

    setmetatable(cls, {
        __index = base,
        __call = function(called, ...)
            return create_instance(called, ...)
        end,
        __tostring = function()
            return "class " .. name
        end,
    })

    if members ~= nil then
        if type(members) ~= "table" then
            error(string.format("class：'%s' 的成员表必须是 table", name), 2)
        end

        for key, value in next, members do
            if STRUCTURAL_KEYS[key] then
                error(string.format("class：'%s' 的成员表不能覆盖保留键 '%s'", name, tostring(key)), 2)
            end

            cls[key] = value
        end
    end

    registry[name] = cls
    return cls
end

--- 判断一个值是不是本库定义的类。
--- @param value any
--- @return boolean
Class.is_class = is_class

--- 判断一个值是不是本库创建的实例。
--- @param value any
--- @return boolean
function Class.is_instance(value)
    local cls = getmetatable(value)
    return type(cls) == "table" and rawget(cls, "__is_class") == true
end

--- 按类名查找已经定义的类。找不到返回 nil。
--- @param name string 类名
--- @return table|nil
function Class.find(name)
    if type(name) ~= "string" then
        error("class.find：类名必须是字符串", 2)
    end

    return registry[name]
end

--- 把一张成员表混入已有类，用于组合多个小能力，不参与继承链。
--- @param target table 目标类
--- @param source table 成员表，可以含元方法
--- @param overwrite boolean|nil 为 true 时允许覆盖已有成员（包括继承来的成员）
function Class.include(target, source, overwrite)
    if not is_class(target) then
        error("class.include：第一个参数必须是类表", 2)
    end

    if type(source) ~= "table" then
        error("class.include：第二个参数必须是成员表", 2)
    end

    for key, value in next, source do
        if STRUCTURAL_KEYS[key] then
            error(string.format("class.include：不能混入保留键 '%s'", tostring(key)), 2)
        end

        if not overwrite and target[key] ~= nil then
            error(string.format(
                "class.include：类 '%s' 已经有成员 '%s'，需要覆盖时传 overwrite = true",
                rawget(target, "__name") or "?", tostring(key)), 2)
        end

        target[key] = value
    end
end

--- 生成一个抽象方法：子类没有覆盖时调用会抛出带方法名的错误。
--- @param qualified_name string 方法全名，例如 "Animal.speak"
--- @return function
function Class.abstract(qualified_name)
    if type(qualified_name) ~= "string" or qualified_name == "" then
        error("class.abstract：需要传入方法全名，例如 'Animal.speak'", 2)
    end

    local name = qualified_name

    return function()
        error(string.format("%s 是抽象方法，子类必须实现", name), 2)
    end
end

--- 创建一张弱键表，给实例保存私有状态。键是实例，实例被回收后条目自动消失。
--- 表句柄只能留在模块 local 里，否则外部代码拿到句柄就能读写「私有」字段。
--- @return table
function Class.private()
    return setmetatable({}, { __mode = "k" })
end

-- 让模块本身可以像函数一样调用：local Dog = class("Dog", Animal)。
-- 显式写 class.define 也可以，两条路走同一份实现。
setmetatable(Class, {
    __call = function(_, name, base, members)
        return Class.define(name, base, members)
    end,
})

return Class
