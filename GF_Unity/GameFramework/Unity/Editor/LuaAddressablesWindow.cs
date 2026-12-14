using System;
using System.Collections.Generic;
using System.IO;
using GameFramework.Unity.Lua;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace GameFramework.Unity.EditorTools
{
    /// <summary>
    /// Lua 脚本 Addressables 配置窗口，位于 Unity 编辑器程序集。把工程里的 <c>.lua</c> 文件登记进
    /// Addressables，按框架脚本和项目脚本分成两组、打两个标签，并写入运行期约定的地址
    /// （模块路径，例如 <c>core/Class</c>）。
    /// <para>
    /// 职责：扫描目录、创建分组、写入地址与标签、移除登记、校验结果。模块脚本（modules 目录下）
    /// 额外打 <c>lua.module</c> 标签，启动期由 Lua 的 <c>core.ModuleCatalog</c> 自动发现。
    /// 不读 Lua 内容、不构建 bundle；
    /// 需要在 Addressables Groups 窗口里自行执行 Build。运行期加载由
    /// <see cref="GameFramework.Unity.Lua.AddressablesLuaScriptSource"/> 按地址同步进行，文件目录只做兜底。
    /// </para>
    /// <para>
    /// 驱动：菜单 <c>GameFramework/Lua Addressables 配置</c> 打开。三种常用操作分别只处理框架脚本、
    /// 只处理项目脚本、处理两者；每次操作都会把目标文件从另一个分类的标签里移出，避免同一脚本同时
    /// 属于两个分类。
    /// </para>
    /// <para>
    /// 分配：扫描、拼接模块名、生成报告都在编辑器冷路径上分配，运行期不参与；
    /// 本类型只在编辑器编译，不进构建产物。
    /// </para>
    /// <para>线程：只在 Unity 主线程（编辑器 UI）调用，没有锁。</para>
    /// </summary>
    public sealed class LuaAddressablesWindow : EditorWindow
    {
        /// <summary>脚本分类。决定落到哪个分组、打哪个标签。</summary>
        private enum LuaCategory
        {
            /// <summary>框架自带脚本，地址通常以 <c>core/</c> 开头。</summary>
            Framework = 0,

            /// <summary>项目业务脚本。</summary>
            Project = 1,
        }

        /// <summary>每次扫描的最大预览条数，避免十万个脚本把窗口拖死。</summary>
        private const int MaxPreviewRows = 400;

        /// <summary>一次扫描的结果条目。</summary>
        private sealed class ScanEntry
        {
            /// <summary>资产路径，正斜杠写法，例如 <c>Assets/GameFramework/Lua/core/Class.lua</c>。</summary>
            public string AssetPath;

            /// <summary>运行期 <c>require</c> 用的模块名，也是写入 Addressables 的地址。</summary>
            public string ModuleName;

            /// <summary>所属分类。</summary>
            public LuaCategory Category;

            /// <summary>另一个分类里出现了同名模块名时为 true。</summary>
            public bool Duplicate;
        }

        /// <summary>框架脚本根目录，相对工程根。</summary>
        private string _frameworkRoot = LuaScriptLabels.FrameworkRoot;

        /// <summary>是否把 StreamingAssets 下的随包脚本也登记进 Addressables。默认关闭，避免与随包副本重复。</summary>
        private bool _includeStreamingAssets;

        /// <summary>项目脚本根目录，每行一个，相对工程根。默认整个 Assets，由排除目录剔掉框架和插件。</summary>
        private string _projectRoots = "Assets";

        /// <summary>项目脚本排除目录，每行一个。框架目录和插件永远排除，这里是额外排除项。</summary>
        private string _projectExcludes = "Assets/StreamingAssets\nAssets/Plugins";

        /// <summary>框架脚本的标签名。</summary>
        private string _frameworkLabel = LuaScriptLabels.Framework;

        /// <summary>项目脚本的标签名。</summary>
        private string _projectLabel = LuaScriptLabels.Project;

        /// <summary>自动发现成模块的脚本标签名。</summary>
        private string _moduleLabel = LuaScriptLabels.Module;

        /// <summary>框架脚本的分组名。</summary>
        private string _frameworkGroup = LuaScriptLabels.FrameworkGroup;

        /// <summary>项目脚本的分组名。</summary>
        private string _projectGroup = LuaScriptLabels.ProjectGroup;

        /// <summary>预览列表的滚动位置。</summary>
        private Vector2 _scroll;

        /// <summary>最近一次扫描的结果。为空表示还没扫描。</summary>
        private List<ScanEntry> _scan;

        /// <summary>最近一次操作的报告文本。</summary>
        private string _report;

        /// <summary>报告级别，决定 HelpBox 的颜色。</summary>
        private MessageType _reportType = MessageType.Info;

        /// <summary>打开窗口。菜单入口。</summary>
        [MenuItem("GameFramework/Lua Addressables 配置")]
        public static void Open()
        {
            LuaAddressablesWindow window = GetWindow<LuaAddressablesWindow>(false, "Lua Addressables", true);
            window.minSize = new Vector2(560f, 640f);
            window.Show();
        }

        /// <summary>每次打开窗口时重新扫描一次，保证预览和当前工程一致。</summary>
        private void OnEnable()
        {
            titleContent = new GUIContent("Lua Addressables");
            Rescan();
        }

        /// <summary>绘制窗口。所有操作都在按钮回调里同步执行，不启动后台任务。</summary>
        private void OnGUI()
        {
            EditorGUILayout.LabelField("Lua 脚本 → Addressables", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "地址写的是模块名（相对脚本根目录、去 .lua、正斜杠），运行期 require 先按地址取，" +
                "取不到再走文件目录兜底。首次发布用 Addressables Groups 的 Build；之后只改 Lua 时用 " +
                "Update a Previous Build 产出热更包，运行期 Lua 启动前会自动检查并更新远端目录。",
                MessageType.None);

            DrawFolders();
            DrawGroups();
            DrawActions();
            DrawPreview();
            DrawReport();
        }

        /// <summary>目录配置区：框架根、项目根、排除项。</summary>
        private void DrawFolders()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("脚本目录", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _frameworkRoot = EditorGUILayout.TextField("框架脚本根目录", _frameworkRoot);
            _includeStreamingAssets = EditorGUILayout.Toggle(
                new GUIContent("包含 StreamingAssets", "把随包副本也登记进 Addressables。会与随包文件重复占用空间，默认关闭。"),
                _includeStreamingAssets);
            EditorGUILayout.LabelField("项目脚本根目录（每行一个）");
            _projectRoots = EditorGUILayout.TextArea(_projectRoots, GUILayout.MinHeight(44f));
            EditorGUILayout.LabelField("项目额外排除目录（每行一个）");
            _projectExcludes = EditorGUILayout.TextArea(_projectExcludes, GUILayout.MinHeight(44f));
            if (EditorGUI.EndChangeCheck())
            {
                Rescan();
            }

            if (GUILayout.Button("重新扫描"))
            {
                Rescan();
            }
        }

        /// <summary>分组与标签配置区。</summary>
        private void DrawGroups()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("分组与标签", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _frameworkGroup = EditorGUILayout.TextField("框架分组", _frameworkGroup);
            _frameworkLabel = EditorGUILayout.TextField("框架标签", _frameworkLabel);
            _projectGroup = EditorGUILayout.TextField("项目分组", _projectGroup);
            _projectLabel = EditorGUILayout.TextField("项目标签", _projectLabel);
            _moduleLabel = EditorGUILayout.TextField("模块标签", _moduleLabel);
            EditorGUI.EndChangeCheck();

            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
            {
                EditorGUILayout.HelpBox("工程里还没有 Addressables 设置。先点下面的按钮创建，再回来登记。", MessageType.Warning);
                if (GUILayout.Button("创建 Addressables 设置"))
                {
                    AddressableAssetSettingsDefaultObject.GetSettings(true);
                    Report("已创建 Addressables 设置。", MessageType.Info);
                }
            }
        }

        /// <summary>操作按钮区：三种登记方式、两种移除方式、校验。</summary>
        private void DrawActions()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("操作", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("只登记框架脚本", GUILayout.Height(30f)))
                {
                    Apply(true, false);
                }

                if (GUILayout.Button("只登记项目脚本", GUILayout.Height(30f)))
                {
                    Apply(false, true);
                }

                if (GUILayout.Button("全部登记（框架 + 项目）", GUILayout.Height(30f)))
                {
                    Apply(true, true);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("移除框架登记"))
                {
                    Remove(LuaCategory.Framework);
                }

                if (GUILayout.Button("移除项目登记"))
                {
                    Remove(LuaCategory.Project);
                }

                if (GUILayout.Button("校验当前配置"))
                {
                    Validate();
                }
            }

            if (GUILayout.Button("强制重新导入全部 Lua 脚本（修导入器未生效）"))
            {
                ForceReimportAll();
            }
        }

        /// <summary>菜单入口：不打开窗口，直接按默认配置登记框架脚本。</summary>
        [MenuItem("GameFramework/Lua Addressables/只登记框架脚本")]
        private static void RegisterFrameworkFromMenu()
        {
            RunHeadless(true, false);
        }

        /// <summary>菜单入口：不打开窗口，直接按默认配置登记项目脚本。</summary>
        [MenuItem("GameFramework/Lua Addressables/只登记项目脚本")]
        private static void RegisterProjectFromMenu()
        {
            RunHeadless(false, true);
        }

        /// <summary>菜单入口：不打开窗口，一次登记框架和项目脚本。</summary>
        [MenuItem("GameFramework/Lua Addressables/全部登记")]
        private static void RegisterAllFromMenu()
        {
            RunHeadless(true, true);
        }

        /// <summary>菜单入口：批量模式或命令行也能触发，用于排查导入器是否生效。</summary>
        [MenuItem("GameFramework/Lua Addressables/强制重新导入全部 Lua 脚本")]
        private static void ReimportFromMenu()
        {
            LuaAddressablesWindow window = CreateInstance<LuaAddressablesWindow>();
            try
            {
                window.Rescan();
                window.ForceReimportAll();
            }
            finally
            {
                DestroyImmediate(window);
            }
        }

        /// <summary>
        /// 不显示窗口直接执行登记：创建临时窗口实例，扫描后按分类写入，然后把结果打到 Console。
        /// 供菜单和批处理调用，不留下窗口对象。
        /// </summary>
        /// <param name="includeFramework">是否处理框架脚本。</param>
        /// <param name="includeProject">是否处理项目脚本。</param>
        private static void RunHeadless(bool includeFramework, bool includeProject)
        {
            LuaAddressablesWindow window = CreateInstance<LuaAddressablesWindow>();
            try
            {
                window.Rescan();
                window.Apply(includeFramework, includeProject);
                UnityEngine.Debug.Log("[Lua Addressables] " + window._report);
            }
            finally
            {
                DestroyImmediate(window);
            }
        }

        /// <summary>
        /// 强制把扫描到的 <c>.lua</c> 全部重新导入一次，并把结果写进报告。
        /// 导入器（<c>LuaScriptImporter</c>）只有编译通过、域重载之后才会注册；在这之前
        /// <c>.lua</c> 仍是 <see cref="DefaultAsset"/>，Addressables 无法按 <see cref="TextAsset"/> 取字节。
        /// </summary>
        private void ForceReimportAll()
        {
            if (_scan == null)
            {
                Rescan();
            }

            int total = _scan.Count;
            int ready = 0;
            for (int i = 0; i < total; i++)
            {
                string path = _scan[i].AssetPath;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                if (AssetDatabase.LoadAssetAtPath<TextAsset>(path) != null)
                {
                    ready++;
                }
            }

            AssetDatabase.Refresh();
            Rescan();

            if (ready == total)
            {
                Report(string.Format("重新导入完成：{0} 个脚本全部是 TextAsset，可以登记了。", total), MessageType.Info);
                return;
            }

            Report(
                string.Format(
                    "重新导入完成：{0} 个脚本里只有 {1} 个是 TextAsset。剩下的说明 LuaScriptImporter 还没生效，" +
                    "通常是工程里有编译错误导致域没有重载。先让 Console 清空，再回来点这个按钮。",
                    total,
                    ready),
                MessageType.Error);
        }

        /// <summary>统计扫描结果里已经是 <see cref="TextAsset"/> 的数量，用于预览区提示。</summary>
        /// <returns>已就绪的数量。</returns>
        private int CountReadyTextAssets()
        {
            if (_scan == null)
            {
                return 0;
            }

            int ready = 0;
            for (int i = 0; i < _scan.Count; i++)
            {
                if (AssetDatabase.LoadAssetAtPath<TextAsset>(_scan[i].AssetPath) != null)
                {
                    ready++;
                }
            }

            return ready;
        }

        /// <summary>预览区：列出扫描到的脚本、模块名和是否重名。</summary>
        private void DrawPreview()
        {
            EditorGUILayout.Space();
            int frameworkCount = 0;
            int projectCount = 0;
            int duplicates = 0;
            if (_scan != null)
            {
                for (int i = 0; i < _scan.Count; i++)
                {
                    if (_scan[i].Category == LuaCategory.Framework)
                    {
                        frameworkCount++;
                    }
                    else
                    {
                        projectCount++;
                    }

                    if (_scan[i].Duplicate)
                    {
                        duplicates++;
                    }
                }
            }

            EditorGUILayout.LabelField(
                string.Format("扫描结果：框架 {0} 个，项目 {1} 个，模块名冲突 {2} 个", frameworkCount, projectCount, duplicates),
                EditorStyles.boldLabel);

            if (_scan != null && _scan.Count > 0)
            {
                int ready = CountReadyTextAssets();
                if (ready < _scan.Count)
                {
                    EditorGUILayout.HelpBox(
                        string.Format(
                            "{0} / {1} 个脚本还不是 TextAsset，登记时会被跳过。原因是 LuaScriptImporter 没生效，" +
                            "通常是 Console 里还有编译错误、域没有重载。先在 Console 修掉编译错误，再点下面的「强制重新导入」。",
                            _scan.Count - ready,
                            _scan.Count),
                        MessageType.Warning);
                }
            }

            if (_scan == null || _scan.Count == 0)
            {
                EditorGUILayout.HelpBox("没有扫描到 .lua 文件。检查根目录是否写成了 Assets 相对路径。", MessageType.None);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MinHeight(160f), GUILayout.MaxHeight(260f));
            int rows = Mathf.Min(_scan.Count, MaxPreviewRows);
            for (int i = 0; i < rows; i++)
            {
                ScanEntry entry = _scan[i];
                string tag = entry.Category == LuaCategory.Framework ? "[框架]" : "[项目]";
                if (entry.Duplicate)
                {
                    tag = "[重名]";
                }

                EditorGUILayout.LabelField(tag + " " + entry.ModuleName, entry.AssetPath, EditorStyles.miniLabel);
            }

            if (_scan.Count > MaxPreviewRows)
            {
                EditorGUILayout.LabelField(
                    string.Format("只显示前 {0} 条，共 {1} 条。", MaxPreviewRows, _scan.Count),
                    EditorStyles.miniLabel);
            }

            EditorGUILayout.EndScrollView();
        }

        /// <summary>报告区：最近一次操作的结果。</summary>
        private void DrawReport()
        {
            if (string.IsNullOrEmpty(_report))
            {
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(_report, _reportType);
        }

        /// <summary>
        /// 把选中的分类登记进 Addressables：写入模块名地址、打上该分类标签、从另一分类的标签移除。
        /// 模块名重名的条目会被跳过并在报告里列出，避免 Addressables 出现重复地址。
        /// 框架和项目可以一次处理，两个分类分别落到各自的分组。
        /// </summary>
        /// <param name="includeFramework">是否处理框架脚本。</param>
        /// <param name="includeProject">是否处理项目脚本。</param>
        private void Apply(bool includeFramework, bool includeProject)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
            {
                Report("没有 Addressables 设置，先创建再登记。", MessageType.Error);
                return;
            }

            if (!EnsureGroupNames())
            {
                return;
            }

            if (_scan == null)
            {
                Rescan();
            }

            AddressableAssetGroup frameworkGroup = null;
            AddressableAssetGroup projectGroup = null;
            if (includeFramework)
            {
                frameworkGroup = FindOrCreateGroup(settings, _frameworkGroup);
                if (frameworkGroup == null)
                {
                    Report("创建分组失败：" + _frameworkGroup, MessageType.Error);
                    return;
                }
            }

            if (includeProject)
            {
                projectGroup = FindOrCreateGroup(settings, _projectGroup);
                if (projectGroup == null)
                {
                    Report("创建分组失败：" + _projectGroup, MessageType.Error);
                    return;
                }
            }

            int appliedFramework = 0;
            int appliedProject = 0;
            int skippedDuplicate = 0;
            int notImported = 0;
            List<string> duplicates = new List<string>(4);

            for (int i = 0; i < _scan.Count; i++)
            {
                ScanEntry scan = _scan[i];
                bool isFramework = scan.Category == LuaCategory.Framework;
                if (isFramework ? !includeFramework : !includeProject)
                {
                    continue;
                }

                if (scan.Duplicate)
                {
                    skippedDuplicate++;
                    if (duplicates.Count < 10)
                    {
                        duplicates.Add(scan.ModuleName);
                    }

                    continue;
                }

                // .lua 由 LuaScriptImporter 导入成 TextAsset；先强制导入还没转换过的旧资产。
                if (AssetDatabase.LoadAssetAtPath<TextAsset>(scan.AssetPath) == null)
                {
                    AssetDatabase.ImportAsset(scan.AssetPath, ImportAssetOptions.ForceUpdate);
                }

                if (AssetDatabase.LoadAssetAtPath<TextAsset>(scan.AssetPath) == null)
                {
                    notImported++;
                    continue;
                }

                string guid = AssetDatabase.AssetPathToGUID(scan.AssetPath);
                if (string.IsNullOrEmpty(guid))
                {
                    notImported++;
                    continue;
                }

                AddressableAssetGroup group = isFramework ? frameworkGroup : projectGroup;
                string label = isFramework ? _frameworkLabel : _projectLabel;
                string otherLabel = isFramework ? _projectLabel : _frameworkLabel;

                AddressableAssetEntry entry = settings.CreateOrMoveEntry(guid, group, false, false);
                if (entry == null)
                {
                    notImported++;
                    continue;
                }

                entry.address = scan.ModuleName;
                entry.SetLabel(label, true, true, false);
                entry.SetLabel(otherLabel, false, true, false);
                // 模块脚本额外打 lua.module 标签，启动期 core.ModuleCatalog 按它自动发现模块。
                if (!string.IsNullOrEmpty(_moduleLabel))
                {
                    entry.SetLabel(_moduleLabel, IsModuleName(scan.ModuleName), true, false);
                }
                if (isFramework)
                {
                    appliedFramework++;
                }
                else
                {
                    appliedProject++;
                }
            }

            settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            AssetDatabase.SaveAssets();

            System.Text.StringBuilder summary = new System.Text.StringBuilder(160);
            summary.Append("已登记框架脚本 ");
            summary.Append(appliedFramework);
            summary.Append(" 个（分组 ");
            summary.Append(_frameworkGroup);
            summary.Append("，标签 ");
            summary.Append(_frameworkLabel);
            summary.Append("），项目脚本 ");
            summary.Append(appliedProject);
            summary.Append(" 个（分组 ");
            summary.Append(_projectGroup);
            summary.Append("，标签 ");
            summary.Append(_projectLabel);
            summary.Append("）。");

            if (skippedDuplicate > 0)
            {
                summary.Append("\n跳过 ");
                summary.Append(skippedDuplicate);
                summary.Append(" 个重名模块：");
                summary.Append(string.Join("、", duplicates.ToArray()));
                summary.Append("。请先让模块名唯一（调整根目录或文件位置）。");
            }

            if (notImported > 0)
            {
                summary.Append("\n有 ");
                summary.Append(notImported);
                summary.Append(" 个文件还不是 TextAsset，没有写进 Addressables。原因通常是 LuaScriptImporter 没生效：");
                summary.Append("Console 里还有编译错误时域不会重载，导入器就没注册。先清掉编译错误，");
                summary.Append("再点「强制重新导入全部 Lua 脚本」；那个按钮会逐个重导入并报告有多少个已经就绪。");
            }

            MessageType type = MessageType.Info;
            if (skippedDuplicate > 0)
            {
                type = MessageType.Warning;
            }

            if (notImported > 0)
            {
                type = MessageType.Error;
            }

            Report(summary.ToString(), type);
        }

        /// <summary>
        /// 把一个分类的脚本从 Addressables 移除。只移除本分类扫描到的文件，不碰其它条目。
        /// </summary>
        /// <param name="category">要移除的分类。</param>
        private void Remove(LuaCategory category)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
            {
                Report("没有 Addressables 设置，无需移除。", MessageType.Error);
                return;
            }

            if (_scan == null)
            {
                Rescan();
            }

            int removed = 0;
            for (int i = 0; i < _scan.Count; i++)
            {
                ScanEntry scan = _scan[i];
                if (scan.Category != category)
                {
                    continue;
                }

                string guid = AssetDatabase.AssetPathToGUID(scan.AssetPath);
                if (string.IsNullOrEmpty(guid))
                {
                    continue;
                }

                if (settings.FindAssetEntry(guid) == null)
                {
                    continue;
                }

                settings.RemoveAssetEntry(guid, false);
                removed++;
            }

            settings.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, true, true);
            AssetDatabase.SaveAssets();

            Report(
                string.Format("已移除 {0} 个{1}脚本的 Addressables 登记。", removed,
                    category == LuaCategory.Framework ? "框架" : "项目"),
                MessageType.Info);
        }

        /// <summary>
        /// 校验扫描到的脚本是否都登记在正确分组、带正确标签、地址等于模块名，并把问题汇总到报告区。
        /// </summary>
        private void Validate()
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null)
            {
                Report("没有 Addressables 设置，无法校验。", MessageType.Error);
                return;
            }

            if (_scan == null)
            {
                Rescan();
            }

            int ok = 0;
            List<string> problems = new List<string>(16);
            for (int i = 0; i < _scan.Count; i++)
            {
                ScanEntry scan = _scan[i];
                string guid = AssetDatabase.AssetPathToGUID(scan.AssetPath);
                AddressableAssetEntry entry = string.IsNullOrEmpty(guid) ? null : settings.FindAssetEntry(guid);
                if (entry == null)
                {
                    if (problems.Count < 12)
                    {
                        problems.Add("未登记：" + scan.ModuleName);
                    }

                    continue;
                }

                string expectedLabel = scan.Category == LuaCategory.Framework ? _frameworkLabel : _projectLabel;
                string expectedGroup = scan.Category == LuaCategory.Framework ? _frameworkGroup : _projectGroup;
                bool labelOk = entry.labels != null && entry.labels.Contains(expectedLabel);
                bool groupOk = entry.parentGroup != null && entry.parentGroup.Name == expectedGroup;
                bool addressOk = string.Equals(entry.address, scan.ModuleName, StringComparison.Ordinal);
                bool moduleLabelOk = string.IsNullOrEmpty(_moduleLabel)
                    || !IsModuleName(scan.ModuleName)
                    || (entry.labels != null && entry.labels.Contains(_moduleLabel));

                if (labelOk && groupOk && addressOk && moduleLabelOk)
                {
                    ok++;
                    continue;
                }

                if (problems.Count < 12)
                {
                    string detail = scan.ModuleName;
                    if (!groupOk)
                    {
                        detail += "（分组应为 " + expectedGroup + "）";
                    }

                    if (!labelOk)
                    {
                        detail += "（缺少标签 " + expectedLabel + "）";
                    }

                    if (!moduleLabelOk)
                    {
                        detail += "（模块脚本缺少标签 " + _moduleLabel + "）";
                    }

                    if (!addressOk)
                    {
                        detail += "（地址应为 " + scan.ModuleName + "，实际 " + entry.address + "）";
                    }

                    problems.Add(detail);
                }
            }

            if (problems.Count == 0)
            {
                Report(string.Format("校验通过：{0} 个脚本全部登记正确。", ok), MessageType.Info);
                return;
            }

            Report(
                string.Format("校验发现 {0} 项问题（只列前 {1} 项）：\n{2}",
                    problems.Count,
                    Mathf.Min(problems.Count, 12),
                    string.Join("\n", problems.ToArray())),
                MessageType.Warning);
        }

        /// <summary>
        /// 重新扫描目录并缓存结果。根目录写成 Assets 相对路径；不存在的目录会被跳过，
        /// 并在报告里提示，避免把拼错的路径当成「没有脚本」。
        /// </summary>
        private void Rescan()
        {
            _scan = new List<ScanEntry>(64);
            List<string> missing = new List<string>(2);

            List<string> frameworkRoots = new List<string>(2);
            string frameworkRoot = NormalizeRoot(_frameworkRoot);
            if (!string.IsNullOrEmpty(frameworkRoot))
            {
                frameworkRoots.Add(frameworkRoot);
            }

            if (_includeStreamingAssets)
            {
                frameworkRoots.Add(LuaScriptLabels.StreamingAssetsRoot);
            }

            for (int i = 0; i < frameworkRoots.Count; i++)
            {
                CollectLuaFiles(frameworkRoots[i], LuaCategory.Framework, frameworkRoots, missing);
            }

            List<string> projectRoots = ParseLines(_projectRoots);
            List<string> projectExcludes = ParseLines(_projectExcludes);
            // 框架目录永远从项目扫描里排除，避免同一个文件同时进两个分类。
            for (int i = 0; i < frameworkRoots.Count; i++)
            {
                projectExcludes.Add(frameworkRoots[i]);
            }

            for (int i = 0; i < projectRoots.Count; i++)
            {
                CollectLuaFiles(projectRoots[i], LuaCategory.Project, projectExcludes, missing);
            }

            MarkDuplicates(_scan);

            if (missing.Count > 0)
            {
                _report = "这些目录不存在，已跳过：" + string.Join("、", missing.ToArray());
                _reportType = MessageType.Warning;
            }
        }

        /// <summary>
        /// 递归收集一个根目录下的 <c>.lua</c> 文件，跳过排除目录，把模块名按「相对根目录、去后缀」
        /// 算出来。根目录按工程根解析，不依赖编辑器进程的当前工作目录。
        /// </summary>
        /// <param name="root">根目录，正斜杠、Assets 相对路径，不以斜杠结尾。</param>
        /// <param name="category">收集到的分类。</param>
        /// <param name="excludes">要跳过的目录，正斜杠写法。</param>
        /// <param name="missing">根目录不存在时追加到这个列表，由调用方汇总提示。</param>
        private void CollectLuaFiles(string root, LuaCategory category, List<string> excludes, List<string> missing)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string absoluteRoot = Path.Combine(projectRoot, root);
            if (!Directory.Exists(absoluteRoot))
            {
                missing.Add(root);
                return;
            }

            string assetsRoot = LuaScriptPath.ToAssetPath(Application.dataPath);
            string[] files = Directory.GetFiles(absoluteRoot, "*.lua", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string fullPath = LuaScriptPath.ToAssetPath(files[i]);
                // 只接受 Assets 下的脚本：Addressables 的条目必须能通过 AssetDatabase 寻址。
                if (!fullPath.StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string assetPath = "Assets" + fullPath.Substring(assetsRoot.Length);

                bool excluded = false;
                for (int j = 0; j < excludes.Count; j++)
                {
                    if (LuaScriptPath.IsUnder(assetPath, excludes[j]))
                    {
                        excluded = true;
                        break;
                    }
                }

                if (excluded)
                {
                    continue;
                }

                _scan.Add(new ScanEntry
                {
                    AssetPath = assetPath,
                    ModuleName = ToModuleName(assetPath, root),
                    Category = category,
                });
            }
        }

        /// <summary>把资产路径换算成模块名：去掉根目录和 <c>.lua</c> 后缀，保留子目录。</summary>
        /// <param name="assetPath">资产路径，正斜杠写法。</param>
        /// <param name="root">根目录，正斜杠写法，不以斜杠结尾。</param>
        /// <returns>模块名，例如 <c>core/Class</c>。</returns>
        private static string ToModuleName(string assetPath, string root)
        {
            string relative = assetPath.Length > root.Length + 1
                ? assetPath.Substring(root.Length + 1)
                : assetPath;

            if (relative.EndsWith(".lua", StringComparison.OrdinalIgnoreCase))
            {
                relative = relative.Substring(0, relative.Length - 4);
            }

            return relative;
        }

        /// <summary>
        /// 判断模块名是不是放在 <c>modules</c> 目录下，用来决定要不要打自动发现的模块标签。
        /// 按目录边界匹配，<c>app/modules/Player</c>、<c>modules/Player</c> 命中，
        /// <c>app/modulesExtra/Player</c> 不命中。
        /// </summary>
        /// <param name="moduleName">Addressables 地址写法的模块名，不得为 null。</param>
        /// <returns>位于 modules 目录返回 true。</returns>
        private static bool IsModuleName(string moduleName)
        {
            const string segment = "/modules/";
            return moduleName.StartsWith("modules/", StringComparison.Ordinal)
                || moduleName.IndexOf(segment, StringComparison.Ordinal) >= 0;
        }

        /// <summary>标记模块名重复的条目。Addressables 不允许同一地址对应多个资源，重名的必须跳过。</summary>
        /// <param name="entries">本次扫描结果。</param>
        private static void MarkDuplicates(List<ScanEntry> entries)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(entries.Count, StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                string key = entries[i].ModuleName;
                int count;
                counts.TryGetValue(key, out count);
                counts[key] = count + 1;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                entries[i].Duplicate = counts[entries[i].ModuleName] > 1;
            }
        }

        /// <summary>找到分组，不存在就按默认索引结构创建。</summary>
        /// <param name="settings">Addressables 设置，不得为 null。</param>
        /// <param name="groupName">分组名，不得为 null 或空白。</param>
        /// <returns>分组实例；创建失败返回 null。</returns>
        private static AddressableAssetGroup FindOrCreateGroup(AddressableAssetSettings settings, string groupName)
        {
            AddressableAssetGroup group = settings.FindGroup(groupName);
            if (group != null)
            {
                return group;
            }

            List<AddressableAssetGroupSchema> schemas = settings.DefaultGroup != null
                ? settings.DefaultGroup.Schemas
                : null;

            return settings.CreateGroup(groupName, false, false, true, schemas);
        }

        /// <summary>
        /// 检查分组名和标签名是否填写完整且不冲突。冲突时报告并返回 false。
        /// </summary>
        /// <returns>配置可用返回 true。</returns>
        private bool EnsureGroupNames()
        {
            if (string.IsNullOrWhiteSpace(_frameworkGroup) || string.IsNullOrWhiteSpace(_projectGroup))
            {
                Report("分组名不能为空。", MessageType.Error);
                return false;
            }

            if (string.IsNullOrWhiteSpace(_frameworkLabel) || string.IsNullOrWhiteSpace(_projectLabel))
            {
                Report("标签名不能为空。", MessageType.Error);
                return false;
            }

            if (string.Equals(_frameworkGroup, _projectGroup, StringComparison.Ordinal))
            {
                Report("框架分组和项目分组不能同名。", MessageType.Error);
                return false;
            }

            if (string.Equals(_frameworkLabel, _projectLabel, StringComparison.Ordinal))
            {
                Report("框架标签和项目标签不能同名。", MessageType.Error);
                return false;
            }

            return true;
        }

        /// <summary>把根目录规整成正斜杠、去掉末尾斜杠；空白返回 null。</summary>
        /// <param name="root">用户输入的根目录。</param>
        /// <returns>规整后的路径；空白返回 null。</returns>
        private static string NormalizeRoot(string root)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                return null;
            }

            string normalized = LuaScriptPath.ToAssetPath(root.Trim());
            return normalized.TrimEnd('/');
        }

        /// <summary>把多行文本拆成非空白行，去掉行尾斜杠。</summary>
        /// <param name="text">多行文本，可为 null。</param>
        /// <returns>路径列表；没有内容时返回空列表。</returns>
        private static List<string> ParseLines(string text)
        {
            List<string> lines = new List<string>(4);
            if (string.IsNullOrEmpty(text))
            {
                return lines;
            }

            string[] raw = text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < raw.Length; i++)
            {
                string line = NormalizeRoot(raw[i]);
                if (!string.IsNullOrEmpty(line))
                {
                    lines.Add(line);
                }
            }

            return lines;
        }

        /// <summary>写入报告，并同步到 Console，便于复制完整信息。</summary>
        /// <param name="message">报告文本，不得为 null。</param>
        /// <param name="type">报告级别。</param>
        private void Report(string message, MessageType type)
        {
            _report = message;
            _reportType = type;
            Repaint();
        }
    }
}
