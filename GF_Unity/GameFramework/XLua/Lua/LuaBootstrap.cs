using System;
using GameFramework.Logging;
using GameFramework.Runtime;
using GameFramework.Unity.Host;
using GameFramework.Unity.Lua;
using GameFramework.Unity.UI;
using UnityEngine;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 层的组合根，位于 XLua 层。在 Unity 运行时安装完成后创建 <see cref="LuaModule"/>，
    /// 注册到组合根每拍回收，装入 <see cref="LuaService"/> 并执行入口模块；退出时逆序拆除。
    /// 进入播放模式后自动运行，不需要在场景里挂对象。
    /// <para>
    /// 职责：虚拟机的启动与关闭顺序、每拍回收的注册与取消、错误上报。不创建 Unity 运行时，
    /// 也不创建绑定代码；绑定由生成器在编辑器里产出。
    /// </para>
    /// <para>
    /// 寿命与分配：模块、<c>LuaEnv</c>、隐藏驱动对象都在 <see cref="Install"/> 里一次创建，
    /// 属于启动期长生命；安装、关闭和错误上报属于冷路径。每拍回收由 <see cref="LuaModule.OnTick"/>
    /// 承担，本类型不参与热路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程安装、访问和关闭，没有锁。</para>
    /// </summary>
    public static class LuaBootstrap
    {
        /// <summary>入口对象名。隐藏对象的名称，便于在 Hierarchy 里辨认。</summary>
        private const string DriverObjectName = "[GameFramework.XLua]";

        /// <summary>已创建的 Lua 模块。null 表示未安装或已经关闭。</summary>
        private static LuaModule _module;

        /// <summary>模块注册到的组合根。null 表示没有注册，关闭时跳过取消注册。</summary>
        private static GameRuntime _runtime;

        /// <summary>隐藏的生命周期驱动对象，负责编辑器退出播放模式时兜底关闭。关闭时销毁。</summary>
        private static LuaDriver _driver;

        /// <summary>是否正在关闭，防止驱动对象回调和关闭流程互相重入。</summary>
        private static bool _isShuttingDown;

        /// <summary>
        /// 场景加载后要不要自动安装 Lua。默认 true；宿主在首个场景之前调 <see cref="SuppressAutoInstall"/>
        /// 置为 false，改由自己把握时机（例如先异步下载 Addressables 远端目录再装虚拟机）。
        /// </summary>
        private static bool _autoInstall = true;

        /// <summary>是否已经装好 Lua 模块。只给启动流程和自检探测。</summary>
        public static bool IsInstalled
        {
            get { return _module != null; }
        }

        /// <summary>
        /// 关闭场景加载后的自动安装，供自己管理热更流程的宿主使用。必须在 <c>AfterSceneLoad</c> 之前调用，
        /// 通常放在宿主的 <c>[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]</c> 里。
        /// 关闭后本类型不再自动安装，宿主必须自己调 <see cref="Install"/>，否则 Lua 一直不启动。
        /// 重复调用是空操作；编辑器退出播放模式时随域重载恢复默认。
        /// </summary>
        public static void SuppressAutoInstall()
        {
            _autoInstall = false;
        }

        /// <summary>
        /// 进入播放模式时自动安装，使用 <see cref="LuaOptions.CreateDefault"/> 的默认目录和入口。
        /// 构建产物同样生效，不需要在场景里挂载对象；宿主调过 <see cref="SuppressAutoInstall"/> 时跳过，
        /// 由宿主在远端目录更新完成后自行 <see cref="Install"/>。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInstall()
        {
            if (!_autoInstall)
            {
                Log.Info("Lua 自动安装已被宿主关闭，等待宿主在更新完 Addressables 目录后调用 LuaBootstrap.Install。");
                return;
            }

            Install(LuaOptions.CreateDefault());
        }

        /// <summary>
        /// 用指定选项安装 Lua 模块。重复调用是空操作。必须在 <see cref="UnityRuntimeBootstrap"/>
        /// 装好组合根之后调用；组合根不可用时只写 Error 日志并返回，不创建虚拟机。
        /// </summary>
        /// <param name="options">启动选项，不得为 null。本方法只读取，不持有所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> 为 null。</exception>
        public static void Install(LuaOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (_module != null)
            {
                return;
            }

            if (LuaService.IsInitialized)
            {
                Log.Warning("Lua 模块未启动：LuaService 已经被其它入口初始化。");
                return;
            }

            GameRuntime runtime = UnityRuntimeBootstrap.Runtime as GameRuntime;
            if (runtime == null)
            {
                Log.Error("Lua 模块未启动：Unity 运行时尚未安装，先让 UnityRuntimeBootstrap 完成安装。");
                return;
            }

            LuaModule module = null;
            try
            {
                module = new LuaModule(options);
                if (!runtime.Register(module))
                {
                    Log.Error("Lua 模块未启动：组合根的每拍接收者容量已满或已经关闭。");
                    module.Shutdown();
                    return;
                }

                LuaService.Initialize(module);
                LuaBridge.Open();
                LuaBridge.AttachEnvironment(module.Environment);
                LuaUI.Install();
                LuaBehaviourBinder.Install();
                module.Start();
            }
            catch (Exception exception)
            {
                LuaBehaviourBinder.Uninstall();
                LuaUI.Uninstall();
                LuaBridge.Close();
                LuaService.Shutdown();
                if (module != null)
                {
                    runtime.Unregister(module);
                    module.Shutdown();
                }

                Log.Error("Lua 模块启动失败：");
                Log.Error(exception);
                return;
            }

            GameObject holder = new GameObject(DriverObjectName);
            holder.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(holder);
            LuaDriver driver = holder.AddComponent<LuaDriver>();

            _module = module;
            _runtime = runtime;
            _driver = driver;

            Log.Info("GameFramework Lua 已启动：入口 {0}，脚本来源 {1} 个（{2}）",
                options.EntryModule, options.ScriptSources.Count, DescribeSources(options));
        }

        /// <summary>
        /// 把脚本来源描述拼成一行日志。只在启动成功时调用一次，属于冷路径，允许分配。
        /// </summary>
        /// <param name="options">已安装的启动选项，不得为 null。</param>
        /// <returns>形如 <c>Addressables（按模块地址同步加载） | 文件 ...</c> 的描述。</returns>
        private static string DescribeSources(LuaOptions options)
        {
            System.Collections.Generic.IReadOnlyList<ILuaScriptSource> sources = options.ScriptSources;
            System.Text.StringBuilder builder = new System.Text.StringBuilder(96);
            for (int i = 0; i < sources.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(" | ");
                }

                builder.Append(sources[i].Description);
            }

            return builder.ToString();
        }

        /// <summary>
        /// 关闭 Lua 模块：先卸下静态服务，再取消每拍注册，然后释放虚拟机和驱动对象。
        /// 重复调用是空操作。只由 <see cref="LuaDriver"/> 在退出时调用；释放后 <see cref="LuaService"/>
        /// 再访问会抛异常，所以关闭流程里不要再执行 Lua。
        /// </summary>
        public static void Shutdown()
        {
            if (_isShuttingDown)
            {
                return;
            }

            _isShuttingDown = true;
            try
            {
                // 先关界面并驱动 Lua 的 OnHide/OnUnload，再释放常驻 MVC，最后才关虚拟机。
                if (UIService.IsInitialized)
                {
                    UIService.CloseAll(true);
                }

                LuaUI.Uninstall();
                LuaBehaviourBinder.Uninstall();
                LuaBridge.Close();
                LuaService.Shutdown();

                GameRuntime runtime = _runtime;
                LuaModule module = _module;
                _runtime = null;
                _module = null;

                if (runtime != null && module != null)
                {
                    runtime.Unregister(module);
                }

                if (module != null)
                {
                    module.Shutdown();
                }

                LuaDriver driver = _driver;
                _driver = null;
                if (driver != null)
                {
                    UnityEngine.Object.Destroy(driver.gameObject);
                }

                Log.Info("GameFramework Lua 已停止");
            }
            finally
            {
                _isShuttingDown = false;
            }
        }
    }
}
