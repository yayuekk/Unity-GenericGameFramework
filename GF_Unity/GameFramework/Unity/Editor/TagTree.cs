using System;
using System.Collections.Generic;

namespace GameFramework.Unity.EditorTools
{
    /// <summary>
    /// 标签配置窗口里的一棵树节点，位于 Unity 编辑器程序集。由 <see cref="TagTreeBuilder"/> 按点分名字
    /// 构造，只服务编辑器界面，运行期不存在。
    /// <para>
    /// 分配：节点和子节点列表在窗口重建树时创建，属于编辑器冷路径；不参与 Unity 运行时。
    /// </para>
    /// </summary>
    internal sealed class TagTreeNode
    {
        /// <summary>当前段的短名字，例如 <c>Player</c>。整棵树里同一个父节点下不会重复。</summary>
        public readonly string Segment;

        /// <summary>从根开始的完整名字，例如 <c>Unit.Player.Local</c>。选中和改名都用它。</summary>
        public readonly string FullName;

        /// <summary>子节点，按添加顺序保存；配置表排序后即为字典序。</summary>
        public readonly List<TagTreeNode> Children;

        /// <summary>
        /// 配置表里是否明确写了这个名字。false 表示只是别的标签带来的隐式父标签，删除时不能单独删。
        /// </summary>
        public bool IsExplicit;

        /// <summary>创建一个树节点，此时还没有子节点、也不是显式标签。</summary>
        /// <param name="segment">当前段的短名字，不得为 null。</param>
        /// <param name="fullName">从根开始的完整名字，不得为 null。</param>
        public TagTreeNode(string segment, string fullName)
        {
            Segment = segment;
            FullName = fullName;
            Children = new List<TagTreeNode>(4);
        }
    }

    /// <summary>
    /// 把扁平的标签名列表整理成树，位于 Unity 编辑器程序集。只给 <see cref="TagSettingsWindow"/> 用，
    /// 每次配置变化后重建一次。
    /// <para>
    /// 分配：每次重建都会分配节点和字典，属于编辑器冷路径，不进构建产物。
    /// </para>
    /// </summary>
    internal static class TagTreeBuilder
    {
        /// <summary>
        /// 按点分段构造树。空行跳过；中间段的节点标记为非显式；最后一段标记为显式。
        /// 同一个名字重复出现时只保留一次。
        /// </summary>
        /// <param name="tags">标签名列表，可为空集合。本方法只读取，不持有。</param>
        /// <returns>根节点列表，按首次出现顺序排列；没有有效标签时为空列表。</returns>
        public static List<TagTreeNode> Build(IReadOnlyList<string> tags)
        {
            List<TagTreeNode> roots = new List<TagTreeNode>(8);
            if (tags == null || tags.Count == 0)
            {
                return roots;
            }

            Dictionary<string, TagTreeNode> byName =
                new Dictionary<string, TagTreeNode>(tags.Count * 2, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < tags.Count; i++)
            {
                string tag = tags[i];
                if (string.IsNullOrWhiteSpace(tag))
                {
                    continue;
                }

                string trimmed = tag.Trim();
                TagTreeNode parent = null;
                int start = 0;
                while (start < trimmed.Length)
                {
                    int dot = trimmed.IndexOf('.', start);
                    int end = dot < 0 ? trimmed.Length : dot;
                    if (end == start)
                    {
                        // 非法名字里的空段：编辑器校验会报出来，这里跳过避免断树。
                        if (dot < 0)
                        {
                            break;
                        }

                        start = dot + 1;
                        continue;
                    }

                    string segment = trimmed.Substring(start, end - start);
                    string fullName = parent == null ? segment : parent.FullName + "." + segment;

                    TagTreeNode node;
                    if (!byName.TryGetValue(fullName, out node))
                    {
                        node = new TagTreeNode(segment, fullName);
                        byName.Add(fullName, node);
                        if (parent == null)
                        {
                            roots.Add(node);
                        }
                        else
                        {
                            parent.Children.Add(node);
                        }
                    }

                    parent = node;
                    if (dot < 0)
                    {
                        break;
                    }

                    start = dot + 1;
                }

                if (parent != null)
                {
                    parent.IsExplicit = true;
                }
            }

            return roots;
        }
    }
}
