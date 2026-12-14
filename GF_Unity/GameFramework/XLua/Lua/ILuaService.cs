namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 虚拟机服务接口，位于 XLua 层。把 <c>LuaEnv</c> 的创建、执行、<c>require</c> 和回收收进
    /// 一个模块，上层只看这一份契约，不直接持有 xLua 类型。
    /// <para>
    /// 职责：执行字符串脚本、按模块名 <c>require</c>、触发全量 GC。不负责绑定生成，也不加载资源；
    /// 脚本来源由 <see cref="LuaModule"/> 的目录加载器决定。
    /// </para>
    /// <para>
    /// 寿命：实例由 <see cref="LuaBootstrap"/> 在启动期创建并装入 <see cref="LuaService"/>，
    /// 退出时由创建者释放。本接口本身不提供释放方法。
    /// </para>
    /// <para>
    /// 线程：所有成员只允许 Unity 主线程调用。执行失败不向 PlayerLoop 外抛异常，
    /// <see cref="Execute"/> 和 <see cref="Require"/> 写 Error 日志，
    /// <c>Try</c> 版本把错误文本交给调用方。执行和 <c>require</c> 属于冷路径，允许分配。
    /// </para>
    /// </summary>
    public interface ILuaService
    {
        /// <summary>
        /// 执行一段 Lua 源码。失败时写 Error 日志并返回，不向调用方抛异常。
        /// </summary>
        /// <param name="chunk">Lua 源码，不得为 null。本方法不持有它。</param>
        /// <param name="chunkName">错误栈里显示的块名，可为 null；null 时用 <c>chunk</c>。</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="chunk"/> 为 null。</exception>
        void Execute(string chunk, string chunkName);

        /// <summary>
        /// 执行一段 Lua 源码，把失败原因写进 <paramref name="error"/>，不写日志。
        /// </summary>
        /// <param name="chunk">Lua 源码，不得为 null。本方法不持有它。</param>
        /// <param name="chunkName">错误栈里显示的块名，可为 null；null 时用 <c>chunk</c>。</param>
        /// <param name="error">成功时为 null，失败时为异常消息。调用方持有返回的字符串。</param>
        /// <returns>执行成功返回 true；编译或运行失败、模块已关闭返回 false。</returns>
        bool TryExecute(string chunk, string chunkName, out string error);

        /// <summary>
        /// 按模块名执行 <c>require</c>，走目录加载器。失败时写 Error 日志并返回。
        /// </summary>
        /// <param name="moduleName">Lua 模块名，例如 <c>Main</c> 或 <c>app.Boot</c>，不得为 null 或空白。</param>
        /// <exception cref="System.ArgumentException"><paramref name="moduleName"/> 为 null 或空白。</exception>
        void Require(string moduleName);

        /// <summary>
        /// 按模块名执行 <c>require</c>，把失败原因写进 <paramref name="error"/>，不写日志。
        /// </summary>
        /// <param name="moduleName">Lua 模块名，不得为 null 或空白。</param>
        /// <param name="error">成功时为 null，失败时为异常消息。调用方持有返回的字符串。</param>
        /// <returns>成功返回 true；找不到模块、Lua 抛错或模块已关闭返回 false。</returns>
        /// <exception cref="System.ArgumentException"><paramref name="moduleName"/> 为 null 或空白。</exception>
        bool TryRequire(string moduleName, out string error);

        /// <summary>
        /// 触发一次 Lua 全量 GC。属于冷路径，失败只写 Error 日志。
        /// </summary>
        void FullGc();
    }
}
