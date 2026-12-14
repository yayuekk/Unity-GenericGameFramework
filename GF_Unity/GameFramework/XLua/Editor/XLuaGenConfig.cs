using CSObjectWrapEditor;
using UnityEngine;

namespace GameFramework.XLua.EditorTools
{
    /// <summary>
    /// xLua 代码生成设置，位于 XLua 层的编辑器程序集。xLua 的生成器会在启动时扫描所有
    /// 带 <c>[GenPath]</c> 的静态字符串字段，用这里的值覆盖默认的 <c>Assets/XLua/Gen</c>。
    /// <para>
    /// 为什么必须落在 <c>Assets/Plugins/XLua</c> 下：生成出来的代码会调用 xLua 的 <c>internal</c> 成员
    /// （<c>ObjectTranslator.FastGetCSObj</c>），并用 <c>partial</c> 扩展 <c>ObjectTranslator</c> /
    /// <c>InternalGlobals</c> / <c>CopyByValue</c> / <c>StaticLuaCallbacks</c>。partial 不能跨程序集，
    /// internal 不对外可见，所以生成目录必须编译进 <c>XLua</c> 程序集本身。
    /// </para>
    /// <para>
    /// 与它同程序集的还有 <c>Assets/Plugins/XLua/GameFramework</c> 下的 Lua 桥：桥被
    /// <c>LuaCallCSharpConfig</c> 登记后，包装代码要引用桥的类型，只有同程序集才能引用。
    /// </para>
    /// <para>
    /// 寿命与分配：只在编辑器里被 xLua 生成器读取一次，属于冷路径。播放器和构建产物里不存在本类型。
    /// </para>
    /// <para>线程：只在 Unity 编辑器主线程使用，没有锁。</para>
    /// </summary>
    public static class XLuaGenConfig
    {
        /// <summary>
        /// 生成代码目录。改动后需要重新执行菜单 <c>XLua/Generate Code</c>，
        /// 旧目录里的代码要手动删除。目录必须落在 <c>XLua.asmdef</c> 覆盖的范围内。
        /// </summary>
        [GenPath]
        public static string GenPath = Application.dataPath + "/Plugins/XLua/Gen";
    }
}
