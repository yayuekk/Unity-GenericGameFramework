using GameFramework.Logging;
using GameFramework.Unity.Host;
using UnityEngine;

namespace GameFramework.XLua
{
    /// <summary>
    /// 游戏启动脚本，位于 XLua 层。挂在首个场景的常驻对象上，是业务侧的显式启动点：
    /// 先确认 Unity 运行时已经装好，再安装 Lua 虚拟机，最后 <c>require</c> 入口模块。
    /// 之后所有业务由 Lua 驱动，C# 只保留框架服务。
    /// <para>
    /// 职责：启动顺序检查、重复实例去重、入口模块执行。不创建 Runtime 模块，也不生成绑定代码。
    /// <see cref="LuaBootstrap"/> 在 <c>AfterSceneLoad</c> 已经自动安装时，本脚本只补一次
    /// <c>require</c>；<c>require</c> 有缓存，入口模块不会执行两次。
    /// </para>
    /// <para>
    /// 寿命与分配：组件随场景对象创建一次，默认 <c>DontDestroyOnLoad</c>；启动检查和日志属于冷路径，
    /// 允许分配。运行期本脚本不参与每拍，不持有任何集合或缓冲。
    /// </para>
    /// <para>线程：只在 Unity 主线程回调，没有锁。</para>
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class AppStart : MonoBehaviour
    {
        /// <summary>当前存活的启动实例，用于场景切换后去重；销毁时清空。</summary>
        private static AppStart _current;

        /// <summary>入口模块名；空字符串表示使用 <see cref="LuaOptions.DefaultEntryModule"/>。</summary>
        [SerializeField]
        [Tooltip("启动后 require 的 Lua 模块名，留空使用 Main。")]
        private string _entryModule = string.Empty;

        /// <summary>是否把启动对象带到后续场景。开启后重复挂载的启动脚本会被销毁。</summary>
        [SerializeField]
        [Tooltip("勾选后本对象跨场景保留。")]
        private bool _persistAcrossScenes = true;

        /// <summary>是否在启动成功时输出一条 Info 日志。</summary>
        [SerializeField]
        [Tooltip("勾选后启动完成时输出一条 Info 日志。")]
        private bool _logBootInfo = true;

        /// <summary>
        /// 去重并决定是否常驻。同一时刻只保留一个启动实例；多出来的对象被销毁，
        /// 避免入口模块和后续全局订阅重复创建。
        /// </summary>
        private void Awake()
        {
            if (_current != null && _current != this)
            {
                Log.Warning("AppStart 已经存在，销毁重复的启动对象。");
                Destroy(gameObject);
                return;
            }

            _current = this;

            if (_persistAcrossScenes)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        /// <summary>
        /// 按「运行时 → Lua 虚拟机 → 入口模块」的顺序启动。运行时装不上时只写 Error 并返回，
        /// 不会在缺少服务的情况下执行 Lua 业务。重复调用不会重复执行入口模块。
        /// </summary>
        private void Start()
        {
            if (!UnityRuntimeBootstrap.IsInstalled)
            {
                Log.Info("AppStart 未检测到 Unity 运行时，尝试安装。");
                UnityRuntimeBootstrap.Install();
            }

            if (!UnityRuntimeBootstrap.IsInstalled)
            {
                Log.Error("AppStart 启动失败：Unity 运行时没有安装成功。");
                return;
            }

            if (!LuaService.IsInitialized)
            {
                LuaBootstrap.Install(LuaOptions.CreateDefault());
            }

            if (!LuaService.IsInitialized)
            {
                Log.Error("AppStart 启动失败：Lua 虚拟机没有安装成功。");
                return;
            }

            string entry = string.IsNullOrWhiteSpace(_entryModule)
                ? LuaOptions.DefaultEntryModule
                : _entryModule.Trim();

            LuaService.Require(entry);

            if (_logBootInfo)
            {
                Log.Info("AppStart 启动完成，入口模块 {0}。", entry);
            }
        }

        /// <summary>实例销毁时清空静态引用，退出播放模式后可以重新启动。</summary>
        private void OnDestroy()
        {
            if (_current == this)
            {
                _current = null;
            }
        }
    }
}
