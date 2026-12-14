using GameFramework.Unity.Lua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的脚本目录入口，位于 XLua 层。把 Unity 层的 <see cref="LuaScriptCatalog"/> 转给 Lua，
    /// 让启动期的 <c>core.ModuleCatalog</c> 能列出 Addressables 里打了模块标签的脚本地址。
    /// <para>
    /// 职责：只做一次转发，不查询 Addressables、不缓存结果，也不加载脚本内容。
    /// 放在本层是因为 Addressables 属于 Unity 层，XLua 桥所在程序集不直接引用它。
    /// </para>
    /// <para>
    /// 寿命与分配：没有状态，每次调用转发一次；结果数组的分配由
    /// <see cref="LuaScriptCatalog.ListModuleAddresses"/> 负责，返回空数组表示没有命中或目录不可用。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用；同步查询会阻塞主拍，只在启动期使用。</para>
    /// </summary>
    public static class LuaScript
    {
        /// <summary>
        /// 列出带指定标签的 Lua 脚本地址。属于启动期冷路径，会同步等待 Addressables 目录。
        /// </summary>
        /// <param name="label">Addressables 标签名，例如 <c>lua.module</c>；null 或空白返回空数组。</param>
        /// <returns>脚本地址数组，没有命中时是空数组，调用方持有。</returns>
        public static string[] ListModuleAddresses(string label)
        {
            return LuaScriptCatalog.ListModuleAddresses(label);
        }
    }
}
