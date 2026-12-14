namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// Lua 脚本在 Addressables 里的标签与分组名，位于 Unity 层。运行期加载和编辑器工具共用这一份，
    /// 避免两边各写一份字符串对不上。
    /// <para>
    /// 约定：每个 <c>.lua</c> 资产的 Addressables 地址就是它的模块名（相对脚本根目录、去后缀、
    /// 正斜杠），标签决定它属于框架脚本还是项目脚本。加载器按地址同步取，不依赖标签，
    /// 标签只用于编辑器工具批量归类和启动期的模块自动发现。
    /// </para>
    /// <para>寿命与分配：全部是编译期常量，运行期零分配。</para>
    /// <para>线程：常量，任意线程只读。</para>
    /// </summary>
    public static class LuaScriptLabels
    {
        /// <summary>框架自带脚本的标签，例如 <c>core/Class</c>、<c>GF</c>、<c>Main</c>。</summary>
        public const string Framework = "lua.framework";

        /// <summary>项目业务脚本的标签。</summary>
        public const string Project = "lua.project";

        /// <summary>
        /// 需要被启动期自动发现成模块的脚本标签。模块脚本放在 <c>modules</c> 目录下，
        /// 编辑器工具登记 Addressables 时自动打上；Lua 侧 <c>core.ModuleCatalog</c> 按它列地址。
        /// </summary>
        public const string Module = "lua.module";

        /// <summary>框架脚本默认落到的 Addressables 分组名。</summary>
        public const string FrameworkGroup = "Lua_Framework";

        /// <summary>项目脚本默认落到的 Addressables 分组名。</summary>
        public const string ProjectGroup = "Lua_Project";

        /// <summary>
        /// 默认框架脚本目录，相对工程根。编辑器工具默认扫描这里；运行期文件兜底也用它所在的位置。
        /// </summary>
        public const string FrameworkRoot = "Assets/GameFramework/Lua";

        /// <summary>随包脚本目录。编辑器工具默认不把这里的文件登记进 Addressables，避免与随包副本重复。</summary>
        public const string StreamingAssetsRoot = "Assets/StreamingAssets/GameFramework/Lua";
    }
}
