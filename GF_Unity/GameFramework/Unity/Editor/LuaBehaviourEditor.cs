using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using GameFramework.Unity.Lua;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace GameFramework.Unity.EditorTools
{
    /// <summary>
    /// <see cref="LuaBehaviour" /> 的检视面板，位于 Unity 编辑器程序集。把绑定按分类分组，每类用对应的控件
    /// 添加、编辑和删除：对象分类是带类型过滤的拖入框，值分类是数字、开关、文本、颜色、向量、曲线和矩形控件。
    /// <para>
    /// 职责：编辑器显示和序列化字段写入。不创建 Lua 实例，不读 Lua 脚本，不修改运行期数据。
    /// 由 Unity 在选中带 <see cref="LuaBehaviour" /> 的对象时创建一次，面板销毁时释放。
    /// </para>
    /// <para>寿命与分配：纯编辑器冷路径；每次重绘的临时字符串和布局开销不进播放器。</para>
    /// <para>线程：只在 Unity 编辑器主线程调用。</para>
    /// </summary>
    [CustomEditor(typeof(LuaBehaviour))]
    internal sealed class LuaBehaviourEditor : Editor
    {
        /// <summary>检视面板里显示的分类顺序。固定长度数组，编辑器启动时分配一次。</summary>
        private static readonly LuaBehaviourBindingCategory[] Categories =
        {
            LuaBehaviourBindingCategory.GameObject,
            LuaBehaviourBindingCategory.Component,
            LuaBehaviourBindingCategory.ScriptableObject,
            LuaBehaviourBindingCategory.Asset,
            LuaBehaviourBindingCategory.Any,
            LuaBehaviourBindingCategory.Int,
            LuaBehaviourBindingCategory.Float,
            LuaBehaviourBindingCategory.Bool,
            LuaBehaviourBindingCategory.String,
            LuaBehaviourBindingCategory.Color,
            LuaBehaviourBindingCategory.Vector2,
            LuaBehaviourBindingCategory.Vector3,
            LuaBehaviourBindingCategory.Vector4,
            LuaBehaviourBindingCategory.Quaternion,
            LuaBehaviourBindingCategory.Curve,
            LuaBehaviourBindingCategory.Rect,
        };

        /// <summary>Lua 脚本名字段。</summary>
        private SerializedProperty _luaScript;

        /// <summary>绑定列表字段。</summary>
        private SerializedProperty _bindings;

        /// <summary>
        /// 本地脚本根目录，按运行期来源链的顺序排列：编辑器源码目录在 <c>Assets/GameFramework/Lua</c>
        /// 和 <c>Assets/Scripts</c>，随包副本在 <c>StreamingAssets</c>。热更脚本走 Addressables 或
        /// <c>persistentDataPath</c>，不在这些目录里。只用于编辑器列脚本和查文件；
        /// 运行期是否命中由脚本来源链决定。
        /// </summary>
        private static readonly string[] SourceRoots =
        {
            LuaScriptLabels.FrameworkRoot,
            "Assets/Scripts",
            LuaScriptLabels.StreamingAssetsRoot,
        };

        /// <summary>脚本来源，决定检视面板显示的状态和「选择…」菜单分组。</summary>
        private enum ModuleOrigin
        {
            /// <summary>本地没有脚本文件，Addressables 配置里也没有条目。可能只存在于远端热更包。</summary>
            Unknown = 0,

            /// <summary>Addressables 条目，按脚本名索引。构建后既进本地包也可能被远端热更目录覆盖。</summary>
            Addressables = 1,

            /// <summary>编辑器源码目录 <c>Assets</c> 下的脚本，只在编辑器里生效。</summary>
            EditorSource = 2,

            /// <summary>随包副本 <c>StreamingAssets</c> 下的脚本，构建后随包，可被热更目录覆盖。</summary>
            PackageCopy = 3,
        }

        /// <summary>
        /// 一个可选的 Lua 脚本。名字直接是脚本名（= 类名），说明文本告诉用户它从哪来。
        /// 由 <see cref="CollectModules" /> 在菜单打开时临时创建，面板不长期持有。
        /// </summary>
        private sealed class ModuleEntry
        {
            /// <summary>脚本名，也是类名，例如 <c>Rotator</c>。</summary>
            public string Name;

            /// <summary>来源说明，例如「地址 sample/Rotator（分组 Lua_Project）」「sample/Rotator.lua」。</summary>
            public string Detail;

            /// <summary>资产路径，用于读取脚本文本检查类名；来源是 Addressables 或本地文件时都有值。</summary>
            public string AssetPath;

            /// <summary>来源分类，决定菜单分组和状态提示措辞。</summary>
            public ModuleOrigin Origin;
        }

        /// <summary>
        /// 组件分类下拉框的按行缓存，下标与绑定条目下标一致。只在源对象变化时重建；
        /// 面板重绘不重复调用 <c>GetComponents</c>，避免鼠标移动时反复分配数组。
        /// 面板销毁时随编辑器对象一起释放。
        /// </summary>
        private ComponentPickerCache[] _pickers = Array.Empty<ComponentPickerCache>();

        /// <summary>Addressables 里带 Lua 标签的脚本缓存；<see cref="_addressablesDirty" /> 为 true 时重建。</summary>
        private List<ModuleEntry> _addressablesModules;

        /// <summary>Addressables 脚本缓存是否过期。配置改动后由 <see cref="OnAddressablesModified" /> 置位。</summary>
        private bool _addressablesDirty = true;

        /// <summary>本地脚本目录里的脚本缓存；<see cref="_localModulesDirty" /> 为 true 时重建。</summary>
        private List<ModuleEntry> _localModules;

        /// <summary>本地脚本缓存是否过期。点「刷新脚本列表」或 Addressables 配置改动后置位。</summary>
        private bool _localModulesDirty = true;

        /// <summary>
        /// 脚本名 -> 声明的类名。建立类继承图时一次填充，选择菜单按它过滤「脚本名 = 类名」的脚本。
        /// 只在编辑器里用，脚本变化后随 <see cref="_classGraphDirty" /> 重建。
        /// </summary>
        private readonly Dictionary<string, string> _scriptClasses =
            new Dictionary<string, string>(64, StringComparer.Ordinal);

        /// <summary>
        /// 类名 -> 父类名。值是 null 表示这个类没有父类（继承 <c>Object</c>）；
        /// 键不存在表示没有读到这个类的声明。判断继承链时缺键不报错，只是不下结论。
        /// </summary>
        private readonly Dictionary<string, string> _classBases =
            new Dictionary<string, string>(64, StringComparer.Ordinal);

        /// <summary>类继承图是否过期。脚本列表刷新、Addressables 改动或面板重新选中对象时置位。</summary>
        private bool _classGraphDirty = true;

        /// <summary>
        /// Lua 行为基类的类名。<c>Assets/GameFramework/Lua/core/Behaviour.lua</c> 里写的是
        /// <c>class('LuaBehaviour')</c>，选择菜单和类名核对都用这个字符串判断继承链终点。
        /// </summary>
        private const string LuaBehaviourClassName = "LuaBehaviour";

        /// <summary>
        /// 类声明匹配。<c>class("Rotator", Base)</c>、<c>class('Rotator')</c>、
        /// <c>class.define("Rotator", ...)</c> 都能抓到类名，第二个参数存在时抓到父类标识符。
        /// 只在编辑器里用。
        /// </summary>
        private static readonly Regex ClassDeclarationPattern = new Regex(
            @"\bclass(?:\.define)?\s*\(\s*[""']([^""']+)[""']\s*(?:,\s*([A-Za-z_][\w.]*))?",
            RegexOptions.CultureInvariant);

        /// <summary>
        /// <c>require</c> 别名匹配：<c>local LuaBehaviour = require 'core.Behaviour'</c> 和
        /// <c>require("core.Behaviour")</c> 两种写法都认。用来把 <c>class('X', LuaBehaviour)</c>
        /// 里的局部变量换算成模块，再换算成模块声明的类名。
        /// </summary>
        private static readonly Regex RequireAliasPattern = new Regex(
            @"\blocal\s+([A-Za-z_]\w*)\s*=\s*require\s*\(?\s*[""']([^""']+)[""']",
            RegexOptions.CultureInvariant);

        /// <summary>上一次做脚本解析的脚本名；与当前输入不同时才重新查 Addressables 和磁盘。</summary>
        private string _resolvedFor;

        /// <summary>上一次解析得到的来源分类。</summary>
        private ModuleOrigin _resolvedOrigin;

        /// <summary>上一次解析得到的说明文本；未命中时说明里写明「可能只在远端热更包」。</summary>
        private string _resolvedDetail;

        /// <summary>
        /// 上一次从脚本文本里读到的类名；null 表示没有读到（找不到脚本或脚本没写 <c>class(...)</c>）。
        /// 只在 <see cref="_resolvedFor" /> 变化或资产变化时重读，重绘不访问磁盘。
        /// </summary>
        private string _resolvedClassName;

        /// <summary>
        /// 选中对象时缓存序列化字段，后续重绘直接复用；同时丢掉上一个对象留下的组件缓存，
        /// 并盯上 Addressables 配置改动。
        /// </summary>
        private void OnEnable()
        {
            _luaScript = serializedObject.FindProperty("_luaScript");
            _bindings = serializedObject.FindProperty("_bindings");
            _pickers = Array.Empty<ComponentPickerCache>();
            _addressablesDirty = true;
            _localModulesDirty = true;
            _classGraphDirty = true;
            AddressableAssetSettings.OnModificationGlobal += OnAddressablesModified;
        }

        /// <summary>面板销毁时解除 Addressables 事件订阅，避免编辑器里残留引用。</summary>
        private void OnDisable()
        {
            AddressableAssetSettings.OnModificationGlobal -= OnAddressablesModified;
        }

        /// <summary>Addressables 配置改了（增删条目、改标签、改分组）就把脚本缓存标记为过期。</summary>
        /// <param name="settings">发生改动的配置对象，本方法不使用。</param>
        /// <param name="modificationEvent">改动类型，本方法不使用。</param>
        /// <param name="eventData">改动数据，本方法不使用。</param>
        private void OnAddressablesModified(
            AddressableAssetSettings settings,
            AddressableAssetSettings.ModificationEvent modificationEvent,
            object eventData)
        {
            _addressablesDirty = true;
            _localModulesDirty = true;
            _classGraphDirty = true;
            _resolvedFor = null;
        }

        /// <summary>
        /// 绘制脚本名字段和按分类分组的绑定列表。先应用上一次的改动，写完后再提交，
        /// 删除和添加都在同一帧内完成。
        /// </summary>
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawModuleField();

            string scriptName = _luaScript.stringValue;
            if (string.IsNullOrWhiteSpace(scriptName))
            {
                EditorGUILayout.HelpBox("留空时组件不创建 Lua 实例，只保留绑定数据。", MessageType.Info);
            }
            else if (!IsModulePathValid(scriptName))
            {
                EditorGUILayout.HelpBox(GetModulePathHint(scriptName), MessageType.Warning);
            }
            else
            {
                DrawModuleSource(scriptName);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("绑定数据", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Lua 侧继承 core.Behaviour，用 self:Get(\"key\") 取值；对象分类拖入引用，组件分类拖入后在右侧下拉框里选具体组件，"
                + "数字、文本、颜色、向量和曲线直接填写。同一键有多条时取最靠前的一条。",
                MessageType.None);

            for (int i = 0; i < Categories.Length; i++)
            {
                DrawCategory(Categories[i]);
            }

            DrawValidation();

            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>
        /// 判断脚本名是否符合要求：只有名字，不带目录分隔符、点号或 <c>.lua</c> 后缀，没有首尾空白。
        /// 名字同时是类名，运行期按文件名查找，所以不接受的写法在这里直接拦下。
        /// </summary>
        /// <param name="scriptName">检视面板里填的脚本名，不得为 null。</param>
        /// <returns>写法正确时返回 true。</returns>
        private static bool IsModulePathValid(string scriptName)
        {
            if (string.IsNullOrEmpty(scriptName) || scriptName.Trim().Length != scriptName.Length)
            {
                return false;
            }

            return LuaScriptPath.IsBareScriptName(scriptName);
        }

        /// <summary>
        /// 绘制脚本名输入框和「选择…」按钮。按钮点开时现扫 Addressables 条目和脚本目录，
        /// 列出可用的脚本名，免得手写名字和实际文件对不上。
        /// </summary>
        private void DrawModuleField()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(
                _luaScript,
                new GUIContent("Lua 脚本", "脚本名，同时是类名，例如 Rotator。只填名字，不带目录和 .lua。"),
                GUILayout.MinWidth(96f));
            if (GUILayout.Button(new GUIContent("选择…", "列出 Addressables 条目和本地脚本里的脚本名"), GUILayout.Width(56f)))
            {
                ShowModuleMenu();
            }

            EditorGUILayout.EndHorizontal();
        }

        /// <summary>
        /// 显示脚本来源并核对类名。Addressables 命中时最优先说明——热更脚本从远端包来，本地没有文件是正常状态；
        /// 三处都查不到时只给 Info 提示，不报警告：脚本可能只存在于远端热更包，编辑器在离线状态看不到。
        /// 解析到脚本文本时先核对 <c>class(...)</c> 的第一个参数与脚本名，再核对继承链上有没有
        /// <c>LuaBehaviour</c>；两项不一致各给一条 Warning。结果按脚本名缓存，重绘不访问磁盘。
        /// </summary>
        /// <param name="scriptName">已通过写法检查的脚本名，不得为 null。</param>
        private void DrawModuleSource(string scriptName)
        {
            ResolveModule(scriptName);

            switch (_resolvedOrigin)
            {
                case ModuleOrigin.Addressables:
                    EditorGUILayout.HelpBox(
                        "运行期来源：Addressables（" + _resolvedDetail + "）。按脚本名索引到地址，"
                        + "构建后打进本地包或热更包，远端目录更新后以热更包为准。",
                        MessageType.None);
                    break;
                case ModuleOrigin.EditorSource:
                    EditorGUILayout.HelpBox(
                        "运行期来源：编辑器源码（" + _resolvedDetail + "）。只有编辑器播放模式直接读这里，"
                        + "构建后要登记进 Addressables，热更才能更新它。",
                        MessageType.None);
                    break;
                case ModuleOrigin.PackageCopy:
                    EditorGUILayout.HelpBox(
                        "运行期来源：随包副本（" + _resolvedDetail + "）。热更目录和 Addressables 都没命中时才会读它。",
                        MessageType.None);
                    break;
                default:
                    EditorGUILayout.HelpBox(
                        "本地 Addressables 配置和脚本目录里都没有 " + scriptName + "。"
                        + "如果这个脚本只在远端热更包里（内容更新新增的脚本），可以忽略本条；"
                        + "否则点「选择…」从列表里挑，或先用 GameFramework/Lua Addressables 配置 登记脚本。",
                        MessageType.Info);
                    break;
            }

            if (string.IsNullOrEmpty(_resolvedClassName))
            {
                return;
            }

            if (!string.Equals(_resolvedClassName, scriptName, StringComparison.Ordinal))
            {
                EditorGUILayout.HelpBox(
                    "脚本名与类名不一致：这里填 " + scriptName + "，脚本里 class(...) 声明的类是 "
                    + _resolvedClassName + "。LuaBehaviour 要求脚本名与类名一致，"
                    + "请把文件改名或改 class(...) 的第一个参数，否则运行期不会创建实例。",
                    MessageType.Warning);
                return;
            }

            bool isBehaviour;
            if (TryCheckBehaviourClass(_resolvedClassName, out isBehaviour) && !isBehaviour)
            {
                EditorGUILayout.HelpBox(
                    "脚本 " + scriptName + " 的类没有继承 LuaBehaviour（core.Behaviour），"
                    + "挂到 LuaBehaviour 上不会收到 Awake / OnEnable / Start / Update 等生命周期回调。"
                    + "行为脚本请写成 class('" + scriptName + "', LuaBehaviour)。",
                    MessageType.Warning);
            }
        }

        /// <summary>
        /// 弹出脚本菜单。按来源分成「Addressables（热更）」「编辑器源码」「随包副本」三组，
        /// 列出的都是脚本名（= 类名），当前填的名字打勾。每次点开重新取一次列表，属于编辑器冷路径。
        /// 选中后写入序列化字段并立即提交，场景或预制体随即标记为已修改。
        /// </summary>
        private void ShowModuleMenu()
        {
            List<ModuleEntry> modules = new List<ModuleEntry>(96);
            CollectModules(modules);
            modules.Sort(CompareModuleEntry);

            GenericMenu menu = new GenericMenu();
            if (modules.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent(
                    "没有找到继承 LuaBehaviour 的脚本：脚本里要写 class('X', LuaBehaviour)，且 X 与文件名一致"));
            }
            else
            {
                string current = _luaScript.stringValue;
                ModuleOrigin lastOrigin = (ModuleOrigin)(-1);
                for (int i = 0; i < modules.Count; i++)
                {
                    ModuleEntry entry = modules[i];
                    if (entry.Origin != lastOrigin)
                    {
                        lastOrigin = entry.Origin;
                        menu.AddDisabledItem(new GUIContent(GetOriginHeader(entry.Origin)));
                    }

                    string scriptName = entry.Name;
                    string label = string.IsNullOrEmpty(entry.Detail)
                        ? scriptName
                        : scriptName + "    " + entry.Detail;
                    menu.AddItem(
                        new GUIContent(label),
                        string.Equals(scriptName, current, StringComparison.Ordinal),
                        () =>
                        {
                            _luaScript.stringValue = scriptName;
                            serializedObject.ApplyModifiedProperties();
                        });
                }
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("刷新脚本列表"), false, () =>
            {
                _addressablesDirty = true;
                _localModulesDirty = true;
                _classGraphDirty = true;
                _resolvedFor = null;
                EditorApplication.delayCall += ShowModuleMenu;
            });

            menu.ShowAsContext();
        }

        /// <summary>菜单分组标题，让用户一眼看出哪些脚本来自热更包。</summary>
        /// <param name="origin">来源分类。</param>
        /// <returns>分组标题文本。</returns>
        private static string GetOriginHeader(ModuleOrigin origin)
        {
            switch (origin)
            {
                case ModuleOrigin.Addressables:
                    return "Addressables（构建后可热更）";
                case ModuleOrigin.EditorSource:
                    return "编辑器源码（仅播放模式生效）";
                default:
                    return "随包副本（StreamingAssets）";
            }
        }

        /// <summary>菜单排序：先 Addressables，再编辑器源码，最后随包副本；同组按脚本名。</summary>
        /// <param name="left">左项，不得为 null。</param>
        /// <param name="right">右项，不得为 null。</param>
        /// <returns>比较结果。</returns>
        private static int CompareModuleEntry(ModuleEntry left, ModuleEntry right)
        {
            int byOrigin = ((int)left.Origin).CompareTo((int)right.Origin);
            return byOrigin != 0
                ? byOrigin
                : string.CompareOrdinal(left.Name, right.Name);
        }

        /// <summary>
        /// 收集可选的脚本：先取 Addressables 里带 Lua 标签的条目（地址取最后一段当脚本名），
        /// 再补本地脚本目录里没有登记的文件；只保留类名与脚本名一致、且继承 <c>LuaBehaviour</c> 的脚本，
        /// 工具模块和 UI 视图这类非行为脚本不出现在菜单里。同名脚本以 Addressables 为准，只保留一条。
        /// 只在菜单打开时调用。
        /// </summary>
        /// <param name="modules">收集目标，不得为 null；调用方负责容量和排序。</param>
        private void CollectModules(List<ModuleEntry> modules)
        {
            EnsureClassGraph();

            List<ModuleEntry> addressables = GetAddressableModules();
            for (int i = 0; i < addressables.Count; i++)
            {
                if (IsSelectableBehaviourScript(addressables[i].Name))
                {
                    modules.Add(addressables[i]);
                }
            }

            List<ModuleEntry> local = GetLocalModules();
            for (int i = 0; i < local.Count; i++)
            {
                if (IsSelectableBehaviourScript(local[i].Name) && !ContainsModule(modules, local[i].Name))
                {
                    modules.Add(local[i]);
                }
            }
        }

        /// <summary>
        /// 从本地脚本目录收集脚本名。目录顺序与运行期文件来源一致，先出现的胜出；
        /// 同一目录里重名的脚本只列一次，名字仍按第一条。结果缓存到
        /// <see cref="_localModules" />，点「刷新脚本列表」或 Addressables 配置改动后重建。
        /// </summary>
        /// <returns>脚本列表，元素由本面板持有；调用方不得修改。</returns>
        private List<ModuleEntry> GetLocalModules()
        {
            if (!_localModulesDirty && _localModules != null)
            {
                return _localModules;
            }

            _localModulesDirty = false;
            List<ModuleEntry> modules = new List<ModuleEntry>(64);

            for (int i = 0; i < SourceRoots.Length; i++)
            {
                string root = SourceRoots[i];
                if (!Directory.Exists(root))
                {
                    continue;
                }

                ModuleOrigin origin = string.Equals(root, LuaScriptLabels.StreamingAssetsRoot, StringComparison.Ordinal)
                    ? ModuleOrigin.PackageCopy
                    : ModuleOrigin.EditorSource;

                string[] files;
                try
                {
                    files = Directory.GetFiles(root, "*.lua", SearchOption.AllDirectories);
                }
                catch (Exception)
                {
                    continue;
                }

                for (int j = 0; j < files.Length; j++)
                {
                    string name = LuaScriptPath.GetScriptName(files[j]);
                    if (string.IsNullOrEmpty(name)
                        || string.Equals(name, "Init", StringComparison.OrdinalIgnoreCase)
                        || ContainsModule(modules, name))
                    {
                        continue;
                    }

                    modules.Add(new ModuleEntry
                    {
                        Name = name,
                        Detail = ToRelativePath(root, files[j]),
                        AssetPath = LuaScriptPath.ToAssetPath(files[j]),
                        Origin = origin,
                    });
                }
            }

            _localModules = modules;
            return modules;
        }

        /// <summary>把脚本文件路径换算成相对脚本根目录的路径，用于菜单里的来源说明。</summary>
        /// <param name="root">脚本根目录，不得为 null。</param>
        /// <param name="file">脚本文件路径，不得为 null。</param>
        /// <returns>正斜杠、不带根目录前缀的相对路径。</returns>
        private static string ToRelativePath(string root, string file)
        {
            string relative = file.Replace('\\', '/');
            string normalizedRoot = root.Replace('\\', '/');
            if (relative.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                relative = relative.Substring(normalizedRoot.Length);
            }

            return relative.TrimStart('/');
        }

        /// <summary>判断收集结果里是否已经有同名脚本，避免 Addressables 条目被本地文件重复列出。</summary>
        /// <param name="modules">已收集的脚本，不得为 null。</param>
        /// <param name="name">要查的脚本名，不得为 null。</param>
        /// <returns>已存在返回 true。</returns>
        private static bool ContainsModule(List<ModuleEntry> modules, string name)
        {
            for (int i = 0; i < modules.Count; i++)
            {
                if (string.Equals(modules[i].Name, name, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 建立 Lua 类继承图。读一遍 Addressables 条目和本地脚本目录里的脚本，记下每个脚本声明的类名
        /// 和每个类的父类名，用来判断某个脚本是不是继承 <c>LuaBehaviour</c>。只在编辑器冷路径执行，
        /// 结果缓存到 <see cref="_scriptClasses" /> / <see cref="_classBases" />，
        /// <see cref="_classGraphDirty" /> 置位后重建。
        /// </summary>
        private void EnsureClassGraph()
        {
            if (!_classGraphDirty)
            {
                return;
            }

            _classGraphDirty = false;
            _scriptClasses.Clear();
            _classBases.Clear();

            List<ClassDeclarationInfo> declarations = new List<ClassDeclarationInfo>(64);
            HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
            CollectClassDeclarations(GetAddressableModules(), visited, declarations);
            CollectClassDeclarations(GetLocalModules(), visited, declarations);

            // 第一遍只知道每个文件声明了什么类；第二遍才能把父类别名换算成类名，
            // 因为父类别名指向的模块可能排在后面才被读到。
            for (int i = 0; i < declarations.Count; i++)
            {
                ClassDeclarationInfo declaration = declarations[i];
                string baseName = ResolveClassName(declaration.BaseIdentifier, declaration.Aliases);
                _classBases[declaration.ClassName] = baseName;
            }
        }

        /// <summary>
        /// 读一批脚本文件，把类声明和 <c>require</c> 别名收进待解析列表。同一个脚本名只读一次，
        /// Addressables 和本地目录都有的脚本取先出现的那份。读不到文件或没有 <c>class(...)</c> 的脚本
        /// 只登记脚本名，不登记类名——这样的脚本不会出现在选择菜单里。
        /// </summary>
        /// <param name="entries">脚本列表，不得为 null；元素可以为 null。</param>
        /// <param name="visited">已经读过的脚本名，不得为 null；本方法往里添加。</param>
        /// <param name="declarations">类声明收集目标，不得为 null。</param>
        private void CollectClassDeclarations(
            List<ModuleEntry> entries,
            HashSet<string> visited,
            List<ClassDeclarationInfo> declarations)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                ModuleEntry entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.AssetPath) || !visited.Add(entry.Name))
                {
                    continue;
                }

                string text;
                try
                {
                    if (!File.Exists(entry.AssetPath))
                    {
                        continue;
                    }

                    text = File.ReadAllText(entry.AssetPath);
                }
                catch (Exception)
                {
                    continue;
                }

                Match declaration = ClassDeclarationPattern.Match(text);
                if (!declaration.Success)
                {
                    continue;
                }

                string className = declaration.Groups[1].Value;
                _scriptClasses[entry.Name] = className;

                Dictionary<string, string> aliases = new Dictionary<string, string>(8, StringComparer.Ordinal);
                for (Match alias = RequireAliasPattern.Match(text); alias.Success; alias = alias.NextMatch())
                {
                    aliases[alias.Groups[1].Value] = alias.Groups[2].Value;
                }

                declarations.Add(new ClassDeclarationInfo
                {
                    ClassName = className,
                    BaseIdentifier = declaration.Groups[2].Success ? declaration.Groups[2].Value : null,
                    Aliases = aliases,
                });
            }
        }

        /// <summary>
        /// 把父类标识符换算成类名。标识符是本文件 <c>require</c> 出来的别名时，先换算成模块名，
        /// 再取模块最后一段当脚本名、查那个脚本声明的类名；不是别名时按类名处理，带点号取最后一段。
        /// 换算不出来返回 null，调用方按「没有父类」处理——宁可漏选，也不把非行为脚本列进菜单。
        /// </summary>
        /// <param name="identifier">父类标识符，可为 null。</param>
        /// <param name="aliases">本文件的 <c>require</c> 别名，可为 null。</param>
        /// <returns>父类名；无法换算时返回 null。</returns>
        private string ResolveClassName(string identifier, Dictionary<string, string> aliases)
        {
            if (string.IsNullOrEmpty(identifier))
            {
                return null;
            }

            string module;
            if (aliases != null && aliases.TryGetValue(identifier, out module))
            {
                string scriptName = LuaScriptPath.GetScriptName(module);
                string className;
                if (string.IsNullOrEmpty(scriptName) || !_scriptClasses.TryGetValue(scriptName, out className))
                {
                    return null;
                }

                return className;
            }

            int dot = identifier.LastIndexOf('.');
            return dot >= 0 && dot + 1 < identifier.Length
                ? identifier.Substring(dot + 1)
                : identifier;
        }

        /// <summary>
        /// 判断脚本能不能出现在选择菜单里：读到类声明、类名与脚本名逐字一致，并且继承链能走到
        /// <c>LuaBehaviour</c>。读不到声明的脚本（纯工具模块、远端才有内容的脚本）不列出来，
        /// 避免让用户选到没有生命周期回调的脚本。只在菜单打开时调用。
        /// </summary>
        /// <param name="scriptName">脚本名，不得为 null。</param>
        /// <returns>可以选返回 true。</returns>
        private bool IsSelectableBehaviourScript(string scriptName)
        {
            string className;
            if (!_scriptClasses.TryGetValue(scriptName, out className)
                || !string.Equals(className, scriptName, StringComparison.Ordinal))
            {
                return false;
            }

            bool isBehaviour;
            return TryCheckBehaviourClass(className, out isBehaviour) && isBehaviour;
        }

        /// <summary>
        /// 沿父类链判断一个类是不是 <c>LuaBehaviour</c> 的子孙。链上出现读不到声明的类时返回 false
        /// 并把 <paramref name="isBehaviour" /> 留在 false，调用方据此区分「确定不是」和「无法判断」。
        /// 每层只看一个父类，最多走 32 层，脚本把继承写成环也不会死循环。
        /// </summary>
        /// <param name="className">起点类名，不得为 null。</param>
        /// <param name="isBehaviour">输出：确定继承 <c>LuaBehaviour</c> 时为 true。</param>
        /// <returns>整条链都读到声明时返回 true；中途缺声明返回 false。</returns>
        private bool TryCheckBehaviourClass(string className, out bool isBehaviour)
        {
            isBehaviour = false;
            string current = className;

            for (int depth = 0; depth < 32; depth++)
            {
                if (string.Equals(current, LuaBehaviourClassName, StringComparison.Ordinal))
                {
                    isBehaviour = true;
                    return true;
                }

                string baseName;
                if (!_classBases.TryGetValue(current, out baseName))
                {
                    return false;
                }

                if (string.IsNullOrEmpty(baseName))
                {
                    return true;
                }

                current = baseName;
            }

            return false;
        }

        /// <summary>
        /// 取脚本声明的类名。优先用类继承图里的结果（已经读过全部脚本），读不到再单独读这个文件的资产。
        /// 只在脚本名变化后调用一次，属于编辑器冷路径。
        /// </summary>
        /// <param name="scriptName">脚本名，不得为 null。</param>
        /// <param name="assetPath">脚本资产路径，可为 null 或空。</param>
        /// <returns>声明的类名；读不到时返回 null。</returns>
        private string GetDeclaredClassName(string scriptName, string assetPath)
        {
            EnsureClassGraph();

            string className;
            if (_scriptClasses.TryGetValue(scriptName, out className))
            {
                return className;
            }

            return ReadDeclaredClassName(assetPath);
        }

        /// <summary>
        /// 一个脚本文件里读到的类声明和 <c>require</c> 别名，只在建立类继承图时临时创建。
        /// </summary>
        private sealed class ClassDeclarationInfo
        {
            /// <summary>脚本里声明的类名，例如 <c>Rotator</c>。</summary>
            public string ClassName;

            /// <summary>父类标识符，例如 <c>LuaBehaviour</c>；没有第二个参数时为 null。</summary>
            public string BaseIdentifier;

            /// <summary>本文件里 <c>require</c> 出来的局部别名，局部变量名 -> 模块名。</summary>
            public Dictionary<string, string> Aliases;
        }

        /// <summary>
        /// 取 Addressables 里带 Lua 标签的条目，把地址最后一段换成脚本名。缓存到
        /// <see cref="_addressablesModules" />，配置改动时由事件置为过期。
        /// 配置不存在时返回空列表——工程还没启用 Addressables 属于正常情况。
        /// </summary>
        /// <returns>脚本列表，元素由本面板持有；调用方不得修改。</returns>
        private List<ModuleEntry> GetAddressableModules()
        {
            if (!_addressablesDirty && _addressablesModules != null)
            {
                return _addressablesModules;
            }

            _addressablesDirty = false;
            List<ModuleEntry> modules = new List<ModuleEntry>(64);
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings != null && settings.groups != null)
            {
                for (int i = 0; i < settings.groups.Count; i++)
                {
                    AddressableAssetGroup group = settings.groups[i];
                    if (group == null || group.entries == null)
                    {
                        continue;
                    }

                    foreach (AddressableAssetEntry entry in group.entries)
                    {
                        if (entry == null || !IsLuaLabeled(entry))
                        {
                            continue;
                        }

                        string name = LuaScriptPath.GetScriptName(entry.address);
                        if (string.IsNullOrEmpty(name)
                            || string.Equals(name, "Init", StringComparison.OrdinalIgnoreCase)
                            || ContainsModule(modules, name))
                        {
                            continue;
                        }

                        modules.Add(new ModuleEntry
                        {
                            Name = name,
                            Detail = "地址 " + entry.address + "（分组 " + group.Name + "）",
                            AssetPath = entry.AssetPath,
                            Origin = ModuleOrigin.Addressables,
                        });
                    }
                }
            }

            _addressablesModules = modules;
            return modules;
        }

        /// <summary>判断条目是否带 Lua 脚本标签；只认框架和项目两个标签，避免把其它资源列成脚本。</summary>
        /// <param name="entry">Addressables 条目，不得为 null。</param>
        /// <returns>是 Lua 脚本条目返回 true。</returns>
        private static bool IsLuaLabeled(AddressableAssetEntry entry)
        {
            HashSet<string> labels = entry.labels;
            if (labels == null)
            {
                return false;
            }

            return labels.Contains(LuaScriptLabels.Framework) || labels.Contains(LuaScriptLabels.Project);
        }

        /// <summary>
        /// 解析脚本来源，结果写进 <see cref="_resolvedOrigin" /> / <see cref="_resolvedDetail" /> /
        /// <see cref="_resolvedClassName" /> 并按脚本名缓存。顺序与运行期来源链一致：
        /// Addressables 优先，其次编辑器源码，最后随包副本。
        /// 只读一次脚本文本核对类名，重绘不访问磁盘。
        /// </summary>
        /// <param name="scriptName">脚本名，不得为 null。</param>
        private void ResolveModule(string scriptName)
        {
            if (string.Equals(_resolvedFor, scriptName, StringComparison.Ordinal))
            {
                return;
            }

            _resolvedFor = scriptName;
            _resolvedOrigin = ModuleOrigin.Unknown;
            _resolvedDetail = null;
            _resolvedClassName = null;

            List<ModuleEntry> addressables = GetAddressableModules();
            for (int i = 0; i < addressables.Count; i++)
            {
                ModuleEntry entry = addressables[i];
                if (!string.Equals(entry.Name, scriptName, StringComparison.Ordinal))
                {
                    continue;
                }

                _resolvedOrigin = ModuleOrigin.Addressables;
                _resolvedDetail = entry.Detail;
                _resolvedClassName = GetDeclaredClassName(scriptName, entry.AssetPath);
                return;
            }

            List<ModuleEntry> local = GetLocalModules();
            for (int i = 0; i < local.Count; i++)
            {
                ModuleEntry entry = local[i];
                if (!string.Equals(entry.Name, scriptName, StringComparison.Ordinal))
                {
                    continue;
                }

                _resolvedOrigin = entry.Origin;
                _resolvedDetail = entry.Detail;
                _resolvedClassName = GetDeclaredClassName(scriptName, entry.AssetPath);
                return;
            }
        }

        /// <summary>
        /// 从脚本文本里读 <c>class("X", ...)</c> 的第一个参数，用来核对脚本名与类名是否一致。
        /// 找不到资产、读不到文本或脚本没写 <c>class(</c> 时返回 null（不做断言）。
        /// 只在脚本名变化后调用一次，属于编辑器冷路径，允许分配。
        /// </summary>
        /// <param name="assetPath">资产路径，可为 null 或空。</param>
        /// <returns>声明的类名；读不到时返回 null。</returns>
        private static string ReadDeclaredClassName(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return null;
            }

            try
            {
                if (!File.Exists(assetPath))
                {
                    return null;
                }

                string text = File.ReadAllText(assetPath);
                Match match = ClassDeclarationPattern.Match(text);
                return match.Success ? match.Groups[1].Value : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 给出脚本名写法问题的具体提示。脚本名同时是类名，所以提示统一指向「只填名字」。
        /// 只在检视面板显示，属于编辑器冷路径。
        /// </summary>
        /// <param name="scriptName">检视面板里填的脚本名，不得为 null。</param>
        /// <returns>提示文本。</returns>
        private static string GetModulePathHint(string scriptName)
        {
            if (scriptName.Trim().Length != scriptName.Length)
            {
                return "脚本名首尾不能有空格。正确写法例如 Rotator。";
            }

            if (scriptName.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                || scriptName.IndexOf('/') >= 0
                || scriptName.IndexOf('\\') >= 0)
            {
                return "这里只填脚本名（= 类名），不是文件路径：不要带目录分隔符，也不要带 .lua 后缀。"
                    + "例如 Assets/Scripts/sample/Rotator.lua 在这里填 Rotator。";
            }

            return "这里只填脚本名（= 类名），不要带点号，例如 Rotator。"
                + "脚本放在哪个目录由 Addressables 或脚本来源决定，不需要写进这个名字。";
        }

        /// <summary>
        /// 绘制一个分类：标题、该类全部条目和「添加」按钮。删除在下一次重绘时生效，
        /// 避免遍历数组时改长度。
        /// </summary>
        /// <param name="category">要绘制的分类。</param>
        private void DrawCategory(LuaBehaviourBindingCategory category)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(GetCategoryLabel(category), EditorStyles.miniBoldLabel);

            int removeIndex = -1;
            for (int i = 0; i < _bindings.arraySize; i++)
            {
                SerializedProperty element = _bindings.GetArrayElementAtIndex(i);
                SerializedProperty categoryProperty = element.FindPropertyRelative("_category");
                if (categoryProperty.enumValueIndex != (int)category)
                {
                    continue;
                }

                DrawEntry(element, category, i, ref removeIndex);
            }

            if (removeIndex >= 0)
            {
                _bindings.DeleteArrayElementAtIndex(removeIndex);
            }

            if (GUILayout.Button("添加 " + GetCategoryLabel(category) + " 绑定"))
            {
                AddBinding(category);
            }
        }

        /// <summary>
        /// 绘制一条绑定：键输入框、按分类决定的值控件和删除按钮。标量和文本排在同一行，
        /// 组件、颜色、向量、四元数、曲线和矩形排成两行，避免把编辑框挤窄。
        /// 删除只记录下标，由调用方在遍历结束后执行。
        /// </summary>
        /// <param name="element">绑定条目的序列化属性。</param>
        /// <param name="category">条目所属分类，决定值控件和拖入过滤类型。</param>
        /// <param name="index">条目在列表里的下标。</param>
        /// <param name="removeIndex">要删除的下标，记录后由调用方删除。</param>
        private void DrawEntry(
            SerializedProperty element,
            LuaBehaviourBindingCategory category,
            int index,
            ref int removeIndex)
        {
            SerializedProperty keyProperty = element.FindPropertyRelative("_key");

            if (IsComposite(category))
            {
                EditorGUILayout.BeginVertical();
                EditorGUILayout.BeginHorizontal();
                keyProperty.stringValue = EditorGUILayout.TextField(keyProperty.stringValue, GUILayout.MinWidth(96f));
                if (GUILayout.Button("移除", GUILayout.Width(48f)))
                {
                    removeIndex = index;
                }

                EditorGUILayout.EndHorizontal();
                DrawValue(element, category, index);
                EditorGUILayout.EndVertical();
                return;
            }

            EditorGUILayout.BeginHorizontal();
            keyProperty.stringValue = EditorGUILayout.TextField(keyProperty.stringValue, GUILayout.MinWidth(96f));
            DrawValue(element, category, index);
            if (GUILayout.Button("移除", GUILayout.Width(48f)))
            {
                removeIndex = index;
            }

            EditorGUILayout.EndHorizontal();
        }

        /// <summary>
        /// 按分类绘制值控件，并写回对应的序列化字段。对象分类使用带类型过滤的对象框；
        /// 组件分类额外给一个组件下拉框；值分类使用各自的编辑器控件；四元数按 x / y / z / w 填写。
        /// </summary>
        /// <param name="element">绑定条目的序列化属性。</param>
        /// <param name="category">条目所属分类。</param>
        /// <param name="index">条目在列表里的下标，组件下拉框按它缓存。</param>
        private void DrawValue(SerializedProperty element, LuaBehaviourBindingCategory category, int index)
        {
            switch (category)
            {
                case LuaBehaviourBindingCategory.Int:
                {
                    SerializedProperty property = element.FindPropertyRelative("_intValue");
                    property.intValue = EditorGUILayout.IntField(property.intValue, GUILayout.MinWidth(64f));
                    return;
                }

                case LuaBehaviourBindingCategory.Float:
                {
                    SerializedProperty property = element.FindPropertyRelative("_floatValue");
                    property.floatValue = EditorGUILayout.FloatField(property.floatValue, GUILayout.MinWidth(64f));
                    return;
                }

                case LuaBehaviourBindingCategory.Bool:
                {
                    SerializedProperty property = element.FindPropertyRelative("_boolValue");
                    property.boolValue = EditorGUILayout.Toggle(property.boolValue, GUILayout.Width(16f));
                    return;
                }

                case LuaBehaviourBindingCategory.String:
                {
                    SerializedProperty property = element.FindPropertyRelative("_stringValue");
                    property.stringValue = EditorGUILayout.TextField(property.stringValue, GUILayout.MinWidth(96f));
                    return;
                }

                case LuaBehaviourBindingCategory.Color:
                {
                    SerializedProperty property = element.FindPropertyRelative("_colorValue");
                    property.colorValue = EditorGUILayout.ColorField(property.colorValue);
                    return;
                }

                case LuaBehaviourBindingCategory.Vector2:
                {
                    SerializedProperty property = element.FindPropertyRelative("_vector2Value");
                    property.vector2Value = EditorGUILayout.Vector2Field(GUIContent.none, property.vector2Value);
                    return;
                }

                case LuaBehaviourBindingCategory.Vector3:
                {
                    SerializedProperty property = element.FindPropertyRelative("_vector3Value");
                    property.vector3Value = EditorGUILayout.Vector3Field(GUIContent.none, property.vector3Value);
                    return;
                }

                case LuaBehaviourBindingCategory.Vector4:
                {
                    SerializedProperty property = element.FindPropertyRelative("_vector4Value");
                    property.vector4Value = EditorGUILayout.Vector4Field(GUIContent.none, property.vector4Value);
                    return;
                }

                case LuaBehaviourBindingCategory.Quaternion:
                {
                    SerializedProperty property = element.FindPropertyRelative("_quaternionValue");
                    Quaternion current = property.quaternionValue;
                    Vector4 raw = EditorGUILayout.Vector4Field(
                        new GUIContent(string.Empty, "按 x / y / z / w 填写"),
                        new Vector4(current.x, current.y, current.z, current.w));
                    if (raw.x != current.x || raw.y != current.y || raw.z != current.z || raw.w != current.w)
                    {
                        property.quaternionValue = new Quaternion(raw.x, raw.y, raw.z, raw.w);
                    }

                    return;
                }

                case LuaBehaviourBindingCategory.Curve:
                {
                    SerializedProperty property = element.FindPropertyRelative("_curveValue");
                    AnimationCurve current = property.animationCurveValue;
                    if (current == null)
                    {
                        current = AnimationCurve.Linear(0f, 0f, 1f, 1f);
                    }

                    AnimationCurve next = EditorGUILayout.CurveField(current);
                    if (!ReferenceEquals(next, current))
                    {
                        property.animationCurveValue = next;
                    }

                    return;
                }

                case LuaBehaviourBindingCategory.Rect:
                {
                    SerializedProperty property = element.FindPropertyRelative("_rectValue");
                    property.rectValue = EditorGUILayout.RectField(property.rectValue);
                    return;
                }

                case LuaBehaviourBindingCategory.Component:
                {
                    DrawComponentValue(element, index);
                    return;
                }

                default:
                {
                    SerializedProperty property = element.FindPropertyRelative("_objectValue");
                    Type filter = GetFilterType(category);
                    UnityEngine.Object current = property.objectReferenceValue;
                    UnityEngine.Object next = EditorGUILayout.ObjectField(current, filter, true);
                    if (next != current)
                    {
                        property.objectReferenceValue = next;
                    }

                    return;
                }
            }
        }

        /// <summary>
        /// 绘制组件分类的值：对象框接受组件或 GameObject，右侧下拉框列出该对象身上的全部组件。
        /// 拖入带多个组件的 GameObject 时不再由 Unity 自动挑一个组件，绑定值保持 GameObject，
        /// 用户必须在下拉框里明确选择；选中后把组件写回 <c>_objectValue</c>，之后对象框显示的就是该组件。
        /// 只在检视面板绘制，属于编辑器冷路径；组件列表按行缓存，重绘不重新查询。
        /// </summary>
        /// <param name="element">绑定条目的序列化属性。</param>
        /// <param name="index">条目在列表里的下标，组件下拉框按它缓存。</param>
        private void DrawComponentValue(SerializedProperty element, int index)
        {
            SerializedProperty property = element.FindPropertyRelative("_objectValue");
            UnityEngine.Object current = property.objectReferenceValue;
            UnityEngine.Object next = EditorGUILayout.ObjectField(current, typeof(UnityEngine.Object), true);
            if (next != current)
            {
                property.objectReferenceValue = next;
                current = next;
            }

            Component component = current as Component;
            GameObject source = component != null ? component.gameObject : current as GameObject;
            if (source == null)
            {
                return;
            }

            ComponentPickerCache cache = GetPicker(index, source);
            int currentIndex = component == null ? 0 : IndexOf(cache.Components, component);
            if (component != null && currentIndex < 0)
            {
                // 组件被替换或增删后缓存过期，重建一次拿到最新列表。
                cache = RebuildPicker(index, source);
                currentIndex = IndexOf(cache.Components, component);
            }

            int selected = EditorGUILayout.Popup(currentIndex, cache.Contents, GUILayout.MinWidth(96f));
            if (selected <= 0 || selected == currentIndex || selected >= cache.Components.Length)
            {
                // 0 是占位项「选择组件」，选它不改变已绑定的组件。
                return;
            }

            property.objectReferenceValue = cache.Components[selected];
        }

        /// <summary>
        /// 取一条绑定对应的组件列表缓存。源对象没变时直接复用，变了才重新查询组件，
        /// 避免鼠标移动触发的每次重绘都分配一份数组。
        /// </summary>
        /// <param name="index">条目在列表里的下标。</param>
        /// <param name="source">组件所属对象，不得为 null。</param>
        /// <returns>该行的组件缓存，<see cref="ComponentPickerCache.SourceId" /> 与当前源对象一致。</returns>
        private ComponentPickerCache GetPicker(int index, GameObject source)
        {
            if (index >= _pickers.Length)
            {
                ComponentPickerCache[] grown = new ComponentPickerCache[index + 4];
                Array.Copy(_pickers, grown, _pickers.Length);
                _pickers = grown;
            }

            ComponentPickerCache cache = _pickers[index];
            if (cache != null && cache.SourceId == source.GetInstanceID())
            {
                return cache;
            }

            return RebuildPicker(index, source);
        }

        /// <summary>
        /// 重新查询一个对象身上的组件并重建该行缓存。列表第 0 项固定是占位项「选择组件」，所以
        /// 绑定值还是 GameObject 时下拉框显示它，不会看起来像空控件。属于编辑器冷路径，只在源对象变化
        /// 或缓存过期时调用；同类型组件重名时在显示名后追加序号，方便区分。
        /// </summary>
        /// <param name="index">条目在列表里的下标。</param>
        /// <param name="source">组件所属对象，不得为 null。</param>
        /// <returns>新建的组件缓存，已写回 <see cref="_pickers" />。</returns>
        private ComponentPickerCache RebuildPicker(int index, GameObject source)
        {
            Component[] found = source.GetComponents<Component>();
            Component[] components = new Component[found.Length + 1];
            GUIContent[] contents = new GUIContent[components.Length];
            contents[0] = new GUIContent("选择组件…");

            for (int i = 0; i < found.Length; i++)
            {
                Component component = found[i];
                components[i + 1] = component;
                if (component == null)
                {
                    contents[i + 1] = new GUIContent("(缺失脚本)");
                    continue;
                }

                string label = component.GetType().Name;
                int duplicate = 0;
                for (int j = 0; j < i; j++)
                {
                    if (found[j] != null && found[j].GetType() == component.GetType())
                    {
                        duplicate++;
                    }
                }

                if (duplicate > 0)
                {
                    label = label + " (" + (duplicate + 1) + ")";
                }

                contents[i + 1] = new GUIContent(label);
            }

            ComponentPickerCache rebuilt = new ComponentPickerCache
            {
                SourceId = source.GetInstanceID(),
                Components = components,
                Contents = contents,
            };

            _pickers[index] = rebuilt;
            return rebuilt;
        }

        /// <summary>在组件数组里查找指定组件的下标；组件为 null 或不在数组里时返回 -1。</summary>
        /// <param name="components">组件数组，不得为 null。</param>
        /// <param name="target">要找的组件，可为 null。</param>
        /// <returns>数组下标；找不到时返回 -1。</returns>
        private static int IndexOf(Component[] components, Component target)
        {
            if (target == null)
            {
                return -1;
            }

            for (int i = 0; i < components.Length; i++)
            {
                if (ReferenceEquals(components[i], target))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// 一行组件下拉框的缓存，位于编辑器程序集。保存源对象的实例 ID 和它身上的组件、显示名，
        /// 由 <see cref="_pickers" /> 按下标持有；源对象改变或组件被替换时整体重建，面板销毁时一起释放。
        /// </summary>
        private sealed class ComponentPickerCache
        {
            /// <summary>源对象实例 ID；与当前对象不同时说明缓存过期。</summary>
            public int SourceId;

            /// <summary>下拉框里列出的组件，顺序与 Unity 的组件顺序一致。</summary>
            public Component[] Components = Array.Empty<Component>();

            /// <summary>与 <see cref="Components" /> 一一对应的显示名，绘制下拉框时直接使用。</summary>
            public GUIContent[] Contents = Array.Empty<GUIContent>();
        }

        /// <summary>
        /// 在列表末尾追加一条空绑定，写入分类并按分类给值字段一个合法初值，避免复制最后一条的旧数据。
        /// 曲线分类直接给一条默认线性曲线，数字和字符串给零值或空串。
        /// </summary>
        /// <param name="category">新条目所属分类。</param>
        private void AddBinding(LuaBehaviourBindingCategory category)
        {
            _bindings.arraySize++;
            SerializedProperty element = _bindings.GetArrayElementAtIndex(_bindings.arraySize - 1);
            element.FindPropertyRelative("_key").stringValue = string.Empty;
            element.FindPropertyRelative("_category").enumValueIndex = (int)category;
            element.FindPropertyRelative("_objectValue").objectReferenceValue = null;
            element.FindPropertyRelative("_intValue").intValue = 0;
            element.FindPropertyRelative("_floatValue").floatValue = 0f;
            element.FindPropertyRelative("_boolValue").boolValue = false;
            element.FindPropertyRelative("_stringValue").stringValue = string.Empty;
            element.FindPropertyRelative("_colorValue").colorValue = Color.white;
            element.FindPropertyRelative("_vector2Value").vector2Value = Vector2.zero;
            element.FindPropertyRelative("_vector3Value").vector3Value = Vector3.zero;
            element.FindPropertyRelative("_vector4Value").vector4Value = Vector4.zero;
            element.FindPropertyRelative("_quaternionValue").quaternionValue = Quaternion.identity;
            element.FindPropertyRelative("_curveValue").animationCurveValue = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            element.FindPropertyRelative("_rectValue").rectValue = new Rect(0f, 0f, 0f, 0f);
        }

        /// <summary>
        /// 汇总绑定问题并显示一条提示：空键、空值、重复键、组件还没选定和分类不匹配。空值只统计对象分类的空引用和
        /// 曲线分类的空曲线，数字和文本的零值都算有效。组件分类里还是 GameObject 的条目单独计数，
        /// 提示用户在下拉框里选组件。只在编辑器里线性扫描，不缓存中间集合。
        /// </summary>
        private void DrawValidation()
        {
            int emptyKey = 0;
            int nullValue = 0;
            int mismatch = 0;
            int duplicate = 0;
            int pendingComponent = 0;

            for (int i = 0; i < _bindings.arraySize; i++)
            {
                SerializedProperty element = _bindings.GetArrayElementAtIndex(i);
                string key = element.FindPropertyRelative("_key").stringValue;
                int categoryIndex = element.FindPropertyRelative("_category").enumValueIndex;
                LuaBehaviourBindingCategory category = ToCategory(categoryIndex);

                if (string.IsNullOrWhiteSpace(key))
                {
                    emptyKey++;
                }
                else
                {
                    duplicate += CountEarlierSameKey(i, key);
                }

                if (category == LuaBehaviourBindingCategory.Curve)
                {
                    if (element.FindPropertyRelative("_curveValue").animationCurveValue == null)
                    {
                        nullValue++;
                    }
                }
                else if (IsObjectCategory(category))
                {
                    UnityEngine.Object value = element.FindPropertyRelative("_objectValue").objectReferenceValue;
                    if (value == null)
                    {
                        nullValue++;
                    }
                    else if (category == LuaBehaviourBindingCategory.Component && value is GameObject)
                    {
                        pendingComponent++;
                    }
                    else if (!IsValueAllowed(value, category))
                    {
                        mismatch++;
                    }
                }
            }

            int issues = emptyKey + nullValue + mismatch + duplicate + pendingComponent;
            if (issues == 0)
            {
                return;
            }

            EditorGUILayout.HelpBox(
                "绑定有问题，创建 Lua 实例时会跳过或取错值：空键 " + emptyKey
                + " 条，空值 " + nullValue
                + " 条，重复键 " + duplicate
                + " 条，分类不匹配 " + mismatch
                + " 条，组件待选择 " + pendingComponent + " 条。",
                MessageType.Warning);
        }

        /// <summary>统计当前条目之前有多少条同名键，用于提示重复键。</summary>
        /// <param name="index">当前条目下标。</param>
        /// <param name="key">当前条目的键。</param>
        /// <returns>之前同名键的数量。</returns>
        private int CountEarlierSameKey(int index, string key)
        {
            int count = 0;
            for (int i = 0; i < index; i++)
            {
                SerializedProperty other = _bindings.GetArrayElementAtIndex(i);
                if (string.Equals(other.FindPropertyRelative("_key").stringValue, key, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>把序列化里可能越界的分类下标收回到「任意对象」，避免旧数据导致下拉显示错乱。</summary>
        /// <param name="categoryIndex">序列化里的分类下标。</param>
        /// <returns>合法的分类值。</returns>
        private static LuaBehaviourBindingCategory ToCategory(int categoryIndex)
        {
            if (categoryIndex < 0 || categoryIndex > (int)LuaBehaviourBindingCategory.Rect)
            {
                return LuaBehaviourBindingCategory.Any;
            }

            return (LuaBehaviourBindingCategory)categoryIndex;
        }

        /// <summary>判断分类是否保存 <see cref="UnityEngine.Object" /> 引用。</summary>
        /// <param name="category">绑定分类。</param>
        /// <returns>对象分类返回 true。</returns>
        private static bool IsObjectCategory(LuaBehaviourBindingCategory category)
        {
            return category <= LuaBehaviourBindingCategory.Any;
        }

        /// <summary>判断分类是否需要两行布局；组件、颜色、向量、四元数、曲线和矩形放第二行。</summary>
        /// <param name="category">绑定分类。</param>
        /// <returns>需要两行布局时返回 true。</returns>
        private static bool IsComposite(LuaBehaviourBindingCategory category)
        {
            switch (category)
            {
                case LuaBehaviourBindingCategory.Component:
                case LuaBehaviourBindingCategory.Color:
                case LuaBehaviourBindingCategory.Vector2:
                case LuaBehaviourBindingCategory.Vector3:
                case LuaBehaviourBindingCategory.Vector4:
                case LuaBehaviourBindingCategory.Quaternion:
                case LuaBehaviourBindingCategory.Curve:
                case LuaBehaviourBindingCategory.Rect:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 按分类给出拖入过滤类型；组件的对象框接受任意对象，因为要允许直接拖入 GameObject 再选组件；
        /// 「资源」和「任意对象」不做进一步限制。
        /// </summary>
        /// <param name="category">绑定分类。</param>
        /// <returns>对象框接受的类型。</returns>
        private static Type GetFilterType(LuaBehaviourBindingCategory category)
        {
            switch (category)
            {
                case LuaBehaviourBindingCategory.GameObject:
                    return typeof(GameObject);
                case LuaBehaviourBindingCategory.ScriptableObject:
                    return typeof(ScriptableObject);
                default:
                    return typeof(UnityEngine.Object);
            }
        }

        /// <summary>判断值是否满足分类限制；不满足时只提示，不阻止保存，运行期仍按引用传递。</summary>
        /// <param name="value">拖入的对象，不得为 null。</param>
        /// <param name="category">条目分类。</param>
        /// <returns>值符合分类时返回 true。</returns>
        private static bool IsValueAllowed(UnityEngine.Object value, LuaBehaviourBindingCategory category)
        {
            switch (category)
            {
                case LuaBehaviourBindingCategory.GameObject:
                    return value is GameObject;
                case LuaBehaviourBindingCategory.Component:
                    return value is Component;
                case LuaBehaviourBindingCategory.ScriptableObject:
                    return value is ScriptableObject;
                default:
                    return true;
            }
        }

        /// <summary>分类的中文显示名，只服务检视面板。</summary>
        /// <param name="category">绑定分类。</param>
        /// <returns>中文标签。</returns>
        private static string GetCategoryLabel(LuaBehaviourBindingCategory category)
        {
            switch (category)
            {
                case LuaBehaviourBindingCategory.GameObject:
                    return "GameObject";
                case LuaBehaviourBindingCategory.Component:
                    return "组件";
                case LuaBehaviourBindingCategory.ScriptableObject:
                    return "ScriptableObject";
                case LuaBehaviourBindingCategory.Asset:
                    return "资源";
                case LuaBehaviourBindingCategory.Any:
                    return "任意对象";
                case LuaBehaviourBindingCategory.Int:
                    return "Int";
                case LuaBehaviourBindingCategory.Float:
                    return "Float";
                case LuaBehaviourBindingCategory.Bool:
                    return "Bool";
                case LuaBehaviourBindingCategory.String:
                    return "String";
                case LuaBehaviourBindingCategory.Color:
                    return "颜色";
                case LuaBehaviourBindingCategory.Vector2:
                    return "Vector2";
                case LuaBehaviourBindingCategory.Vector3:
                    return "Vector3";
                case LuaBehaviourBindingCategory.Vector4:
                    return "Vector4";
                case LuaBehaviourBindingCategory.Quaternion:
                    return "四元数";
                case LuaBehaviourBindingCategory.Curve:
                    return "曲线";
                default:
                    return "Rect";
            }
        }
    }
}
