using System;
using System.Collections.Generic;
using System.IO;
using GameFramework.Unity.Lua;
using UnityEngine;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 虚拟机启动选项，位于 XLua 层。由 <see cref="LuaBootstrap"/> 在启动期构造一次并传给
    /// <see cref="LuaModule"/>，运行期只读，不持有任何引擎对象。
    /// <para>
    /// 职责：描述 <c>require</c> 依次尝试的脚本来源、启动后要执行哪个入口模块，以及是否自动执行入口。
    /// 来源是 Unity 层实现的 <see cref="ILuaScriptSource"/>：默认先 Addressables、再文件目录兜底，
    /// 也可以在宿主里换成自己的来源。本类型不读文件、不碰 Addressables。
    /// </para>
    /// <para>
    /// 寿命与分配：构造、<see cref="CreateDefault"/> 和路径字符串都属于启动期长生命或冷路径，
    /// 允许分配。运行期读取 <see cref="ScriptSources"/> 和 <see cref="EntryModule"/> 不分配。
    /// </para>
    /// <para>线程：只在 Unity 主线程创建和读取，没有锁。</para>
    /// </summary>
    public sealed class LuaOptions
    {
        /// <summary>默认入口模块名。启动后执行 <c>require 'Main'</c>。</summary>
        public const string DefaultEntryModule = "Main";

        /// <summary>
        /// 脚本来源，按优先级排列。构造时复制一份，之后不再接收外部修改；
        /// 由本选项持有，虚拟机卸载时逐个 <see cref="ILuaScriptSource.Release"/>。
        /// </summary>
        private readonly ILuaScriptSource[] _scriptSources;

        /// <summary>
        /// 创建启动选项，直接给定脚本来源链。
        /// </summary>
        /// <param name="scriptSources">
        /// 脚本来源，不得为 null 或空数组；每个元素都不得为 null。本方法复制数组，不持有传入集合，
        /// 来源实例的所有权随本选项转移给 <see cref="LuaModule"/>，由它在卸载时释放。
        /// </param>
        /// <param name="entryModule">
        /// 启动后自动 <c>require</c> 的模块名，例如 <c>Main</c> 或 <c>app.Boot</c>；
        /// 传 null 或空字符串表示不执行入口。
        /// </param>
        /// <param name="runEntryModule">是否在启动后自动执行入口模块；自检可传 false。</param>
        /// <exception cref="ArgumentNullException"><paramref name="scriptSources"/> 为 null。</exception>
        /// <exception cref="ArgumentException">数组为空或含 null 元素。</exception>
        public LuaOptions(IReadOnlyList<ILuaScriptSource> scriptSources, string entryModule, bool runEntryModule)
        {
            if (scriptSources == null)
            {
                throw new ArgumentNullException(nameof(scriptSources));
            }

            if (scriptSources.Count == 0)
            {
                throw new ArgumentException("Lua 至少要有一个脚本来源。", nameof(scriptSources));
            }

            _scriptSources = new ILuaScriptSource[scriptSources.Count];
            for (int i = 0; i < scriptSources.Count; i++)
            {
                ILuaScriptSource source = scriptSources[i];
                if (source == null)
                {
                    throw new ArgumentException("Lua 脚本来源不能为 null。", nameof(scriptSources));
                }

                _scriptSources[i] = source;
            }

            EntryModule = entryModule ?? string.Empty;
            RunEntryModule = runEntryModule;
        }

        /// <summary>
        /// 创建只读文件的启动选项。保留给自检、工具和不接 Addressables 的宿主使用。
        /// </summary>
        /// <param name="scriptDirectories">
        /// Lua 文件所在目录，不得为 null；每项必须是非空绝对或相对路径。本方法复制列表，不持有传入集合。
        /// </param>
        /// <param name="entryModule">启动后自动 <c>require</c> 的模块名；null 或空字符串表示不执行入口。</param>
        /// <param name="runEntryModule">是否在启动后自动执行入口模块。</param>
        /// <exception cref="ArgumentNullException"><paramref name="scriptDirectories"/> 为 null。</exception>
        /// <exception cref="ArgumentException">目录列表为空或有一项是 null 或空白。</exception>
        public LuaOptions(IReadOnlyList<string> scriptDirectories, string entryModule, bool runEntryModule)
            : this(new ILuaScriptSource[] { new FileLuaScriptSource(scriptDirectories) }, entryModule, runEntryModule)
        {
        }

        /// <summary>
        /// 脚本来源，按优先级排列。虚拟机按顺序询问，第一个命中的来源胜出；
        /// 列表由本选项持有，调用方不得修改。
        /// </summary>
        public IReadOnlyList<ILuaScriptSource> ScriptSources
        {
            get { return _scriptSources; }
        }

        /// <summary>启动后自动执行的模块名。空字符串表示没有入口，由业务自己加载脚本。</summary>
        public string EntryModule { get; }

        /// <summary>是否在启动后自动 <c>require</c> <see cref="EntryModule"/>。</summary>
        public bool RunEntryModule { get; }

        /// <summary>
        /// 按项目约定生成默认选项：脚本先走 Addressables（按模块地址同步取 <c>TextAsset</c>），
        /// 取不到再走文件目录兜底。文件目录按优先级依次是
        /// <c>persistentDataPath/GameFramework/Lua</c>（热更）、编辑器里的 <c>Assets/GameFramework/Lua</c>
        /// （工程内脚本源码）、<c>streamingAssetsPath/GameFramework/Lua</c>（随包）。
        /// 首个 <c>require</c> 之前会同步刷新一次 Addressables 远端目录，让热更脚本先生效；
        /// 宿主自己管理热更流程时改用 <see cref="CreateDefault(bool)"/> 传 <c>false</c>。
        /// 入口模块为 <c>Main</c>。启动期冷路径，允许分配目录字符串。
        /// </summary>
        /// <returns>新建的选项实例，由调用方持有；脚本来源随它一起交给虚拟机。</returns>
        public static LuaOptions CreateDefault()
        {
            return CreateDefault(true);
        }

        /// <summary>
        /// 按项目约定生成默认选项，并由调用方决定要不要在启动时刷新远端目录。
        /// <para>
        /// 传 <c>false</c> 适合「先弹更新界面、更新完再进游戏」的宿主：宿主自己先调用
        /// <c>Addressables.UpdateCatalogs</c> 展示下载进度，再安装 Lua 虚拟机；此时本来源只读
        /// 已加载的目录，不会在 <c>require</c> 里再阻塞一次网络。
        /// </para>
        /// </summary>
        /// <param name="updateCatalogs">
        /// true 表示首个 <c>require</c> 之前同步检查并更新 Addressables 远端目录；false 表示跳过。
        /// </param>
        /// <returns>新建的选项实例，由调用方持有；脚本来源随它一起交给虚拟机。</returns>
        public static LuaOptions CreateDefault(bool updateCatalogs)
        {
            List<string> directories = new List<string>(4);
            string persistent = Path.Combine(Application.persistentDataPath, "GameFramework", "Lua");
            directories.Add(persistent);

#if UNITY_EDITOR
            // 编辑器直接读工程里的脚本源码，改完保存就能 require 到，不用先拷进 StreamingAssets。
            // 只加在编辑器里：构建产物里没有 Assets 目录，随包脚本继续从 StreamingAssets 读。
            // 项目脚本放在 Assets/Scripts 下，按脚本名查找时会扫到这里。
            AddDirectory(directories, Path.Combine(Application.dataPath, "GameFramework", "Lua"));
            AddDirectory(directories, Path.Combine(Application.dataPath, "Scripts"));
#endif

            AddDirectory(directories, Path.Combine(Application.streamingAssetsPath, "GameFramework", "Lua"));

            ILuaScriptSource[] sources =
            {
                new AddressablesLuaScriptSource(updateCatalogs),
                new FileLuaScriptSource(directories),
            };

            return new LuaOptions(sources, DefaultEntryModule, true);
        }

        /// <summary>
        /// 把目录追加到搜索列表，跳过重复项。只在启动期调用，属于冷路径，允许拼字符串。
        /// </summary>
        /// <param name="directories">目标列表，不得为 null。</param>
        /// <param name="directory">要追加的目录，不得为 null。</param>
        private static void AddDirectory(List<string> directories, string directory)
        {
            for (int i = 0; i < directories.Count; i++)
            {
                if (string.Equals(directories[i], directory, StringComparison.Ordinal))
                {
                    return;
                }
            }

            directories.Add(directory);
        }
    }
}
