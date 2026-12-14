using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Runtime.Tick;
using GameFramework.Unity.Lua;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 虚拟机模块，位于 XLua 层。持有一份 <see cref="LuaEnv"/>，安装按模块名向脚本来源要字节的
    /// 加载器（默认 Addressables 优先、文件目录兜底），启动时执行入口模块，每拍调用
    /// <see cref="LuaEnv.Tick"/> 回收延期释放的引用。由 <see cref="LuaBootstrap"/> 在 Unity 运行时
    /// 安装完成后创建一次，业务只通过 <see cref="LuaService"/> 访问。
    /// <para>
    /// 职责：创建和释放虚拟机、执行字符串脚本、按来源链 <c>require</c>、每拍增量回收、全量 GC、
    /// 关闭时释放脚本来源。不做 C# 绑定生成，不实现 Lua 侧业务。
    /// </para>
    /// <para>
    /// 寿命与分配：<see cref="LuaEnv"/>、<c>require</c> 函数引用和加载器委托在构造时创建一次，
    /// 属于启动期长生命；<c>require</c>、执行脚本、向来源取字节和错误字符串属于冷路径；
    /// <see cref="OnTick"/> 只做一次 <c>Tick</c> 调用，正常路径零分配。
    /// </para>
    /// <para>
    /// 线程：所有成员只在 Unity 主线程调用，没有锁。Lua 里调用 C# 抛出的异常在本模块内捕获并写日志，
    /// 不穿透到 PlayerLoop。虚拟机释放后所有执行入口都是空操作或返回失败。
    /// </para>
    /// </summary>
    public sealed class LuaModule : ILuaService, ITickable
    {
        /// <summary>每拍回收失败的日志只写一次，避免 Tick 里反复格式化。</summary>
        private const string TickFailureMessage = "Lua 每拍回收失败，后续不再重复上报。";

        /// <summary>虚拟机实例。构造时创建，<see cref="Shutdown"/> 时释放；释放后为 null。</summary>
        private LuaEnv _env;

        /// <summary>启动选项。由 <see cref="LuaBootstrap"/> 传入，只读，不归本模块释放。</summary>
        private readonly LuaOptions _options;

        /// <summary>C 侧的 <c>require</c> 函数引用。构造时取一次，释放虚拟机前销毁。</summary>
        private LuaFunction _require;

        /// <summary>模块是否已经关闭。关闭后执行、<c>require</c> 和每拍回收都直接返回。</summary>
        private bool _isShutdown;

        /// <summary>每拍回收是否已经写过失败日志，避免日志风暴。</summary>
        private bool _tickFaulted;

        /// <summary>脚本来源是否已经释放。关闭时只释放一次，避免重复调用来源的 Release。</summary>
        private bool _sourcesReleased;

        /// <summary>
        /// 创建 Lua 虚拟机并安装目录加载器。构造属于启动期分配，失败时抛异常，
        /// 由 <see cref="LuaBootstrap"/> 负责把启动判为失败。
        /// </summary>
        /// <param name="options">启动选项，不得为 null。本模块只读取，不持有所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        /// <exception cref="InvalidProgramException">本机 xLua 原生库版本与 C# 程序集不一致。</exception>
        public LuaModule(LuaOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _options = options;
            _env = new LuaEnv();
            _env.AddLoader(LoadScriptModule);
            _require = _env.Global.Get<LuaFunction>("require");
        }

        /// <summary>Lua 虚拟机实例。构造时创建，随模块存活；供同程序集的启动流程把环境交给 Lua 桥。</summary>
        internal LuaEnv Environment
        {
            get { return _env; }
        }

        /// <summary>
        /// 执行入口模块。只在启动期调用一次；<see cref="LuaOptions.RunEntryModule"/> 为 false 或
        /// 入口为空时什么也不做。失败写 Error 日志，不抛出。
        /// </summary>
        public void Start()
        {
            if (_isShutdown || !_options.RunEntryModule)
            {
                return;
            }

            string entry = _options.EntryModule;
            if (string.IsNullOrEmpty(entry))
            {
                return;
            }

            if (TryRequire(entry, out string error))
            {
                Log.Info("Lua 入口模块已执行：{0}", entry);
                return;
            }

            Log.Error("Lua 入口模块执行失败（{0}）：{1}", entry, error);
        }

        /// <summary>
        /// 执行一段 Lua 源码。失败时写 Error 日志并返回，异常不穿透到调用方。
        /// </summary>
        /// <param name="chunk">Lua 源码，不得为 null。本方法不持有它。</param>
        /// <param name="chunkName">错误栈里显示的块名，可为 null；null 时用 <c>chunk</c>。</param>
        /// <exception cref="ArgumentNullException"><paramref name="chunk"/> 为 null。</exception>
        public void Execute(string chunk, string chunkName)
        {
            if (chunk == null)
            {
                throw new ArgumentNullException(nameof(chunk));
            }

            if (TryExecute(chunk, chunkName, out string error))
            {
                return;
            }

            Log.Error("Lua 脚本执行失败（{0}）：{1}", chunkName ?? "chunk", error);
        }

        /// <summary>
        /// 执行一段 Lua 源码，把失败原因写进 <paramref name="error"/>，不写日志。
        /// 模块已关闭时同样返回失败。
        /// </summary>
        /// <param name="chunk">Lua 源码，不得为 null。本方法不持有它。</param>
        /// <param name="chunkName">错误栈里显示的块名，可为 null；null 时用 <c>chunk</c>。</param>
        /// <param name="error">成功时为 null，失败时为异常消息。调用方持有返回的字符串。</param>
        /// <returns>执行成功返回 true；编译、运行失败或模块已关闭返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="chunk"/> 为 null。</exception>
        public bool TryExecute(string chunk, string chunkName, out string error)
        {
            if (chunk == null)
            {
                throw new ArgumentNullException(nameof(chunk));
            }

            if (_isShutdown || _env == null)
            {
                error = "Lua 模块已关闭。";
                return false;
            }

            try
            {
                _env.DoString(chunk, chunkName ?? "chunk");
                error = null;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        /// <summary>
        /// 按模块名执行 <c>require</c>。失败时写 Error 日志并返回，异常不穿透到调用方。
        /// </summary>
        /// <param name="moduleName">Lua 模块名，例如 <c>Main</c> 或 <c>app.Boot</c>，不得为 null 或空白。</param>
        /// <exception cref="ArgumentException"><paramref name="moduleName"/> 为 null 或空白。</exception>
        public void Require(string moduleName)
        {
            if (string.IsNullOrWhiteSpace(moduleName))
            {
                throw new ArgumentException("Lua 模块名不能为空。", nameof(moduleName));
            }

            if (TryRequire(moduleName, out string error))
            {
                return;
            }

            Log.Error("Lua require 失败（{0}）：{1}", moduleName, error);
        }

        /// <summary>
        /// 按模块名执行 <c>require</c>，把失败原因写进 <paramref name="error"/>，不写日志。
        /// 模块已关闭时同样返回失败。
        /// </summary>
        /// <param name="moduleName">Lua 模块名，不得为 null 或空白。</param>
        /// <param name="error">成功时为 null，失败时为异常消息。调用方持有返回的字符串。</param>
        /// <returns>成功返回 true；找不到模块、Lua 抛错或模块已关闭返回 false。</returns>
        /// <exception cref="ArgumentException"><paramref name="moduleName"/> 为 null 或空白。</exception>
        public bool TryRequire(string moduleName, out string error)
        {
            if (string.IsNullOrWhiteSpace(moduleName))
            {
                throw new ArgumentException("Lua 模块名不能为空。", nameof(moduleName));
            }

            LuaFunction require = _require;
            if (_isShutdown || require == null)
            {
                error = "Lua 模块已关闭。";
                return false;
            }

            try
            {
                require.Call(moduleName);
                error = null;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        /// <summary>
        /// 触发一次 Lua 全量 GC。属于冷路径，失败只写 Error 日志。
        /// </summary>
        public void FullGc()
        {
            if (_isShutdown || _env == null)
            {
                return;
            }

            try
            {
                _env.FullGc();
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 每拍回收延期释放的对象引用和已销毁的 Unity 对象。由组合根在主拍调用，热路径；
        /// 回收抛异常时只记一次日志，之后的拍静默跳过。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量，本模块不使用；只为满足 <see cref="ITickable"/>。</param>
        public void OnTick(double deltaSeconds)
        {
            if (_isShutdown || _env == null)
            {
                return;
            }

            try
            {
                _env.Tick();
            }
            catch (Exception exception)
            {
                if (_tickFaulted)
                {
                    return;
                }

                _tickFaulted = true;
                Log.Error(exception);
                Log.Error(TickFailureMessage);
            }
        }

        /// <summary>
        /// 关闭模块：销毁 <c>require</c> 引用并释放虚拟机。重复调用是空操作；
        /// 只由 <see cref="LuaBootstrap"/> 在运行时拆除时调用，释放后本实例不再可用。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;

            LuaFunction require = _require;
            _require = null;
            if (require != null)
            {
                try
                {
                    require.Dispose();
                }
                catch (Exception exception)
                {
                    Log.Error(exception);
                }
            }

            LuaEnv env = _env;
            _env = null;
            if (env != null)
            {
                try
                {
                    env.Dispose();
                }
                catch (Exception exception)
                {
                    Log.Error(exception);
                }
            }

            ReleaseScriptSources();
        }

        /// <summary>
        /// 逐个释放脚本来源。虚拟机先把引用丢掉，再放来源持有的资源，避免释放过程中还有
        /// <c>require</c> 在读；重复调用由来源自己保证幂等。
        /// </summary>
        private void ReleaseScriptSources()
        {
            if (_sourcesReleased)
            {
                return;
            }

            _sourcesReleased = true;

            IReadOnlyList<ILuaScriptSource> sources = _options.ScriptSources;
            for (int i = 0; i < sources.Count; i++)
            {
                try
                {
                    sources[i].Release();
                }
                catch (Exception exception)
                {
                    Log.Error(exception);
                }
            }
        }

        /// <summary>
        /// <c>require</c> 使用的加载器：按 <see cref="LuaOptions.ScriptSources"/> 的顺序询问来源，
        /// 第一个命中的胜出。命中时把定位名写回 <paramref name="moduleName"/>，便于错误栈定位；
        /// 未命中返回 null，让 xLua 的内置搜索继续。属于冷路径，允许分配。
        /// </summary>
        /// <param name="moduleName">Lua 交给 <c>require</c> 的模块名或路径；命中时本方法会改写它。</param>
        /// <returns>脚本字节；没有命中时为 null。返回的数组由 xLua 消费，本方法不保留引用。</returns>
        private byte[] LoadScriptModule(ref string moduleName)
        {
            if (string.IsNullOrEmpty(moduleName))
            {
                return null;
            }

            IReadOnlyList<ILuaScriptSource> sources = _options.ScriptSources;
            for (int i = 0; i < sources.Count; i++)
            {
                byte[] bytes;
                string resolved;
                if (!sources[i].TryRead(moduleName, out bytes, out resolved))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(resolved))
                {
                    moduleName = resolved;
                }

                return bytes;
            }

            return null;
        }
    }
}
