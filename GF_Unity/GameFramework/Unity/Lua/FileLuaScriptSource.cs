using System;
using System.Collections.Generic;
using System.IO;
using GameFramework.Logging;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// 文件来源的 Lua 脚本，位于 Unity 层。按目录顺序在磁盘上找 <c>.lua</c> 文件，适合编辑器、
    /// 随包 StreamingAssets 和热更目录；不经过 Addressables。
    /// <para>
    /// 职责：点分模块名按相对路径查，裸脚本名按文件名建一次索引再查（脚本名与类名一致时就是类名），
    /// 读到字节并剥 BOM。不缓存脚本内容，也不决定目录从哪来——目录由 <c>LuaOptions</c> 在启动期给出。
    /// </para>
    /// <para>
    /// 寿命与分配：目录数组在构造时复制一份，属于启动期长生命；脚本名索引在首次按名字查找时
    /// 扫描目录建一次，只在冷路径发生。<c>require</c> 的路径拼接、存在性检查和文件字节都属于冷路径。
    /// 未命中不分配日志，避免每次兜底都写一条。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用。</para>
    /// </summary>
    public sealed class FileLuaScriptSource : ILuaScriptSource
    {
        /// <summary>按优先级排列的搜索目录。构造时复制，之后只读。</summary>
        private readonly string[] _directories;

        /// <summary>
        /// 裸脚本名 -> 文件路径。首次按名字查找时扫一遍目录建好；同一目录出现同名脚本的记进
        /// <see cref="_scriptNameConflicts" />，不猜路径。
        /// </summary>
        private readonly Dictionary<string, string> _scriptNames;

        /// <summary>同一目录里重名的脚本名。按名字查找时写一次 Warning 并跳过，避免随机命中。</summary>
        private readonly HashSet<string> _scriptNameConflicts;

        /// <summary>扫描时在同一目录里出现多次的名字；全部目录扫完再决定它是不是真的没有唯一来源。</summary>
        private readonly HashSet<string> _duplicatedNames;

        /// <summary>已经报过歧义的脚本名，避免每个实例化都重复写同一条 Warning。</summary>
        private readonly HashSet<string> _reportedConflicts;

        /// <summary>脚本名索引是否已经建好。只建一次。</summary>
        private bool _nameIndexBuilt;

        /// <summary>
        /// 创建文件来源。
        /// </summary>
        /// <param name="directories">
        /// 搜索目录，不得为 null；每项必须非空。本方法复制一份，不持有传入集合。
        /// 顺序即优先级，第一个命中的文件胜出。
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="directories"/> 为 null。</exception>
        /// <exception cref="ArgumentException">列表里有一项是 null 或空白。</exception>
        public FileLuaScriptSource(IReadOnlyList<string> directories)
        {
            if (directories == null)
            {
                throw new ArgumentNullException(nameof(directories));
            }

            _directories = new string[directories.Count];
            for (int i = 0; i < directories.Count; i++)
            {
                string directory = directories[i];
                if (string.IsNullOrWhiteSpace(directory))
                {
                    throw new ArgumentException("Lua 脚本目录不能为空。", nameof(directories));
                }

                _directories[i] = directory;
            }

            _scriptNames = new Dictionary<string, string>(_directories.Length * 8, StringComparer.Ordinal);
            _scriptNameConflicts = new HashSet<string>(StringComparer.Ordinal);
            _duplicatedNames = new HashSet<string>(StringComparer.Ordinal);
            _reportedConflicts = new HashSet<string>(StringComparer.Ordinal);
        }

        /// <summary>来源描述，列出全部搜索目录，用于启动日志。</summary>
        public string Description
        {
            get { return "文件 " + string.Join("; ", _directories); }
        }

        /// <summary>
        /// 按目录顺序查找模块对应的 <c>.lua</c> 文件并读出字节。裸脚本名按文件名索引查找，
        /// 点分模块名按相对路径查找。未命中返回 false 且不写日志；文件存在但读取失败写 Error。
        /// </summary>
        /// <param name="moduleName">Lua 传来的模块名，或检视面板里的裸脚本名，例如 <c>core.Class</c>、<c>Rotator</c>。</param>
        /// <param name="bytes">命中时写入剥除 BOM 后的脚本字节，未命中写 null。</param>
        /// <param name="resolvedName">命中时写入实际文件路径，未命中写 null。</param>
        /// <returns>读到脚本返回 true。</returns>
        public bool TryRead(string moduleName, out byte[] bytes, out string resolvedName)
        {
            bytes = null;
            resolvedName = null;

            if (string.IsNullOrEmpty(moduleName))
            {
                return false;
            }

            if (LuaScriptPath.IsBareScriptName(moduleName))
            {
                return TryReadScriptName(moduleName, out bytes, out resolvedName);
            }

            string relative = LuaScriptPath.ToRelativePath(moduleName);
            string initRelative = LuaScriptPath.ToInitRelativePath(moduleName);

            for (int i = 0; i < _directories.Length; i++)
            {
                if (TryReadFile(_directories[i], relative, out bytes, out resolvedName))
                {
                    return true;
                }

                if (initRelative != null
                    && TryReadFile(_directories[i], initRelative, out bytes, out resolvedName))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 按裸脚本名查找文件。先试各目录根下的「脚本名.lua」，再按目录优先级用「文件名 -> 完整路径」
        /// 索引查找；索引在第一次需要时扫描全部目录建好。同名脚本在同一目录里出现两次时视为歧义，
        /// 写一次 Warning 后跳过，让来源链继续或交给报错。
        /// </summary>
        /// <param name="scriptName">裸脚本名，不得为 null 或空白。</param>
        /// <param name="bytes">命中时写入脚本字节，未命中写 null。</param>
        /// <param name="resolvedName">命中时写入实际文件路径，未命中写 null。</param>
        /// <returns>读到脚本返回 true。</returns>
        private bool TryReadScriptName(string scriptName, out byte[] bytes, out string resolvedName)
        {
            bytes = null;
            resolvedName = null;

            // 先按「目录根下同名文件」直接查一次：框架里的 GF.lua、Main.lua 都在根目录，
            // 这样不必为了它们扫一遍整个项目脚本目录。
            string relative = scriptName + ".lua";
            for (int i = 0; i < _directories.Length; i++)
            {
                if (TryReadFile(_directories[i], relative, out bytes, out resolvedName))
                {
                    return true;
                }
            }

            if (!_nameIndexBuilt)
            {
                BuildNameIndex();
            }

            if (_scriptNameConflicts.Contains(scriptName))
            {
                if (_reportedConflicts.Add(scriptName))
                {
                    Log.Warning("Lua 脚本名 {0} 在同一目录里出现多次，无法按名字定位；请保证脚本名与类名一致且唯一。",
                        scriptName);
                }

                bytes = null;
                resolvedName = null;
                return false;
            }

            string path;
            if (!_scriptNames.TryGetValue(scriptName, out path))
            {
                bytes = null;
                resolvedName = null;
                return false;
            }

            try
            {
                byte[] raw = File.ReadAllBytes(path);
                bytes = LuaScriptPath.StripUtf8Bom(raw);
                resolvedName = LuaScriptPath.ToAssetPath(path);
                return true;
            }
            catch (Exception exception)
            {
                bytes = null;
                resolvedName = null;
                Log.Error("读取 Lua 脚本失败（{0}）：{1}", path, exception.Message);
                return false;
            }
        }

        /// <summary>
        /// 建立裸脚本名索引。按目录顺序扫描，先出现的目录优先；同一目录里重名的名字只记进
        /// 「重复候选」，等全部目录扫完仍没有被唯一提供时才算歧义，这样前面的目录不能命中时
        /// 后面的目录还能补上。目录不存在或不可读时跳过，不影响其它目录。只在首次按名字查找时执行，
        /// 属于冷路径。
        /// </summary>
        private void BuildNameIndex()
        {
            _nameIndexBuilt = true;
            _duplicatedNames.Clear();

            for (int i = 0; i < _directories.Length; i++)
            {
                string directory = _directories[i];
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                string[] files;
                try
                {
                    files = Directory.GetFiles(directory, "*.lua", SearchOption.AllDirectories);
                }
                catch (Exception exception)
                {
                    Log.Warning("扫描 Lua 脚本目录失败（{0}）：{1}", directory, exception.Message);
                    continue;
                }

                Dictionary<string, string> local = new Dictionary<string, string>(files.Length, StringComparer.Ordinal);
                for (int j = 0; j < files.Length; j++)
                {
                    string file = files[j];
                    string scriptName = LuaScriptPath.GetScriptName(file);
                    if (string.IsNullOrEmpty(scriptName)
                        || string.Equals(scriptName, "Init", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string existing;
                    if (local.TryGetValue(scriptName, out existing))
                    {
                        // 同一目录里两个同名脚本：这一层无法判断用哪个，交给后面的目录或最终报歧义。
                        local.Remove(scriptName);
                        _duplicatedNames.Add(scriptName);
                        continue;
                    }

                    local.Add(scriptName, file);
                }

                foreach (KeyValuePair<string, string> pair in local)
                {
                    if (!_scriptNames.ContainsKey(pair.Key))
                    {
                        _scriptNames.Add(pair.Key, LuaScriptPath.ToAssetPath(pair.Value));
                    }
                }
            }

            foreach (string name in _duplicatedNames)
            {
                if (!_scriptNames.ContainsKey(name))
                {
                    _scriptNameConflicts.Add(name);
                }
            }
        }

        /// <summary>
        /// 在指定目录下读一个相对路径。文件不存在返回 false 且不写日志；存在但读失败写 Error。
        /// </summary>
        /// <param name="directory">搜索目录，不得为 null。</param>
        /// <param name="relative">相对路径，不得为 null。</param>
        /// <param name="bytes">命中时写入剥除 BOM 后的字节，未命中写 null。</param>
        /// <param name="resolvedName">命中时写入实际文件路径，未命中写 null。</param>
        /// <returns>读到脚本返回 true。</returns>
        private static bool TryReadFile(string directory, string relative, out byte[] bytes, out string resolvedName)
        {
            bytes = null;
            resolvedName = null;

            string candidate = LuaScriptPath.Combine(directory, relative);
            if (!File.Exists(candidate))
            {
                return false;
            }

            try
            {
                byte[] raw = File.ReadAllBytes(candidate);
                bytes = LuaScriptPath.StripUtf8Bom(raw);
                resolvedName = LuaScriptPath.ToAssetPath(candidate);
                return true;
            }
            catch (Exception exception)
            {
                Log.Error("读取 Lua 脚本失败（{0}）：{1}", candidate, exception.Message);
                return false;
            }
        }

        /// <summary>文件来源不持有资源和句柄，只清空脚本名索引。</summary>
        public void Release()
        {
            _scriptNames.Clear();
            _scriptNameConflicts.Clear();
            _duplicatedNames.Clear();
            _reportedConflicts.Clear();
            _nameIndexBuilt = false;
        }
    }
}
