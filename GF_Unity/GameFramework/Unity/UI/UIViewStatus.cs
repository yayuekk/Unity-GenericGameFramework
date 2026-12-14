namespace GameFramework.Unity.UI
{
    /// <summary>
    /// UI 视图状态，位于 Unity 层。由 <see cref="UIModule"/> 推进，Lua Controller 和 C# 子类只读它来判断
    /// 当前是已加载、显示中、隐藏还是已经卸载。
    /// <para>
    /// 状态顺序：<see cref="Loading"/> → <see cref="Loaded"/> → <see cref="Showing"/> ↔ <see cref="Hidden"/>
    /// → <see cref="Unloading"/> → <see cref="Unloaded"/>；任何一步失败进入 <see cref="Failed"/>。
    /// </para>
    /// <para>寿命与分配：枚举值不分配。线程：只在 Unity 主线程读写。</para>
    /// </summary>
    public enum UIViewStatus
    {
        /// <summary>还没有初始化。</summary>
        None = 0,

        /// <summary>正在创建 Lua 视图、MVC 和绑定。</summary>
        Loading = 1,

        /// <summary>初始化完成，还没有显示。</summary>
        Loaded = 2,

        /// <summary>显示中，每拍收到 <c>OnUpdate</c>。</summary>
        Showing = 3,

        /// <summary>已隐藏，仍可能在缓存里等待复用。</summary>
        Hidden = 4,

        /// <summary>正在拆除事件、子视图和 Lua 引用。</summary>
        Unloading = 5,

        /// <summary>已经卸载，实例已归还对象池。</summary>
        Unloaded = 6,

        /// <summary>打开失败，实例已归还对象池。</summary>
        Failed = 7,
    }

    /// <summary>
    /// UI 视图状态的整数常量，位于 Unity 层。Lua 通过 <c>LuaUI.GetState</c> 拿到整数后与这些常量比较，
    /// 不依赖 xLua 生成的枚举包装。
    /// <para>寿命与分配：编译期常量。线程：只读。</para>
    /// </summary>
    public static class UIViewStates
    {
        /// <summary>与 <see cref="UIViewStatus.None"/> 相同。</summary>
        public const int None = (int)UIViewStatus.None;

        /// <summary>与 <see cref="UIViewStatus.Loading"/> 相同。</summary>
        public const int Loading = (int)UIViewStatus.Loading;

        /// <summary>与 <see cref="UIViewStatus.Loaded"/> 相同。</summary>
        public const int Loaded = (int)UIViewStatus.Loaded;

        /// <summary>与 <see cref="UIViewStatus.Showing"/> 相同。</summary>
        public const int Showing = (int)UIViewStatus.Showing;

        /// <summary>与 <see cref="UIViewStatus.Hidden"/> 相同。</summary>
        public const int Hidden = (int)UIViewStatus.Hidden;

        /// <summary>与 <see cref="UIViewStatus.Unloading"/> 相同。</summary>
        public const int Unloading = (int)UIViewStatus.Unloading;

        /// <summary>与 <see cref="UIViewStatus.Unloaded"/> 相同。</summary>
        public const int Unloaded = (int)UIViewStatus.Unloaded;

        /// <summary>与 <see cref="UIViewStatus.Failed"/> 相同。</summary>
        public const int Failed = (int)UIViewStatus.Failed;
    }
}
