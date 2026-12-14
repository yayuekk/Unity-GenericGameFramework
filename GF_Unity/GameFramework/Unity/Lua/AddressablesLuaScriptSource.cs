using System;
using System.Collections.Generic;
using GameFramework.Logging;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// Addressables 来源的 Lua 脚本，位于 Unity 层。点分模块路径就是 Addressables 地址，
    /// <c>require 'core.Class'</c> 对应地址 <c>core/Class</c>；裸脚本名（例如 <c>Rotator</c>）按
    /// 「脚本名 -> 地址」索引换算成地址。本类型按地址同步取 <see cref="TextAsset"/>
    /// 并缓存字节，取不到时安静返回，让文件来源兜底。
    /// <para>
    /// 职责：一次 <c>require</c> 对应一次按地址加载；命中后把字节留在内存里，虚拟机关闭时释放。
    /// 只填脚本名（脚本名与类名一致）时，首次查找会按 Lua 标签把所有脚本地址建成索引，
    /// 用文件名定位具体脚本，所以脚本放在哪个子目录都不影响填写；同名脚本不猜，直接报错。
    /// 首次读取前按构造参数同步检查并更新一次远端目录，保证热更后的脚本先于本地包被 <c>require</c> 看到。
    /// 不预加载全部脚本、不决定地址怎么来——地址由编辑器工具
    /// <c>GameFramework/Lua Addressables 配置</c> 写入。
    /// </para>
    /// <para>
    /// 分配：每次命中的脚本字节是冷路径分配，只发生一次（之后走本类型的字典和 Lua 的模块缓存）；
    /// 三张字典和一张集合在构造时创建，脚本名索引在首次按名字查找时填充。同步等待会阻塞主拍，
    /// 只允许在启动期和冷路径调用。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public sealed class AddressablesLuaScriptSource : ILuaScriptSource
    {
        /// <summary>默认能容纳的模块数量。按需扩容也只在冷路径发生。</summary>
        private const int DefaultScriptCapacity = 64;

        /// <summary>地址 -> 脚本字节。命中一次后常驻，避免重复加载同一个 bundle。</summary>
        private readonly Dictionary<string, byte[]> _scripts;

        /// <summary>
        /// 脚本名（= 类名）-> 地址。检视面板只填脚本名，靠这张表按文件名找到具体地址。
        /// 首次按名字查找时建立一次，进程内不再重建；<see cref="Release"/> 时清空。
        /// </summary>
        private readonly Dictionary<string, string> _scriptNames;

        /// <summary>
        /// 同名脚本的候选地址，值是多条地址拼成的一行。脚本名重复时不能猜，直接报错让用户改名。
        /// </summary>
        private readonly Dictionary<string, string> _scriptNameConflicts;

        /// <summary>已经报过歧义的脚本名，避免每个实例化都重复写同一条 Error。</summary>
        private readonly HashSet<string> _reportedConflicts;

        /// <summary>脚本名索引是否已经建好。只建一次，之后的查找只读字典。</summary>
        private bool _nameIndexBuilt;

        /// <summary>是否已经释放。释放后所有读取都返回未命中。</summary>
        private bool _released;

        /// <summary>是否已经尝试过 Addressables 初始化。只试一次，避免每次未命中都阻塞。</summary>
        private bool _initialized;

        /// <summary>
        /// 是否在初始化时拉取一次远端目录。为 true 时先 <c>CheckForCatalogUpdates</c>，
        /// 有新目录就 <c>UpdateCatalogs</c> 同步更新完再读脚本，保证 <c>require</c> 看到的是热更后的版本。
        /// </summary>
        private readonly bool _updateCatalogs;

        /// <summary>Addressables 目录是否可用。初始化失败后本来源整体降级为未命中。</summary>
        private bool _ready;

        /// <summary>
        /// 创建 Addressables 脚本来源，默认在首次读取前同步拉一次远端目录。
        /// 构造只分配字典，不访问 Addressables 目录，也不发网络请求。
        /// </summary>
        public AddressablesLuaScriptSource()
            : this(true)
        {
        }

        /// <summary>
        /// 创建 Addressables 脚本来源，并决定首次读取前要不要刷新远端目录。
        /// 宿主自己管理热更流程（例如先弹更新界面再进游戏）时传 <c>false</c>，
        /// 由宿主在调用 <c>LuaBootstrap.Install</c> 之前完成目录更新。
        /// </summary>
        /// <param name="updateCatalogs">
        /// true 表示首个 <c>require</c> 之前同步检查并更新远端目录；false 表示只读当前已加载的目录。
        /// </param>
        public AddressablesLuaScriptSource(bool updateCatalogs)
        {
            _scripts = new Dictionary<string, byte[]>(DefaultScriptCapacity, StringComparer.Ordinal);
            _scriptNames = new Dictionary<string, string>(DefaultScriptCapacity, StringComparer.Ordinal);
            _scriptNameConflicts = new Dictionary<string, string>(0, StringComparer.Ordinal);
            _reportedConflicts = new HashSet<string>(StringComparer.Ordinal);
            _updateCatalogs = updateCatalogs;
        }

        /// <summary>来源描述，用于启动日志。随构造参数说明是否会在首次读取前刷新远端目录。</summary>
        public string Description
        {
            get
            {
                return _updateCatalogs
                    ? "Addressables（先刷新远端目录，再按脚本名或模块地址同步加载）"
                    : "Addressables（按脚本名或模块地址同步加载）";
            }
        }

        /// <summary>
        /// 按模块名或脚本名读取脚本。裸脚本名先查「脚本名 -> 地址」索引，索引不到再试同名地址；
        /// 点分模块名直接按地址取。地址不存在时返回 false 且不写日志，让下一个来源继续；
        /// 地址存在但资源加载失败时写 Error 并返回 false。
        /// </summary>
        /// <param name="moduleName">Lua 传来的模块名或检视面板里的脚本名，例如 <c>core.Class</c>、<c>Rotator</c>。</param>
        /// <param name="bytes">命中时写入剥除 BOM 后的脚本字节，未命中写 null。</param>
        /// <param name="resolvedName">命中时写入 <c>addressable:模块路径</c>，便于错误栈定位；未命中写 null。</param>
        /// <returns>命中并读到脚本返回 true。</returns>
        public bool TryRead(string moduleName, out byte[] bytes, out string resolvedName)
        {
            bytes = null;
            resolvedName = null;

            if (_released || string.IsNullOrEmpty(moduleName))
            {
                return false;
            }

            if (LuaScriptPath.IsBareScriptName(moduleName))
            {
                string address = ResolveScriptName(moduleName);
                if (address != null)
                {
                    if (TryReadAddress(address, out bytes, out resolvedName))
                    {
                        return true;
                    }
                }
                else if (!_scriptNameConflicts.ContainsKey(moduleName)
                    && TryReadAddress(moduleName, out bytes, out resolvedName))
                {
                    // 索引里没有这个脚本名时仍认「地址就是脚本名」的写法，兼容手工登记的条目。
                    // 名字重复时不能走这条路，否则会随机命中其中一个。
                    return true;
                }

                bytes = null;
                resolvedName = null;
                return false;
            }

            string moduleAddress = LuaScriptPath.ToAddress(moduleName);
            if (TryReadAddress(moduleAddress, out bytes, out resolvedName))
            {
                return true;
            }

            string initAddress = LuaScriptPath.ToInitAddress(moduleName);
            if (initAddress != null && TryReadAddress(initAddress, out bytes, out resolvedName))
            {
                return true;
            }

            bytes = null;
            resolvedName = null;
            return false;
        }

        /// <summary>
        /// 用脚本名在索引里找地址。索引没建时先建一次；名字重复时写一次 Error 并返回 null，
        /// 不猜地址，避免同一个类名在多个目录里时随机命中。
        /// </summary>
        /// <param name="scriptName">裸脚本名，不得为 null 或空白。</param>
        /// <returns>唯一命中时返回地址；没有登记或名字重复时返回 null。</returns>
        private string ResolveScriptName(string scriptName)
        {
            if (!_nameIndexBuilt)
            {
                BuildNameIndex();
            }

            string address;
            if (_scriptNames.TryGetValue(scriptName, out address))
            {
                return address;
            }

            string candidates;
            if (_scriptNameConflicts.TryGetValue(scriptName, out candidates)
                && _reportedConflicts.Add(scriptName))
            {
                Log.Error("Lua 脚本名 {0} 有多个同名脚本（{1}），无法按名字定位。"
                    + "脚本名必须与类名一致且全工程唯一，请改名后再填。", scriptName, candidates);
            }

            return null;
        }

        /// <summary>
        /// 建立「脚本名 -> 地址」索引。优先按 <c>lua.framework</c> / <c>lua.project</c> 两个标签
        /// 查询脚本位置；标签不可用时退回枚举目录定位器的全部键。只在首次按名字查找时执行，
        /// 同步等待 Addressables，属于启动期冷路径。
        /// </summary>
        private void BuildNameIndex()
        {
            _nameIndexBuilt = true;
            if (!EnsureInitialized())
            {
                return;
            }

            bool collected = false;
            AsyncOperationHandle<IList<IResourceLocation>> handle = default;
            try
            {
                object[] labels = { LuaScriptLabels.Framework, LuaScriptLabels.Project };
                handle = Addressables.LoadResourceLocationsAsync(
                    labels, Addressables.MergeMode.Union, typeof(TextAsset));
                IList<IResourceLocation> locations = handle.WaitForCompletion();
                bool succeeded = handle.Status == AsyncOperationStatus.Succeeded;
                if (succeeded && locations != null)
                {
                    for (int i = 0; i < locations.Count; i++)
                    {
                        IResourceLocation location = locations[i];
                        if (location == null)
                        {
                            continue;
                        }

                        AddScriptName(location.PrimaryKey);
                        collected = true;
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Warning("建立 Lua 脚本名索引失败，改按地址直连：{0}", exception.Message);
            }
            finally
            {
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }

            if (collected)
            {
                return;
            }

            // 标签没打上时按定位器的键兜底，至少让「目录/脚本名」这种地址能被文件名命中。
            foreach (IResourceLocator locator in Addressables.ResourceLocators)
            {
                if (locator == null)
                {
                    continue;
                }

                foreach (object key in locator.Keys)
                {
                    string address = key as string;
                    if (string.IsNullOrEmpty(address)
                        || address.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                        || address.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(address, LuaScriptLabels.Framework, StringComparison.Ordinal)
                        || string.Equals(address, LuaScriptLabels.Project, StringComparison.Ordinal))
                    {
                        // 资产路径、标签和 GUID 不是地址；把它们当脚本名会造出假重名。
                        continue;
                    }

                    AddScriptName(address);
                }
            }
        }

        /// <summary>
        /// 把一个地址收进索引。目录入口 <c>Init</c> 不收（那是命名空间入口，不可能是类名）；
        /// 同一个脚本名出现第二个不同地址时移出唯一索引并记下候选，后面按名字查找会报歧义。
        /// </summary>
        /// <param name="address">脚本地址，可为 null 或空白；空值直接跳过。</param>
        private void AddScriptName(string address)
        {
            string scriptName = LuaScriptPath.GetScriptName(address);
            if (string.IsNullOrEmpty(scriptName)
                || string.Equals(scriptName, "Init", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string existingCandidates;
            if (_scriptNameConflicts.TryGetValue(scriptName, out existingCandidates))
            {
                _scriptNameConflicts[scriptName] = existingCandidates + "、" + address;
                return;
            }

            string existingAddress;
            if (!_scriptNames.TryGetValue(scriptName, out existingAddress))
            {
                _scriptNames.Add(scriptName, address);
                return;
            }

            if (string.Equals(existingAddress, address, StringComparison.Ordinal))
            {
                return;
            }

            _scriptNames.Remove(scriptName);
            _scriptNameConflicts.Add(scriptName, existingAddress + "、" + address);
        }

        /// <summary>
        /// 按单个地址读取并缓存脚本。命中缓存直接返回；否则先查目录再同步加载。
        /// </summary>
        /// <param name="address">模块地址，不得为 null 或空字符串。</param>
        /// <param name="bytes">命中时写入脚本字节，未命中写 null。</param>
        /// <param name="resolvedName">命中时写入 <c>addressable:地址</c>，未命中写 null。</param>
        /// <returns>命中并读到脚本返回 true。</returns>
        private bool TryReadAddress(string address, out byte[] bytes, out string resolvedName)
        {
            resolvedName = null;

            byte[] cached;
            if (_scripts.TryGetValue(address, out cached))
            {
                bytes = cached;
                resolvedName = "addressable:" + address;
                return true;
            }

            bytes = null;
            if (!IsAddressable(address))
            {
                return false;
            }

            if (!TryLoad(address, out bytes))
            {
                bytes = null;
                return false;
            }

            _scripts.Add(address, bytes);
            resolvedName = "addressable:" + address;
            return true;
        }

        /// <summary>
        /// 清空缓存的脚本字节。虚拟机拆除时调用一次，重复调用是空操作；
        /// 每次加载的 Addressables 句柄在读完字节后已经释放，这里不需要再释放资源。
        /// </summary>
        public void Release()
        {
            if (_released)
            {
                return;
            }

            _released = true;
            _scripts.Clear();
            _scriptNames.Clear();
            _scriptNameConflicts.Clear();
            _reportedConflicts.Clear();
        }

        /// <summary>
        /// 判断地址是否真的存在于 Addressables 目录里。用目录定位器直接查，不发起加载，
        /// 也不让 Addressables 因为「找不到键」打错误日志；未命中的模块交给下一个来源。
        /// 第一次调用时同步等一次 Addressables 初始化，只有启动期会走到这条路径。
        /// </summary>
        /// <param name="address">模块地址，不得为 null 或空字符串。</param>
        /// <returns>目录里有对应 <see cref="TextAsset"/> 返回 true。</returns>
        private bool IsAddressable(string address)
        {
            if (!EnsureInitialized())
            {
                return false;
            }

            foreach (IResourceLocator locator in Addressables.ResourceLocators)
            {
                if (locator == null)
                {
                    continue;
                }

                IList<IResourceLocation> locations;
                if (locator.Locate(address, typeof(TextAsset), out locations)
                    && locations != null
                    && locations.Count > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 确保 Addressables 目录已经初始化，并按构造参数决定是否先拉一次远端目录。
        /// 初始化句柄是进程级共享操作，这里不释放，让资源系统保持可用；失败时写一次 Warning
        /// 并让来源整体降级为「未命中」。目录刷新失败不影响已加载的本地目录：脚本继续从本地包或文件来源读。
        /// </summary>
        /// <returns>目录可用返回 true。</returns>
        private bool EnsureInitialized()
        {
            if (_initialized)
            {
                return _ready;
            }

            _initialized = true;
            try
            {
                Addressables.InitializeAsync().WaitForCompletion();
                _ready = true;
            }
            catch (Exception exception)
            {
                _ready = false;
                Log.Warning("Addressables 初始化失败，Lua 脚本改走文件来源：{0}", exception.Message);
                return _ready;
            }

            if (_updateCatalogs)
            {
                TryUpdateCatalogs();
            }

            return _ready;
        }

        /// <summary>
        /// 同步检查并更新远端目录，让本进程看到热更后的 Lua 资源。只在一个地方调用：
        /// 首次地址查询之前、启动期冷路径。失败只写 Warning 并保留当前目录，
        /// 因为热更不可用时游戏仍应能用本地包里的脚本起来。
        /// </summary>
        private void TryUpdateCatalogs()
        {
            List<string> catalogs = null;
            try
            {
                AsyncOperationHandle<List<string>> checkHandle = Addressables.CheckForCatalogUpdates(false);
                catalogs = checkHandle.WaitForCompletion();
                bool checkFailed = checkHandle.Status != AsyncOperationStatus.Succeeded;
                string checkError = checkFailed && checkHandle.OperationException != null
                    ? checkHandle.OperationException.Message
                    : null;
                if (checkHandle.IsValid())
                {
                    Addressables.Release(checkHandle);
                }

                if (checkFailed)
                {
                    Log.Warning("检查 Addressables 远端目录失败，Lua 脚本按当前目录加载：{0}",
                        checkError == null ? "未知原因" : checkError);
                    return;
                }
            }
            catch (Exception exception)
            {
                Log.Warning("检查 Addressables 远端目录失败，Lua 脚本按当前目录加载：{0}", exception.Message);
                return;
            }

            if (catalogs == null || catalogs.Count == 0)
            {
                return;
            }

            try
            {
                AsyncOperationHandle<List<IResourceLocator>> updateHandle =
                    Addressables.UpdateCatalogs(catalogs, false);
                updateHandle.WaitForCompletion();
                bool updateFailed = updateHandle.Status != AsyncOperationStatus.Succeeded;
                string updateError = updateFailed && updateHandle.OperationException != null
                    ? updateHandle.OperationException.Message
                    : null;
                if (updateHandle.IsValid())
                {
                    Addressables.Release(updateHandle);
                }

                if (updateFailed)
                {
                    Log.Warning("更新 Addressables 远端目录失败，Lua 脚本按旧目录加载：{0}",
                        updateError == null ? "未知原因" : updateError);
                    return;
                }

                Log.Info("Addressables 远端目录已更新 {0} 个，Lua 脚本以热更版本为准。", catalogs.Count);
            }
            catch (Exception exception)
            {
                Log.Warning("更新 Addressables 远端目录失败，Lua 脚本按旧目录加载：{0}", exception.Message);
            }
        }

        /// <summary>
        /// 同步加载一个 <see cref="TextAsset"/> 并复制出字节。调用前必须已经用
        /// <see cref="IsAddressable"/> 确认地址存在；读完字节立刻释放句柄，不长期持有 bundle 引用。
        /// </summary>
        /// <param name="address">模块地址，不得为 null 或空字符串。</param>
        /// <param name="bytes">成功时写入脚本字节，失败写 null。</param>
        /// <returns>加载并读出字节返回 true。</returns>
        private static bool TryLoad(string address, out byte[] bytes)
        {
            bytes = null;

            AsyncOperationHandle<TextAsset> handle = Addressables.LoadAssetAsync<TextAsset>(address);
            TextAsset asset = handle.WaitForCompletion();
            bool succeeded = handle.Status == AsyncOperationStatus.Succeeded && asset != null;
            string error = null;
            if (!succeeded)
            {
                error = handle.OperationException == null
                    ? "Addressables 返回了空脚本"
                    : handle.OperationException.Message;
            }

            byte[] raw = succeeded ? asset.bytes : null;
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }

            if (!succeeded)
            {
                Log.Error("Addressables 加载 Lua 脚本失败（{0}）：{1}", address, error);
                return false;
            }

            bytes = LuaScriptPath.StripUtf8Bom(raw);
            return true;
        }
    }
}
