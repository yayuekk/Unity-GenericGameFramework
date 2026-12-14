using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GameFramework.Logging;
using GameFramework.Unity.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace GameFramework.Unity.EditorTools
{
    /// <summary>
    /// UI 视图预制体根节点的检视面板，位于 Unity 编辑器层。在默认字段下面提供「UI 层级」下拉框
    /// 和「扫描并生成 Lua」按钮：层级下拉框直接替换预制体根节点挂的视图基类，扫描按钮按节点命名前缀
    /// 收集组件，写入视图脚本的标记段；View / Controller / Model 不存在时生成带注释的骨架。
    /// <para>
    /// 职责：编辑器工具，只改组件类型和 Lua 文件，不改节点树。生成段用 <c>GF_UI_BIND</c> 标记包住，
    /// 重复生成只替换标记之间，业务代码留在标记外。扫描同时给出未生成的原因，方便排查前缀拼错、
    /// 组件挂错节点或缺少 TMP 的情况。
    /// </para>
    /// <para>寿命与分配：只在编辑器点击按钮时执行，属于冷路径，允许临时分配和文件 IO。线程：编辑器主线程。</para>
    /// </summary>
    [CustomEditor(typeof(UIViewBase), true)]
    public sealed class UIViewEditor : Editor
    {
        /// <summary>生成段开始标记。工具只认这一行，手工改动会导致下次生成找不到替换位置。</summary>
        private const string BeginMarker = "-- >>> BEGIN GF_UI_BIND (auto-generated, do not edit)";

        /// <summary>生成段结束标记。</summary>
        private const string EndMarker = "-- <<< END GF_UI_BIND";

        /// <summary>默认 Lua 源码根目录，和 <see cref="UIViewBase.LuaSourceRoot"/> 的默认值一致。</summary>
        private const string DefaultLuaSourceRoot = "Assets/GameFramework/Lua";

        /// <summary>层级下拉框的显示项，下标 0 是子视图，1 到 7 对应七个正式层级。</summary>
        private static readonly string[] LayerOptions = BuildLayerOptions();

        /// <summary>前缀规则，先匹配长前缀，避免 Img_ 抢走 Image_。</summary>
        private static readonly PrefixRule[] Rules = BuildRules();

        /// <summary>面板提示用的前缀摘要，静态构造一次，避免每次重绘都拼字符串。</summary>
        private static readonly string RuleSummary = BuildRuleSummary();

        /// <summary>最近一次扫描的明细，只用于面板显示，不参与生成。</summary>
        private readonly List<ScanRow> _rows = new List<ScanRow>(32);

        /// <summary>是否已经扫描过，决定面板是否显示明细列表。</summary>
        private bool _hasScanned;

        /// <summary>最近一次扫描的匹配数量，面板标题显示用。</summary>
        private int _matchCount;

        /// <summary>最近一次扫描的跳过数量。</summary>
        private int _skipCount;

        /// <summary>上次面板宽度变化时重绘，交给 Unity 默认实现。</summary>
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            UIViewBase view = target as UIViewBase;
            if (view == null)
            {
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("UI 信息", EditorStyles.boldLabel);
            if (DrawLayerSelector(view))
            {
                // 组件已经被替换，this.target 失效，等 Unity 重建检视面板。
                return;
            }

            EditorGUILayout.LabelField("当前层级", UILayers.GetDisplayName(view.Layer));
            EditorGUILayout.LabelField("层级排序号", UILayers.GetSortingOrder(view.Layer, UILayers.DefaultSortingStart, UILayers.DefaultSortingStep).ToString());
            EditorGUILayout.LabelField("Lua 模块", string.IsNullOrEmpty(view.LuaModule) ? "（纯 C# 视图）" : view.LuaModule);
            EditorGUILayout.LabelField("缓  存", view.CacheEnabled ? "关闭后进入缓存" : "关闭即卸载");
            EditorGUILayout.LabelField("组件匹配", _hasScanned ? _matchCount + " 个，跳过 " + _skipCount + " 个" : "未扫描");

            EditorGUILayout.HelpBox(
                "层级由根节点挂的视图基类决定。改动上面的下拉框会替换组件类型（保留全部序列化设置：Lua 模块、"
                + "源码目录和缓存开关）。子视图必须挂 UIChildView，根视图必须选七个正式层级之一。\n\n"
                + "扫描按子节点命名前缀生成 OnBindComponents，前缀不区分大小写，长前缀优先：\n"
                + RuleSummary + "\n"
                + "命中前缀但节点上缺少对应组件、或去掉前缀后名字为空时不会生成，原因显示在下方扫描结果里。",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("扫描组件（预览）"))
            {
                ScanAndReport(view);
            }

            if (GUILayout.Button("扫描并生成 Lua"))
            {
                ScanAndReport(view);
                Generate(view);
            }

            EditorGUILayout.EndHorizontal();

            if (_hasScanned)
            {
                DrawScanRows();
            }
        }

        /// <summary>绘制层级下拉框；用户改动时替换组件类型，不在运行时写覆盖值。</summary>
        /// <param name="view">当前视图，不得为 null。</param>
        /// <returns>用户改了层级并替换了组件时返回 true，调用方应立即结束本次绘制。</returns>
        private static bool DrawLayerSelector(UIViewBase view)
        {
            UILayer current = view.Layer;
            int currentIndex = (int)current + 1;
            int selectedIndex = EditorGUILayout.Popup("UI 层级", currentIndex, LayerOptions);
            if (selectedIndex == currentIndex)
            {
                return false;
            }

            UILayer selected = selectedIndex <= 0 ? UILayer.None : (UILayer)(selectedIndex - 1);
            return SwitchLayerComponent(view, selected);
        }

        /// <summary>
        /// 把预制体根节点上的视图组件换成目标层级的基类，并复制全部序列化字段。
        /// 先加新组件再复制字段，复制成功后才删旧组件；失败时回滚新组件。预制体资源走
        /// <see cref="UnityEngine.Object.DestroyImmediate"/>，场景对象走 Undo，两类都可撤回。
        /// </summary>
        /// <param name="view">旧组件，不得为 null。</param>
        /// <param name="layer">目标层级。</param>
        private static bool SwitchLayerComponent(UIViewBase view, UILayer layer)
        {
            Type targetType = UILayers.GetViewType(layer);
            if (targetType == null || view == null || view.GetType() == targetType)
            {
                return false;
            }

            GameObject go = view.gameObject;
            if (PrefabUtility.IsPartOfPrefabInstance(go) && !PrefabUtility.IsPartOfPrefabAsset(go))
            {
                EditorUtility.DisplayDialog(
                    "切换 UI 层级",
                    "当前对象是预制体实例，直接在场景里换组件不会写回预制体。\n\n"
                    + "请在 Project 窗口双击打开预制体资源，在预制体编辑模式里切换层级，保存后再回到场景。",
                    "知道了");
                return false;
            }

            bool isAsset = PrefabUtility.IsPartOfPrefabAsset(go);
            SerializedObject oldObject = new SerializedObject(view);
            Component addedComponent = null;
            try
            {
                if (!isAsset)
                {
                    Undo.IncrementCurrentGroup();
                    Undo.SetCurrentGroupName("切换 UI 层级");
                }

                addedComponent = isAsset ? go.AddComponent(targetType) : Undo.AddComponent(go, targetType);
                if (!(addedComponent is UIViewBase added))
                {
                    throw new InvalidOperationException("无法添加组件：" + targetType.Name);
                }

                SerializedObject newObject = new SerializedObject(added);
                SerializedProperty source = oldObject.GetIterator();
                bool enterChildren = true;
                while (source.NextVisible(enterChildren))
                {
                    enterChildren = false;
                    if (source.propertyPath == "m_Script")
                    {
                        continue;
                    }

                    if (newObject.FindProperty(source.propertyPath) == null)
                    {
                        continue;
                    }

                    newObject.CopyFromSerializedProperty(source);
                }

                newObject.ApplyModifiedPropertiesWithoutUndo();

                if (isAsset)
                {
                    UnityEngine.Object.DestroyImmediate(view, true);
                }
                else
                {
                    Undo.DestroyObjectImmediate(view);
                }

                EditorUtility.SetDirty(go);
                Selection.activeGameObject = go;
                Log.Info("UI 层级已切换为 " + layer + "：" + go.name + " → " + targetType.Name);
                return true;
            }
            catch (Exception exception)
            {
                if (addedComponent != null)
                {
                    if (isAsset)
                    {
                        UnityEngine.Object.DestroyImmediate(addedComponent, true);
                    }
                    else
                    {
                        Undo.DestroyObjectImmediate(addedComponent);
                    }
                }

                Log.Error("UI 层级切换失败：");
                Log.Error(exception);
                EditorUtility.DisplayDialog(
                    "切换 UI 层级",
                    "切换失败：" + exception.Message + "\n\n旧组件仍保留，可以重试或在预制体资源里手工切换。",
                    "知道了");
                return false;
            }
        }

        /// <summary>菜单入口：对当前选中的视图预制体执行生成。只处理第一个选中对象。</summary>
        [MenuItem("GameFramework/UI/扫描选中视图并生成 Lua")]
        private static void GenerateSelected()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null)
            {
                EditorUtility.DisplayDialog("UI 自动绑定", "先在 Hierarchy 里选中一个视图预制体根节点。", "知道了");
                return;
            }

            UIViewBase view = selected.GetComponent<UIViewBase>();
            if (view == null)
            {
                EditorUtility.DisplayDialog("UI 自动绑定", "选中对象没有挂 UIViewBase 派生组件。", "知道了");
                return;
            }

            Generate(view);
        }

        /// <summary>扫描并在面板上显示明细，不写文件。</summary>
        /// <param name="view">目标视图，不得为 null。</param>
        private void ScanAndReport(UIViewBase view)
        {
            try
            {
                _rows.Clear();
                _matchCount = 0;
                _skipCount = 0;
                ScanNode(view.transform, view.transform, _rows);
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i].Matched)
                    {
                        _matchCount++;
                    }
                    else
                    {
                        _skipCount++;
                    }
                }

                _hasScanned = true;
                Repaint();
            }
            catch (Exception exception)
            {
                Log.Error("UI 扫描失败：");
                Log.Error(exception);
                EditorUtility.DisplayDialog("UI 自动绑定", exception.Message, "知道了");
            }
        }

        /// <summary>扫描并写入 Lua 文件。任何异常只弹窗和写日志，不破坏已有文件。</summary>
        /// <param name="view">目标视图组件，不得为 null。</param>
        private static void Generate(UIViewBase view)
        {
            if (string.IsNullOrEmpty(view.LuaModule))
            {
                EditorUtility.DisplayDialog("UI 自动绑定", "Lua 模块路径为空，先填写例如 app.ui.main_menu.MainMenuView。", "知道了");
                return;
            }

            try
            {
                List<ScanRow> rows = new List<ScanRow>(32);
                ScanNode(view.transform, view.transform, rows);

                List<ScanRow> matched = new List<ScanRow>(rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i].Matched)
                    {
                        matched.Add(rows[i]);
                    }
                }

                string root = ResolveLuaRoot(view.LuaSourceRoot);
                string viewPath = ResolveModulePath(root, view.LuaModule);
                string controllerPath = ResolveModulePath(root, view.LuaModule + "Controller");
                string modelPath = ResolveModulePath(root, view.LuaModule + "Model");

                string className = GetClassName(view.LuaModule);
                string block = BuildBindBlock(className, matched);
                WriteView(viewPath, className, view.LuaModule, block);
                WriteSkeletonIfMissing(controllerPath, BuildControllerSkeleton(className, view.LuaModule));
                WriteSkeletonIfMissing(modelPath, BuildModelSkeleton(className, view.LuaModule));

                AssetDatabase.Refresh();
                Log.Info("UI 自动绑定完成：" + view.LuaModule + "，匹配 " + matched.Count + " 个组件。");
                EditorUtility.DisplayDialog(
                    "UI 自动绑定",
                    "已生成 " + matched.Count + " 个组件绑定。\n跳过 " + (rows.Count - matched.Count) + " 个节点，详情看 Inspector 的扫描结果。",
                    "知道了");
            }
            catch (Exception exception)
            {
                Log.Error("UI 自动绑定失败：");
                Log.Error(exception);
                EditorUtility.DisplayDialog("UI 自动绑定", exception.Message, "知道了");
            }
        }

        /// <summary>在面板上列出匹配和跳过的节点，跳过的带原因。</summary>
        private void DrawScanRows()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("扫描结果", EditorStyles.boldLabel);
            for (int i = 0; i < _rows.Count; i++)
            {
                ScanRow row = _rows[i];
                if (row.Matched)
                {
                    EditorGUILayout.LabelField(row.Path, "self." + row.FieldName + " = " + row.FindMethod
                        + (string.IsNullOrEmpty(row.LuaType) ? string.Empty : "  [" + row.LuaType + "]"));
                }
                else
                {
                    EditorGUILayout.HelpBox(row.Path + "：" + row.Reason, MessageType.Warning);
                }
            }
        }

        /// <summary>递归扫描子节点。根节点自身不参与绑定，只报告它是否带前缀。</summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="current">当前节点。</param>
        /// <param name="rows">结果列表。</param>
        private static void ScanNode(Transform root, Transform current, List<ScanRow> rows)
        {
            if (current != root)
            {
                PrefixRule rule = MatchRule(current.name);
                if (rule != null)
                {
                    ScanRow row = BuildRow(root, current, rule);
                    rows.Add(row);
                }
            }

            for (int i = 0; i < current.childCount; i++)
            {
                ScanNode(root, current.GetChild(i), rows);
            }
        }

        /// <summary>按前缀表匹配节点名，忽略大小写，长前缀优先。</summary>
        /// <param name="nodeName">节点名。</param>
        /// <returns>命中的规则；未命中返回 null。</returns>
        private static PrefixRule MatchRule(string nodeName)
        {
            if (string.IsNullOrEmpty(nodeName))
            {
                return null;
            }

            for (int i = 0; i < Rules.Length; i++)
            {
                PrefixRule rule = Rules[i];
                if (nodeName.Length > rule.Prefix.Length
                    && nodeName.StartsWith(rule.Prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return rule;
                }
            }

            return null;
        }

        /// <summary>校验组件是否真的挂在节点上，并生成字段名和路径。</summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="node">命中的节点。</param>
        /// <param name="rule">命中的前缀规则。</param>
        /// <returns>扫描行，组件缺失时 <see cref="ScanRow.Matched"/> 为 false。</returns>
        private static ScanRow BuildRow(Transform root, Transform node, PrefixRule rule)
        {
            ScanRow row = new ScanRow();
            row.Path = GetRelativePath(root, node);
            row.SourceName = node.name;
            row.FieldName = ToFieldName(node.name.Substring(rule.Prefix.Length));
            row.FindMethod = rule.FindMethod;
            row.TypeExpression = rule.TypeExpression;
            row.LuaType = rule.LuaType;

            if (row.FieldName.Length == 0)
            {
                row.Reason = "节点名去掉前缀后为空";
                return row;
            }

            Type componentType = rule.ComponentType;
            if (componentType == null && !string.IsNullOrEmpty(rule.ComponentTypeName))
            {
                componentType = ResolveType(rule.ComponentTypeName);
                if (componentType == null)
                {
                    row.Reason = "找不到类型 " + rule.ComponentTypeName + "，项目可能没有安装这个包";
                    return row;
                }
            }

            if (componentType != null && node.GetComponent(componentType) == null)
            {
                row.Reason = "节点上没有 " + componentType.Name + " 组件（前缀 " + rule.Prefix + "）";
                return row;
            }

            row.Matched = true;
            row.Reason = null;
            return row;
        }

        /// <summary>把节点名后缀转成小写开头的 Lua 字段名，过滤非法字符并避开 Lua 关键字。</summary>
        /// <param name="raw">去掉前缀后的节点名。</param>
        /// <returns>合法字段名，不会返回空字符串。</returns>
        private static string ToFieldName(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(raw.Length);
            builder.Append(char.ToLowerInvariant(raw[0]));
            for (int i = 1; i < raw.Length; i++)
            {
                char c = raw[i];
                bool valid = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
                builder.Append(valid ? c : '_');
            }

            char first = builder[0];
            if (!((first >= 'a' && first <= 'z') || first == '_'))
            {
                builder.Insert(0, '_');
            }

            string name = builder.ToString();
            if (IsLuaKeyword(name))
            {
                name = "_" + name;
            }

            return name;
        }

        /// <summary>判断字段名是否与 Lua 关键字冲突。</summary>
        /// <param name="name">候选字段名。</param>
        /// <returns>冲突返回 true。</returns>
        private static bool IsLuaKeyword(string name)
        {
            switch (name)
            {
                case "and":
                case "break":
                case "do":
                case "else":
                case "elseif":
                case "end":
                case "false":
                case "for":
                case "function":
                case "goto":
                case "if":
                case "in":
                case "local":
                case "nil":
                case "not":
                case "or":
                case "repeat":
                case "return":
                case "then":
                case "true":
                case "until":
                case "while":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>取子节点相对视图根节点的路径，用 <c>/</c> 分隔。</summary>
        /// <param name="root">视图根节点。</param>
        /// <param name="current">子节点。</param>
        /// <returns>相对路径。</returns>
        private static string GetRelativePath(Transform root, Transform current)
        {
            if (current == root)
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(current.name);
            Transform parent = current.parent;
            while (parent != null && parent != root)
            {
                builder.Insert(0, '/');
                builder.Insert(0, parent.name);
                parent = parent.parent;
            }

            return builder.ToString();
        }

        /// <summary>生成标记段文本。字段名去重后按深度优先顺序输出，每行带节点名和 EmmyLua 类型注释。</summary>
        /// <param name="className">视图类名。</param>
        /// <param name="rows">已匹配的扫描行。</param>
        /// <returns>标记段文本，行尾是 <c>\n</c>。</returns>
        private static string BuildBindBlock(string className, List<ScanRow> rows)
        {
            Dictionary<string, int> names = new Dictionary<string, int>(rows.Count);
            StringBuilder builder = new StringBuilder(512);
            builder.Append(BeginMarker).Append('\n');
            builder.Append("-- 由 UIViewEditor 生成，重新生成只替换这一段；字段名小写开头，查找方法 PascalCase，\n");
            builder.Append("-- 每行上面是节点名和 EmmyLua 类型，写代码时能直接看到这是哪个组件。\n");
            builder.Append("function ").Append(className).Append(":OnBindComponents()\n");
            for (int i = 0; i < rows.Count; i++)
            {
                ScanRow row = rows[i];
                string fieldName = UniqueFieldName(row.FieldName, names);
                builder.Append("    --- ").Append(row.SourceName).Append('\n');
                if (!string.IsNullOrEmpty(row.LuaType))
                {
                    builder.Append("    ---@type ").Append(row.LuaType).Append('\n');
                }

                builder.Append("    self.").Append(fieldName).Append(" = self:").Append(row.FindMethod)
                    .Append("(\"").Append(row.Path).Append('"');
                if (!string.IsNullOrEmpty(row.TypeExpression))
                {
                    builder.Append(", ").Append(row.TypeExpression);
                }

                builder.Append(")\n");
            }

            builder.Append("end\n");
            builder.Append(EndMarker).Append('\n');
            return builder.ToString();
        }

        /// <summary>保证同一视图内字段名不重名，重复时追加 2、3 等数字。</summary>
        /// <param name="name">基础字段名。</param>
        /// <param name="names">已用名字计数。</param>
        /// <returns>唯一的字段名。</returns>
        private static string UniqueFieldName(string name, Dictionary<string, int> names)
        {
            int count;
            if (!names.TryGetValue(name, out count))
            {
                names.Add(name, 1);
                return name;
            }

            count++;
            names[name] = count;
            return name + count;
        }

        /// <summary>写出视图脚本：文件不存在时生成完整骨架，存在时只替换标记段。</summary>
        /// <param name="path">视图脚本绝对路径。</param>
        /// <param name="className">视图类名。</param>
        /// <param name="modulePath">Lua 模块路径。</param>
        /// <param name="block">标记段文本。</param>
        private static void WriteView(string path, string className, string modulePath, string block)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!File.Exists(path))
            {
                File.WriteAllText(path, BuildViewSkeleton(className, modulePath, block), new UTF8Encoding(false));
                return;
            }

            string content = File.ReadAllText(path);
            int begin = content.IndexOf(BeginMarker, StringComparison.Ordinal);
            int end = content.IndexOf(EndMarker, StringComparison.Ordinal);
            if (begin >= 0 && end > begin)
            {
                int endLine = content.IndexOf('\n', end);
                if (endLine < 0)
                {
                    endLine = content.Length;
                }
                else
                {
                    endLine++;
                }

                string updated = content.Substring(0, begin) + block + content.Substring(endLine);
                File.WriteAllText(path, updated, new UTF8Encoding(false));
                return;
            }

            // 没有标记时插到最后一个 return 之前，避免破坏模块返回值。
            int returnIndex = content.LastIndexOf("\nreturn ", StringComparison.Ordinal);
            if (returnIndex < 0 && content.StartsWith("return ", StringComparison.Ordinal))
            {
                returnIndex = 0;
            }

            if (returnIndex >= 0)
            {
                content = content.Insert(returnIndex + 1, block + "\n");
            }
            else
            {
                content = content + "\n" + block;
            }

            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        /// <summary>文件不存在时写入骨架；已存在时保持原样，不覆盖业务代码。</summary>
        /// <param name="path">脚本绝对路径。</param>
        /// <param name="content">骨架内容。</param>
        private static void WriteSkeletonIfMissing(string path, string content)
        {
            if (File.Exists(path))
            {
                return;
            }

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        /// <summary>
        /// 生成视图骨架：写明 MVC 关系、生命周期和自动清理规则，并给出事件、控件和子视图的写法。
        /// </summary>
        /// <param name="className">视图类名。</param>
        /// <param name="modulePath">Lua 模块路径。</param>
        /// <param name="block">标记段文本。</param>
        /// <returns>完整 Lua 文件内容。</returns>
        private static string BuildViewSkeleton(string className, string modulePath, string block)
        {
            StringBuilder builder = new StringBuilder(1600);
            builder.Append("-- ").Append(modulePath).Append('\n');
            builder.Append("-- 由 UI 自动绑定工具生成；GF_UI_BIND 标记段由工具维护，标记外的代码可以自由修改。\n--\n");
            builder.Append("-- 职责：MVC 里的 V，只做界面表现和输入，不保存业务数据，也不直接持有 Model。\n");
            builder.Append("-- 状态：self.state / self:GetState()，取值 UIView.State.None / Loading / Loaded / Showing / Hidden / Unloading / Unloaded / Failed。\n");
            builder.Append("-- 取控制器：local controller = self:GetController()\n");
            builder.Append("--   controller:GetView()    Lua 视图表；controller:GetHost()  C# 视图\n");
            builder.Append("--   controller:GetState()   当前状态；controller:IsShowing()  是否显示中\n");
            builder.Append("-- 取模型：local model = controller:GetModel()  -- 视图不直接持有 Model，数据读写都经过 controller\n");
            builder.Append("-- 生命周期：OnInit → OnBindComponents → OnStateChanged(Loading) → OnShow → OnUpdate … → OnHide → OnUnload\n");
            builder.Append("-- 自动清理：On / BindButton / BindToggle / BindSlider / BindScroll / BindInput / BindDropdown /\n");
            builder.Append("--   BindTmpInput / BindTmpDropdown / BindPointer / CreateChild 在隐藏时自动取消或销毁，不需要手动反注册。\n");
            builder.Append("-- 绑定参数：第一个参数既可以传路径字符串，也可以传 OnBindComponents 里已经缓存的组件，\n");
            builder.Append("--   例如 self:BindButton(self.close, handler)；传组件时不再按路径查找。\n");
            builder.Append("-- 常用查找：FindImage / FindRawImage / FindText / FindButton / FindToggle / FindSlider / FindScrollRect /\n");
            builder.Append("--   FindInput / FindDropdown / FindCanvasGroup / FindAnimator / FindRect / FindObject / FindComponent。\n");
            builder.Append("-- 关闭：self:Close() 隐藏并进入缓存；self:CloseImmediate() 立即卸载；子视图两个方法都只销毁自己。\n\n");
            builder.Append("local class = require 'core.Class'\n");
            builder.Append("local UIView = require 'core.ui.View'\n\n");
            builder.Append("local ").Append(className).Append(" = class('").Append(className).Append("', UIView)\n\n");
            builder.Append("--- 初始化：只执行一次，做本地状态准备，此时组件还没绑定。\n");
            builder.Append("function ").Append(className).Append(":OnInit()\n");
            builder.Append("    UIView.OnInit(self)\n");
            builder.Append("end\n\n");
            builder.Append("--- 显示：每次显示都执行（包括缓存复活），事件和控件监听写在这里。\n");
            builder.Append("--- @param fromCache boolean\n");
            builder.Append("function ").Append(className).Append(":OnShow(fromCache)\n");
            builder.Append("    UIView.OnShow(self, fromCache)\n\n");
            builder.Append("    -- local controller = self:GetController()\n");
            builder.Append("    -- self:On(\"Event.UI.BagChanged\", function(view) end)\n");
            builder.Append("    -- self:BindButton(self.close, function(view) controller:Close() end)  -- 用 OnBindComponents 缓存的组件\n");
            builder.Append("    -- self:BindButton(\"Panel/Btn_Close\", function(view) controller:Close() end)  -- 也可以传路径\n");
            builder.Append("end\n\n");
            builder.Append("--- 隐藏：此时事件和子视图还没清空，适合保存状态或停计时器。\n");
            builder.Append("--- @param willCache boolean\n");
            builder.Append("function ").Append(className).Append(":OnHide(willCache)\n");
            builder.Append("    UIView.OnHide(self, willCache)\n");
            builder.Append("end\n\n");
            builder.Append("--- 每拍：只在显示中执行，禁止分配和查找组件。\n");
            builder.Append("--- @param deltaSeconds number\n");
            builder.Append("function ").Append(className).Append(":OnUpdate(deltaSeconds)\n");
            builder.Append("    UIView.OnUpdate(self, deltaSeconds)\n");
            builder.Append("end\n\n");
            builder.Append("--- 卸载：之后 Lua 表、事件和子视图全部释放，不要访问界面对象。\n");
            builder.Append("function ").Append(className).Append(":OnUnload()\n");
            builder.Append("    UIView.OnUnload(self)\n");
            builder.Append("end\n\n");
            builder.Append("--- 状态变化：需要观察 Loading / Hidden / Unloaded 等状态时重写。\n");
            builder.Append("--- @param status integer UIView.State 中的值\n");
            builder.Append("function ").Append(className).Append(":OnStateChanged(status)\n");
            builder.Append("    UIView.OnStateChanged(self, status)\n");
            builder.Append("end\n\n");
            builder.Append(block).Append('\n');
            builder.Append("return ").Append(className).Append('\n');
            return builder.ToString();
        }

        /// <summary>生成控制器骨架，写明它持有的视图、宿主、模型和状态。</summary>
        /// <param name="viewClassName">视图类名，用于派生控制器名。</param>
        /// <param name="modulePath">Lua 模块路径。</param>
        /// <returns>完整 Lua 文件内容。</returns>
        private static string BuildControllerSkeleton(string viewClassName, string modulePath)
        {
            string className = viewClassName + "Controller";
            StringBuilder builder = new StringBuilder(1600);
            builder.Append("-- ").Append(modulePath).Append("Controller\n");
            builder.Append("-- 由 UI 自动绑定工具生成；业务逻辑写在这里。\n--\n");
            builder.Append("-- 职责：MVC 里的 C，唯一能改 Model 的地方。常驻单例，跨界面隐藏和卸载保留。\n");
            builder.Append("-- 创建：框架按模块路径 + Controller 调 UI_MainController:Instance()，不要自己 new。\n");
            builder.Append("-- 基类维护的字段：\n");
            builder.Append("--   self.view  Lua 视图表，可调用视图方法；界面卸载后为 nil\n");
            builder.Append("--   self.host  C# UIViewBase，可读 Transform / GameObject / 层级 / IsChild\n");
            builder.Append("--   self.model Model 单例，数据读写都走这里\n");
            builder.Append("--   self.state 当前视图状态整数，取值见 UIView.State\n");
            builder.Append("-- 访问器：self:GetView() / self:GetHost() / self:GetModel() / self:GetState() / self:IsShowing()\n");
            builder.Append("-- 状态回调：Showing → OnViewShown，Hidden → OnViewHidden，Unloaded → OnViewUnloaded，Failed → OnViewFailed\n\n");
            builder.Append("local class = require 'core.Class'\n");
            builder.Append("local UIController = require 'core.ui.Controller'\n");
            builder.Append("local UIView = require 'core.ui.View'  -- 只用 UIView.State 常量\n\n");
            builder.Append("local ").Append(className).Append(" = class('").Append(className).Append("', UIController)\n\n");
            builder.Append("--- 初始化：第一次绑定界面时执行一次，self.view / self.host / self.model 已可用。\n");
            builder.Append("function ").Append(className).Append(":OnInit()\n");
            builder.Append("    UIController.OnInit(self)\n");
            builder.Append("    -- local model = self:GetModel()\n");
            builder.Append("end\n\n");
            builder.Append("--- 状态变化：需要精细区分状态时重写这里，否则用下面的快捷钩子。\n");
            builder.Append("--- @param status integer UIView.State 中的值\n");
            builder.Append("function ").Append(className).Append(":OnViewStatusChanged(status)\n");
            builder.Append("    UIController.OnViewStatusChanged(self, status)\n");
            builder.Append("    -- if status == UIView.State.Hidden then\n");
            builder.Append("    -- end\n");
            builder.Append("end\n\n");
            builder.Append("--- 界面开始显示。\n");
            builder.Append("function ").Append(className).Append(":OnViewShown()\n");
            builder.Append("end\n\n");
            builder.Append("--- 界面隐藏，控制器保留，下次显示会再次收到 OnViewShown。\n");
            builder.Append("function ").Append(className).Append(":OnViewHidden()\n");
            builder.Append("end\n\n");
            builder.Append("--- 界面卸载：self.view / self.host 已清空，模型数据保留。\n");
            builder.Append("function ").Append(className).Append(":OnViewUnloaded()\n");
            builder.Append("end\n\n");
            builder.Append("--- 界面初始化失败：实例已归还，控制器仍常驻。\n");
            builder.Append("function ").Append(className).Append(":OnViewFailed()\n");
            builder.Append("end\n\n");
            builder.Append("--- 每拍：只在界面显示中执行。\n");
            builder.Append("--- @param deltaSeconds number\n");
            builder.Append("function ").Append(className).Append(":OnUpdate(deltaSeconds)\n");
            builder.Append("    UIController.OnUpdate(self, deltaSeconds)\n");
            builder.Append("end\n\n");
            builder.Append("--- 关闭：Lua 桥关闭时执行一次。\n");
            builder.Append("function ").Append(className).Append(":OnShutdown()\n");
            builder.Append("    UIController.OnShutdown(self)\n");
            builder.Append("end\n\n");
            builder.Append("return ").Append(className).Append('\n');
            return builder.ToString();
        }

        /// <summary>生成模型骨架，写明数据职责和访问规则。</summary>
        /// <param name="viewClassName">视图类名，用于派生模型名。</param>
        /// <param name="modulePath">Lua 模块路径。</param>
        /// <returns>完整 Lua 文件内容。</returns>
        private static string BuildModelSkeleton(string viewClassName, string modulePath)
        {
            string className = viewClassName + "Model";
            StringBuilder builder = new StringBuilder(1200);
            builder.Append("-- ").Append(modulePath).Append("Model\n");
            builder.Append("-- 由 UI 自动绑定工具生成；数据放在这里。\n--\n");
            builder.Append("-- 职责：MVC 里的 M。常驻单例，只保存数据，不持有视图、组件和 Transform。\n");
            builder.Append("-- 创建：框架按模块路径 + Model 调 UI_MainModel:Instance()，不要自己 new。\n");
            builder.Append("-- 访问规则：视图不直接持有模型，通过 self:GetController():GetModel() 或 controller:GetModel() 读写。\n");
            builder.Append("-- 状态：self:GetState() 返回最近一次视图状态；OnViewStatusChanged 收到 Loading / Showing / Hidden / Unloaded。\n");
            builder.Append("-- 数据变化：Controller 主动刷新 View；跨界面广播用 self:On(\"Event.X\", handler)，关闭时自动取消。\n\n");
            builder.Append("local class = require 'core.Class'\n");
            builder.Append("local UIModel = require 'core.ui.Model'\n\n");
            builder.Append("local ").Append(className).Append(" = class('").Append(className).Append("', UIModel)\n\n");
            builder.Append("--- 初始化：只执行一次，适合拉配置、注册数据事件。\n");
            builder.Append("function ").Append(className).Append(":OnInit()\n");
            builder.Append("    UIModel.OnInit(self)\n");
            builder.Append("    self.items = nil  -- 示例：界面数据\n");
            builder.Append("end\n\n");
            builder.Append("--- 关闭：Lua 桥关闭时执行一次，释放常驻数据。\n");
            builder.Append("function ").Append(className).Append(":OnShutdown()\n");
            builder.Append("    UIModel.OnShutdown(self)\n");
            builder.Append("    self.items = nil\n");
            builder.Append("end\n\n");
            builder.Append("--- 视图状态变化：需要跟着界面状态准备或收尾数据时重写。\n");
            builder.Append("--- @param status integer UIView.State 中的值\n");
            builder.Append("function ").Append(className).Append(":OnViewStatusChanged(status)\n");
            builder.Append("    UIModel.OnViewStatusChanged(self, status)\n");
            builder.Append("end\n\n");
            builder.Append("return ").Append(className).Append('\n');
            return builder.ToString();
        }

        /// <summary>解析 Lua 源码根目录为绝对路径。</summary>
        /// <param name="luaSourceRoot">配置里的根目录，相对项目根或 Assets。</param>
        /// <returns>绝对目录路径。</returns>
        private static string ResolveLuaRoot(string luaSourceRoot)
        {
            string root = string.IsNullOrEmpty(luaSourceRoot) ? DefaultLuaSourceRoot : luaSourceRoot;
            if (Path.IsPathRooted(root))
            {
                return root;
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, root.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>把点分模块路径转成脚本绝对路径。</summary>
        /// <param name="luaRoot">Lua 源码根目录绝对路径。</param>
        /// <param name="modulePath">点分模块路径。</param>
        /// <returns>脚本绝对路径，带 <c>.lua</c> 后缀。</returns>
        private static string ResolveModulePath(string luaRoot, string modulePath)
        {
            string relative = modulePath.Replace('.', Path.DirectorySeparatorChar) + ".lua";
            return Path.Combine(luaRoot, relative);
        }

        /// <summary>取模块路径最后一段作为类名。</summary>
        /// <param name="modulePath">点分模块路径。</param>
        /// <returns>类名。</returns>
        private static string GetClassName(string modulePath)
        {
            int index = modulePath.LastIndexOf('.');
            return index < 0 ? modulePath : modulePath.Substring(index + 1);
        }

        /// <summary>按完整类型名在已加载程序集里查类型；编辑器冷路径，找不到返回 null。</summary>
        /// <param name="fullName">完整类型名，例如 <c>TMPro.TextMeshProUGUI</c>。</param>
        /// <returns>类型或 null。</returns>
        private static Type ResolveType(string fullName)
        {
            Type type = Type.GetType(fullName);
            if (type != null)
            {
                return type;
            }

            System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                type = assemblies[i].GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }

        /// <summary>构造层级下拉框选项，下标 0 是子视图。</summary>
        /// <returns>显示文本数组。</returns>
        private static string[] BuildLayerOptions()
        {
            string[] options = new string[UILayers.Count + 1];
            options[0] = "子视图（不占层级）";
            for (int i = 0; i < UILayers.Count; i++)
            {
                options[i + 1] = UILayers.GetDisplayName((UILayer)i);
            }

            return options;
        }

        /// <summary>把前缀规则整理成面板提示文本，命中顺序和实际扫描一致。</summary>
        /// <returns>前缀说明，例如 <c>Image_/Img_ → FindImage(Image)</c>。</returns>
        private static string BuildRuleSummary()
        {
            StringBuilder builder = new StringBuilder(320);
            int index = 0;
            while (index < Rules.Length)
            {
                PrefixRule first = Rules[index];
                StringBuilder prefixes = new StringBuilder(first.Prefix);
                int next = index + 1;
                while (next < Rules.Length
                    && Rules[next].ComponentType == first.ComponentType
                    && Rules[next].FindMethod == first.FindMethod
                    && string.Equals(Rules[next].ComponentTypeName, first.ComponentTypeName, StringComparison.Ordinal))
                {
                    prefixes.Append('/').Append(Rules[next].Prefix);
                    next++;
                }

                if (builder.Length > 0)
                {
                    builder.Append("；");
                }

                string typeName = first.ComponentType != null ? first.ComponentType.Name : first.ComponentTypeName;
                builder.Append(prefixes).Append(" → ").Append(first.FindMethod)
                    .Append('(').Append(typeName ?? "GameObject").Append(')');
                index = next;
            }

            builder.Append("。字段名取去掉前缀的节点名并转小写开头。");
            return builder.ToString();
        }

        /// <summary>构造前缀规则表。长前缀放前面，避免 Img_ 抢走 Image_。</summary>
        /// <returns>规则数组。</returns>
        private static PrefixRule[] BuildRules()
        {
            return new[]
            {
                new PrefixRule("RImg_", "FindRawImage", typeof(RawImage), null, "UnityEngine.UI.RawImage"),
                new PrefixRule("RawImg_", "FindRawImage", typeof(RawImage), null, "UnityEngine.UI.RawImage"),
                new PrefixRule("Image_", "FindImage", typeof(Image), null, "UnityEngine.UI.Image"),
                new PrefixRule("Img_", "FindImage", typeof(Image), null, "UnityEngine.UI.Image"),
                new PrefixRule("TInp_", "FindComponent", null, "TMPro.TMP_InputField", "TMPro.TMP_InputField", "typeof(CS.TMPro.TMP_InputField)"),
                new PrefixRule("TMPInput_", "FindComponent", null, "TMPro.TMP_InputField", "TMPro.TMP_InputField", "typeof(CS.TMPro.TMP_InputField)"),
                new PrefixRule("TDrop_", "FindComponent", null, "TMPro.TMP_Dropdown", "TMPro.TMP_Dropdown", "typeof(CS.TMPro.TMP_Dropdown)"),
                new PrefixRule("TMPDropdown_", "FindComponent", null, "TMPro.TMP_Dropdown", "TMPro.TMP_Dropdown", "typeof(CS.TMPro.TMP_Dropdown)"),
                new PrefixRule("Txt_", "FindComponent", null, "TMPro.TextMeshProUGUI", "TMPro.TextMeshProUGUI", "typeof(CS.TMPro.TextMeshProUGUI)"),
                new PrefixRule("Text_", "FindText", typeof(Text), null, "UnityEngine.UI.Text"),
                new PrefixRule("Label_", "FindText", typeof(Text), null, "UnityEngine.UI.Text"),
                new PrefixRule("Button_", "FindButton", typeof(Button), null, "UnityEngine.UI.Button"),
                new PrefixRule("Btn_", "FindButton", typeof(Button), null, "UnityEngine.UI.Button"),
                new PrefixRule("Toggle_", "FindToggle", typeof(Toggle), null, "UnityEngine.UI.Toggle"),
                new PrefixRule("Tog_", "FindToggle", typeof(Toggle), null, "UnityEngine.UI.Toggle"),
                new PrefixRule("Slider_", "FindSlider", typeof(Slider), null, "UnityEngine.UI.Slider"),
                new PrefixRule("Sld_", "FindSlider", typeof(Slider), null, "UnityEngine.UI.Slider"),
                new PrefixRule("Scroll_", "FindScrollRect", typeof(ScrollRect), null, "UnityEngine.UI.ScrollRect"),
                new PrefixRule("Scr_", "FindScrollRect", typeof(ScrollRect), null, "UnityEngine.UI.ScrollRect"),
                new PrefixRule("Input_", "FindInput", typeof(InputField), null, "UnityEngine.UI.InputField"),
                new PrefixRule("Inp_", "FindInput", typeof(InputField), null, "UnityEngine.UI.InputField"),
                new PrefixRule("Dropdown_", "FindDropdown", typeof(Dropdown), null, "UnityEngine.UI.Dropdown"),
                new PrefixRule("Drop_", "FindDropdown", typeof(Dropdown), null, "UnityEngine.UI.Dropdown"),
                new PrefixRule("Canvas_", "FindCanvasGroup", typeof(CanvasGroup), null, "UnityEngine.CanvasGroup"),
                new PrefixRule("Can_", "FindCanvasGroup", typeof(CanvasGroup), null, "UnityEngine.CanvasGroup"),
                new PrefixRule("Animator_", "FindAnimator", typeof(Animator), null, "UnityEngine.Animator"),
                new PrefixRule("Ani_", "FindAnimator", typeof(Animator), null, "UnityEngine.Animator"),
                new PrefixRule("Rect_", "FindRect", typeof(RectTransform), null, "UnityEngine.RectTransform"),
                new PrefixRule("Tra_", "FindRect", typeof(RectTransform), null, "UnityEngine.RectTransform"),
                new PrefixRule("Obj_", "FindObject", null, null, "UnityEngine.GameObject"),
                new PrefixRule("Go_", "FindObject", null, null, "UnityEngine.GameObject"),
            };
        }

        /// <summary>一条命名前缀规则。组件类型为 null 时用类型名在已加载程序集里解析。</summary>
        private sealed class PrefixRule
        {
            /// <summary>节点名前缀，忽略大小写。</summary>
            public readonly string Prefix;

            /// <summary>生成的 Lua 查找方法名。</summary>
            public readonly string FindMethod;

            /// <summary>要求节点挂的组件类型；null 表示只按类型名解析。</summary>
            public readonly Type ComponentType;

            /// <summary>组件完整类型名，给 TMP 等不在 Unity 程序集里的类型使用。</summary>
            public readonly string ComponentTypeName;

            /// <summary>生成到 Lua 的 <c>---@type</c> 注释里的 EmmyLua 类型名，例如 <c>UnityEngine.UI.Image</c>。</summary>
            public readonly string LuaType;

            /// <summary>生成到 Lua 的第二个参数表达式，可为空。</summary>
            public readonly string TypeExpression;

            /// <summary>创建一条规则。</summary>
            /// <param name="prefix">节点名前缀。</param>
            /// <param name="findMethod">Lua 查找方法名。</param>
            /// <param name="componentType">组件类型，可为 null。</param>
            /// <param name="componentTypeName">组件完整类型名，可为 null。</param>
            /// <param name="luaType">EmmyLua 类型名，可为 null；为 null 时不生成类型注释。</param>
            /// <param name="typeExpression">Lua 类型表达式，可为 null。</param>
            public PrefixRule(string prefix, string findMethod, Type componentType, string componentTypeName, string luaType, string typeExpression = null)
            {
                Prefix = prefix;
                FindMethod = findMethod;
                ComponentType = componentType;
                ComponentTypeName = componentTypeName;
                LuaType = luaType;
                TypeExpression = typeExpression;
            }
        }

        /// <summary>扫描结果的一行：匹配成功带字段名，跳过带原因。</summary>
        private sealed class ScanRow
        {
            /// <summary>相对视图根节点的路径。</summary>
            public string Path;

            /// <summary>节点原始名，生成注释用。</summary>
            public string SourceName;

            /// <summary>生成的 Lua 字段名。</summary>
            public string FieldName;

            /// <summary>生成的 Lua 查找方法名。</summary>
            public string FindMethod;

            /// <summary>第二个参数表达式，可为空。</summary>
            public string TypeExpression;

            /// <summary>EmmyLua 类型名，生成 <c>---@type</c> 注释用，可为空。</summary>
            public string LuaType;

            /// <summary>是否生成绑定。</summary>
            public bool Matched;

            /// <summary>跳过原因；匹配成功时为 null。</summary>
            public string Reason;
        }
    }
}
