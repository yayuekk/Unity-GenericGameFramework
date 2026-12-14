using System;
using System.Collections.Generic;
using GameFramework.Runtime;
using GameFramework.Unity.Host;
using GameFramework.Unity.Tag;
using UnityEditor;
using UnityEngine;

namespace GameFramework.Unity.EditorTools
{
    /// <summary>
    /// 标签配置窗口，位于 Unity 编辑器程序集。用树状界面维护 <see cref="TagSettings"/> 里的点分标签名：
    /// 增删、连带子标签改名、搜索、校验、查看容量需求和隐式父标签，并在播放模式里把整张表补登记进
    /// 当前运行时。
    /// <para>
    /// 驱动：菜单 <c>GameFramework/标签配置</c> 打开。只在编辑器存在，不进构建产物；它修改的是
    /// ScriptableObject 资产，运行期由 <see cref="UnityRuntimeBootstrap"/> 读取。
    /// </para>
    /// <para>
    /// 分配：每次重建树、校验和保存都会分配集合与字符串，属于编辑器冷路径，不参与运行时热路径。
    /// </para>
    /// <para>线程：只在 Unity 主线程（编辑器 UI 线程）调用，没有锁。</para>
    /// </summary>
    public sealed class TagSettingsWindow : EditorWindow
    {
        /// <summary>默认资产目录，放在 <c>Resources</c> 下才能被 <see cref="TagSettings.LoadDefault"/> 找到。</summary>
        private const string DefaultAssetFolder = "Assets/Resources/GameFramework";

        /// <summary>默认资产路径。</summary>
        private const string DefaultAssetPath = DefaultAssetFolder + "/TagSettings.asset";

        /// <summary>当前编辑的配置资产，可为 null（还没创建）。</summary>
        private TagSettings _settings;

        /// <summary>缓存的树根。为 null 或 <see cref="_dirty"/> 时重建。</summary>
        private List<TagTreeNode> _roots;

        /// <summary>资产内容或容量预留改过，需要重建树和容量缓存。</summary>
        private bool _dirty = true;

        /// <summary>缓存的容量需求，避免每次重绘都重算前缀集合。</summary>
        private int _capacityCache;

        /// <summary>搜索文本。非空时列表平铺显示匹配项。</summary>
        private string _search = string.Empty;

        /// <summary>新增输入框的内容：选中节点时当作段名，否则当作完整名字。</summary>
        private string _newSegment = string.Empty;

        /// <summary>重命名输入框的内容，选中节点时同步成它的完整名字。</summary>
        private string _renameTarget = string.Empty;

        /// <summary>当前选中的完整标签名，可为 null。</summary>
        private string _selected;

        /// <summary>树和列表的滚动位置。</summary>
        private Vector2 _scroll;

        /// <summary>最近一次操作的提示文本。</summary>
        private string _report;

        /// <summary>提示文本的级别。</summary>
        private MessageType _reportType = MessageType.Info;

        /// <summary>展开的节点完整名字集合，不区分大小写。</summary>
        private readonly HashSet<string> _expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>打开标签配置窗口。菜单入口。</summary>
        [MenuItem("GameFramework/标签配置")]
        public static void Open()
        {
            TagSettingsWindow window = GetWindow<TagSettingsWindow>(false, "标签配置", true);
            window.minSize = new Vector2(440f, 560f);
            window.Show();
        }

        /// <summary>窗口启用时取默认资产，并把标题设成中文。</summary>
        private void OnEnable()
        {
            titleContent = new GUIContent("标签配置");
            if (_settings == null)
            {
                _settings = TagSettings.LoadDefault();
            }

            _dirty = true;
        }

        /// <summary>绘制整个窗口：资产选择、状态、搜索、树、选中操作和新增。</summary>
        private void OnGUI()
        {
            DrawHeader();
            if (_settings == null)
            {
                return;
            }

            if (_report != null)
            {
                EditorGUILayout.HelpBox(_report, _reportType);
            }

            DrawStatus();
            DrawToolbar();
            DrawTree();
            DrawSelectionPanel();
            DrawAddPanel();
        }

        /// <summary>绘制标题、说明和资产选择框；没有资产时给出创建按钮。</summary>
        private void DrawHeader()
        {
            EditorGUILayout.LabelField("Unity 标签配置", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "这里维护点分标签名，例如 Unit.Player.Local。父标签不用写，登记时会自动补齐。\n" +
                "进入播放模式时整张表一次性登记进 TagService，业务只拿 TagId。",
                MessageType.Info);

            TagSettings picked = (TagSettings)EditorGUILayout.ObjectField(
                "配置文件", _settings, typeof(TagSettings), false);
            if (!ReferenceEquals(picked, _settings))
            {
                _settings = picked;
                _roots = null;
                _dirty = true;
                _selected = null;
                _renameTarget = string.Empty;
                _report = null;
            }

            if (_settings == null)
            {
                EditorGUILayout.HelpBox(
                    "还没有标签配置资产。点击下面的按钮在 " + DefaultAssetPath + " 创建一份默认配置。",
                    MessageType.Warning);
                if (GUILayout.Button("创建默认标签配置"))
                {
                    CreateDefaultAsset();
                }
            }
        }

        /// <summary>绘制条目数、容量需求和运行期预留输入框。</summary>
        private void DrawStatus()
        {
            EnsureCache();

            int extra = EditorGUILayout.IntField("运行期预留", _settings.ExtraCapacity);
            extra = Mathf.Max(0, extra);
            if (extra != _settings.ExtraCapacity)
            {
                _settings.ExtraCapacity = extra;
                _dirty = true;
                EditorUtility.SetDirty(_settings);
                EnsureCache();
            }

            EditorGUILayout.LabelField(
                "标签条目", _settings.Count + " 条（不含隐式父标签，隐式父标签也要占容量）");
            EditorGUILayout.LabelField("容量需求", _capacityCache + "（启动时 tagCapacity 不小于这个值）");

            string assetPath = AssetDatabase.GetAssetPath(_settings);
            if (!string.IsNullOrEmpty(assetPath) &&
                !string.Equals(assetPath, DefaultAssetPath, StringComparison.OrdinalIgnoreCase))
            {
                EditorGUILayout.HelpBox(
                    "这个资产不在默认路径 " + DefaultAssetPath + "，播放模式自动安装时读不到它。",
                    MessageType.Warning);
                if (GUILayout.Button("移动到默认路径"))
                {
                    MoveToDefaultPath(assetPath);
                }
            }
        }

        /// <summary>绘制搜索框和校验、运行时登记按钮。</summary>
        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal();
            _search = EditorGUILayout.TextField("搜索", _search);
            if (GUILayout.Button("清空", GUILayout.Width(48f)))
            {
                _search = string.Empty;
                GUI.FocusControl(null);
            }

            if (GUILayout.Button("校验", GUILayout.Width(56f)))
            {
                ValidateAll();
            }

            EditorGUILayout.EndHorizontal();

            IRuntime runtime = UnityRuntimeBootstrap.Runtime;
            using (new EditorGUI.DisabledScope(runtime == null))
            {
                if (GUILayout.Button(runtime == null ? "登记到运行时（先进入播放模式）" : "把整张表补登记到当前运行时"))
                {
                    RegisterToRuntime();
                }
            }
        }

        /// <summary>在滚动区域里绘制树；搜索文本非空时改为平铺显示匹配项。</summary>
        private void DrawTree()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MinHeight(180f));
            if (_search.Length == 0)
            {
                EnsureCache();
                DrawNodes(_roots, 0);
            }
            else
            {
                DrawFiltered();
            }

            EditorGUILayout.EndScrollView();
        }

        /// <summary>递归绘制一层节点，折叠箭头只出现在有子节点的行上。</summary>
        /// <param name="nodes">要绘制的节点列表，不得为 null。本方法只读取。</param>
        /// <param name="indent">缩进层级，从 0 开始。</param>
        private void DrawNodes(List<TagTreeNode> nodes, int indent)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                TagTreeNode node = nodes[i];
                Rect row = EditorGUILayout.GetControlRect(false, 18f);
                float x = row.x + indent * 14f;
                bool expanded = _expanded.Contains(node.FullName);

                if (node.Children.Count > 0)
                {
                    bool next = EditorGUI.Foldout(
                        new Rect(x, row.y, 14f, row.height), expanded, GUIContent.none, true);
                    if (next != expanded)
                    {
                        if (next)
                        {
                            _expanded.Add(node.FullName);
                        }
                        else
                        {
                            _expanded.Remove(node.FullName);
                        }
                    }

                    x += 14f;
                }

                float width = row.xMax - x;
                if (width <= 0f)
                {
                    continue;
                }

                bool isSelected = string.Equals(_selected, node.FullName, StringComparison.OrdinalIgnoreCase);
                string label = (isSelected ? "▶ " : "   ") +
                               (node.IsExplicit ? node.Segment : node.Segment + "   (隐式)");
                GUIStyle style = isSelected ? EditorStyles.boldLabel : EditorStyles.label;
                if (GUI.Button(new Rect(x, row.y, width, row.height), label, style))
                {
                    Select(node.FullName);
                }

                if (node.Children.Count > 0 && _expanded.Contains(node.FullName))
                {
                    DrawNodes(node.Children, indent + 1);
                }
            }
        }

        /// <summary>搜索时平铺绘制匹配的显式标签，命中不了任何条目时给出提示。</summary>
        private void DrawFiltered()
        {
            IReadOnlyList<string> tags = _settings.Tags;
            int shown = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                string tag = tags[i];
                if (string.IsNullOrWhiteSpace(tag))
                {
                    continue;
                }

                if (tag.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                shown++;
                string trimmed = tag.Trim();
                bool isSelected = string.Equals(_selected, trimmed, StringComparison.OrdinalIgnoreCase);
                GUIStyle style = isSelected ? EditorStyles.boldLabel : EditorStyles.label;
                if (GUILayout.Button((isSelected ? "▶ " : "   ") + trimmed, style))
                {
                    Select(trimmed);
                }
            }

            if (shown == 0)
            {
                EditorGUILayout.LabelField("没有匹配的标签。");
            }
        }

        /// <summary>绘制选中节点的重命名和删除操作。</summary>
        private void DrawSelectionPanel()
        {
            if (_selected == null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("在树上点一个标签，可以重命名或删除它和它的子标签。");
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("选中：" + _selected, EditorStyles.boldLabel);
            _renameTarget = EditorGUILayout.TextField("重命名（连带子标签）", _renameTarget);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("应用重命名"))
            {
                ApplyRename();
            }

            if (GUILayout.Button("删除选中及子标签"))
            {
                DeleteSelected();
            }

            EditorGUILayout.EndHorizontal();
        }

        /// <summary>绘制新增输入框：可以加到选中节点下，也可以作为根标签添加。</summary>
        private void DrawAddPanel()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("新增", EditorStyles.boldLabel);
            _newSegment = EditorGUILayout.TextField("段名 / 完整名", _newSegment);
            string trimmed = _newSegment.Trim();

            using (new EditorGUI.DisabledScope(trimmed.Length == 0 || _selected == null))
            {
                string label = _selected == null
                    ? "加到选中节点下（先选中父节点）"
                    : "加到 " + _selected + " 下";
                if (GUILayout.Button(label))
                {
                    AddTag(_selected + "." + trimmed);
                }
            }

            using (new EditorGUI.DisabledScope(trimmed.Length == 0))
            {
                if (GUILayout.Button("作为根标签添加"))
                {
                    AddTag(trimmed);
                }
            }
        }

        /// <summary>按需重建树和容量缓存。资产变化后由 <see cref="_dirty"/> 触发。</summary>
        private void EnsureCache()
        {
            if (!_dirty && _roots != null)
            {
                return;
            }

            _roots = TagTreeBuilder.Build(_settings.Tags);
            _capacityCache = _settings.ComputeTagCapacity();
            _dirty = false;
        }

        /// <summary>选中一个完整标签名，并同步重命名输入框。</summary>
        /// <param name="fullName">完整标签名，不得为 null。</param>
        private void Select(string fullName)
        {
            _selected = fullName;
            _renameTarget = fullName;
            _report = null;
            GUI.FocusControl(null);
        }

        /// <summary>新增一个标签，成功后排序、选中它并保存资产。</summary>
        /// <param name="name">完整或待拼接的点分名字，前后空白会被忽略。</param>
        private void AddTag(string name)
        {
            string error;
            if (!_settings.TryAdd(name, out error))
            {
                Report("新增失败：" + error, MessageType.Error);
                return;
            }

            _settings.Sort();
            _selected = name.Trim();
            _renameTarget = _selected;
            _newSegment = string.Empty;
            MarkDirty();
            Report("已添加：" + _selected, MessageType.Info);
        }

        /// <summary>把选中节点改名，后代同步替换前缀。</summary>
        private void ApplyRename()
        {
            int renamed;
            string error;
            if (!_settings.TryRenameWithDescendants(_selected, _renameTarget, out renamed, out error))
            {
                Report("重命名失败：" + error, MessageType.Error);
                return;
            }

            _selected = _renameTarget.Trim();
            _renameTarget = _selected;
            MarkDirty();
            Report("已重命名 " + renamed + " 条。", MessageType.Info);
        }

        /// <summary>确认后删除选中节点及其全部后代。</summary>
        private void DeleteSelected()
        {
            if (!EditorUtility.DisplayDialog(
                    "删除标签", "删除 " + _selected + " 及其全部子标签？", "删除", "取消"))
            {
                return;
            }

            int removed = _settings.RemoveWithDescendants(_selected);
            _selected = null;
            _renameTarget = string.Empty;
            MarkDirty();
            Report("已删除 " + removed + " 条。", MessageType.Info);
        }

        /// <summary>校验整张表：文件名非法和重复分别计数，给出第一个问题。</summary>
        private void ValidateAll()
        {
            IReadOnlyList<string> tags = _settings.Tags;
            HashSet<string> seen = new HashSet<string>(tags.Count, StringComparer.OrdinalIgnoreCase);
            int invalid = 0;
            int duplicates = 0;
            string firstProblem = null;

            for (int i = 0; i < tags.Count; i++)
            {
                string tag = tags[i];
                if (string.IsNullOrWhiteSpace(tag))
                {
                    invalid++;
                    if (firstProblem == null)
                    {
                        firstProblem = "第 " + (i + 1) + " 行是空名字";
                    }

                    continue;
                }

                string trimmed = tag.Trim();
                if (!seen.Add(trimmed))
                {
                    duplicates++;
                    if (firstProblem == null)
                    {
                        firstProblem = "重复：" + trimmed;
                    }

                    continue;
                }

                string error;
                if (!TagSettings.TryValidateName(trimmed, out error))
                {
                    invalid++;
                    if (firstProblem == null)
                    {
                        firstProblem = trimmed + "：" + error;
                    }
                }
            }

            EnsureCache();
            if (invalid == 0 && duplicates == 0)
            {
                Report(
                    "校验通过：" + _settings.Count + " 条标签，容量需求 " + _capacityCache + "。",
                    MessageType.Info);
                return;
            }

            Report(
                "发现 " + (invalid + duplicates) + " 个问题（非法 " + invalid + "，重复 " + duplicates +
                "）。第一个：" + firstProblem,
                MessageType.Error);
        }

        /// <summary>把整张表补登记进当前运行时。只在播放模式且组合根已安装时可用。</summary>
        private void RegisterToRuntime()
        {
            IRuntime runtime = UnityRuntimeBootstrap.Runtime;
            if (runtime == null)
            {
                Report("运行时还没安装，先进入播放模式。", MessageType.Warning);
                return;
            }

            int registered = _settings.RegisterAll(runtime.Tag);
            Report(
                "已登记 " + registered + " 条；容量 " + runtime.Tag.TagCapacity +
                "，当前 " + runtime.Tag.TagCount + "。",
                MessageType.Info);
        }

        /// <summary>标记资产已改并立即保存，然后重建树和容量缓存。</summary>
        private void MarkDirty()
        {
            _dirty = true;
            EditorUtility.SetDirty(_settings);
            AssetDatabase.SaveAssets();
            EnsureCache();
        }

        /// <summary>设置窗口底部的提示文本和级别。</summary>
        /// <param name="message">提示内容，不得为 null。</param>
        /// <param name="type">提示级别，决定 HelpBox 的图标和颜色。</param>
        private void Report(string message, MessageType type)
        {
            _report = message;
            _reportType = type;
            Repaint();
        }

        /// <summary>在默认 Resources 目录下创建空配置资产，并切换到这个资产。</summary>
        private void CreateDefaultAsset()
        {
            EnsureFolder("Assets", "Resources");
            EnsureFolder("Assets/Resources", "GameFramework");

            TagSettings settings = ScriptableObject.CreateInstance<TagSettings>();
            AssetDatabase.CreateAsset(settings, DefaultAssetPath);
            AssetDatabase.SaveAssets();

            _settings = settings;
            _dirty = true;
            _roots = null;
            _selected = null;
            _report = null;
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }

        /// <summary>把当前资产移动到默认 Resources 路径，保证播放模式自动安装读得到。</summary>
        /// <param name="oldPath">资产当前的工程内路径，不得为 null 或空。</param>
        private void MoveToDefaultPath(string oldPath)
        {
            EnsureFolder("Assets", "Resources");
            EnsureFolder("Assets/Resources", "GameFramework");

            string error = AssetDatabase.MoveAsset(oldPath, DefaultAssetPath);
            if (!string.IsNullOrEmpty(error))
            {
                Report("移动失败：" + error, MessageType.Error);
                return;
            }

            _dirty = true;
            _roots = null;
            Report("已移动到 " + DefaultAssetPath, MessageType.Info);
        }

        /// <summary>确保父目录下存在指定名字的子目录。只在创建默认资产时调用。</summary>
        /// <param name="parent">已存在的父目录，例如 <c>Assets/Resources</c>。</param>
        /// <param name="name">子目录名。</param>
        private static void EnsureFolder(string parent, string name)
        {
            string path = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(path))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
