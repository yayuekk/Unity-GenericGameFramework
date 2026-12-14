using System;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 虚拟机模块的静态访问类，位于 XLua 层。业务和 Lua 绑定代码通过本类型执行脚本、按模块名
    /// <c>require</c> 和触发全量 GC，不持有 <see cref="LuaModule"/>，也不自己创建 xLua 类型。
    /// <para>
    /// 驱动：模块实例由 <see cref="LuaBootstrap"/> 在 Unity 运行时安装完成后创建一次，并调用
    /// <see cref="Initialize"/> 装入；本类型不创建模块，也不驱动每拍回收。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不拥有模块，不释放它。
    /// 每个成员只做一次转发；<c>require</c>、执行脚本和 GC 属于冷路径，允许分配。
    /// </para>
    /// <para>线程：只允许 Unity 主线程初始化和调用，没有锁。</para>
    /// </summary>
    public static class LuaService
    {
        /// <summary>已装入的 Lua 服务。为 null 表示 <see cref="LuaBootstrap"/> 还没启动或已经关闭。</summary>
        private static ILuaService _service;

        /// <summary>是否已装入 Lua 服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>
        /// 执行一段 Lua 源码。失败时写 Error 日志并返回，不向调用方抛异常。
        /// </summary>
        /// <param name="chunk">Lua 源码，不得为 null。本方法不持有它。</param>
        /// <param name="chunkName">错误栈里显示的块名，可为 null；null 时用 <c>chunk</c>。</param>
        /// <exception cref="ArgumentNullException"><paramref name="chunk"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Lua 模块还没安装。</exception>
        public static void Execute(string chunk, string chunkName)
        {
            CurrentOrThrow.Execute(chunk, chunkName);
        }

        /// <summary>
        /// 执行一段 Lua 源码，把失败原因写进 <paramref name="error"/>，不写日志。
        /// </summary>
        /// <param name="chunk">Lua 源码，不得为 null。本方法不持有它。</param>
        /// <param name="chunkName">错误栈里显示的块名，可为 null；null 时用 <c>chunk</c>。</param>
        /// <param name="error">成功时为 null，失败时为异常消息。调用方持有返回的字符串。</param>
        /// <returns>执行成功返回 true；编译、运行失败或模块已关闭返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="chunk"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">Lua 模块还没安装。</exception>
        public static bool TryExecute(string chunk, string chunkName, out string error)
        {
            return CurrentOrThrow.TryExecute(chunk, chunkName, out error);
        }

        /// <summary>
        /// 按模块名执行 <c>require</c>。失败时写 Error 日志并返回。
        /// </summary>
        /// <param name="moduleName">Lua 模块名，不得为 null 或空白。</param>
        /// <exception cref="ArgumentException"><paramref name="moduleName"/> 为 null 或空白。</exception>
        /// <exception cref="InvalidOperationException">Lua 模块还没安装。</exception>
        public static void Require(string moduleName)
        {
            CurrentOrThrow.Require(moduleName);
        }

        /// <summary>
        /// 按模块名执行 <c>require</c>，把失败原因写进 <paramref name="error"/>，不写日志。
        /// </summary>
        /// <param name="moduleName">Lua 模块名，不得为 null 或空白。</param>
        /// <param name="error">成功时为 null，失败时为异常消息。调用方持有返回的字符串。</param>
        /// <returns>成功返回 true；找不到模块、Lua 抛错或模块已关闭返回 false。</returns>
        /// <exception cref="ArgumentException"><paramref name="moduleName"/> 为 null 或空白。</exception>
        /// <exception cref="InvalidOperationException">Lua 模块还没安装。</exception>
        public static bool TryRequire(string moduleName, out string error)
        {
            return CurrentOrThrow.TryRequire(moduleName, out error);
        }

        /// <summary>触发一次 Lua 全量 GC。属于冷路径，失败只写 Error 日志。</summary>
        /// <exception cref="InvalidOperationException">Lua 模块还没安装。</exception>
        public static void FullGc()
        {
            CurrentOrThrow.FullGc();
        }

        /// <summary>
        /// 装入 Lua 服务。只由 <see cref="LuaBootstrap"/> 在启动期调用一次，业务代码不调用；
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">Lua 服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(ILuaService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("Lua 服务已初始化，先关闭已安装的 Lua 模块。");
            }

            _service = service;
        }

        /// <summary>卸下 Lua 服务。只清引用，不释放实例；未初始化时是空操作。</summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">Lua 模块还没安装。</exception>
        private static ILuaService CurrentOrThrow
        {
            get
            {
                ILuaService service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "Lua 服务未初始化：先让 LuaBootstrap 安装 Lua 模块。");
                }

                return service;
            }
        }
    }
}
