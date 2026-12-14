using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Runtime.Tag;
using GameFramework.Tag;
using UnityEngine;

namespace GameFramework.Unity.Tag
{
    /// <summary>
    /// Unity 侧的标签配置资产，位于 Unity 层。设计师在编辑器里维护一份点分标签名列表，
    /// 进入播放模式时由 <see cref="GameFramework.Unity.Host.UnityRuntimeBootstrap"/> 一次性登记进
    /// <c>TagService</c>；业务只拿 <see cref="TagId"/>，运行期不再拼字符串、不再查哈希表。
    /// <para>
    /// 层：Unity 层。Core 的 <c>TagRegistry</c> 不知道这个资产，Runtime 的 <c>ITagService</c>
    /// 只接收登记请求；本类型是标签表在 Unity 侧的权威来源。
    /// </para>
    /// <para>
    /// 寿命与分配：资产由 Unity 导入时创建并常驻，属于启动期长生命。<see cref="Tags"/>、
    /// <see cref="Count"/>、<see cref="ExtraCapacity"/> 读取不分配；<see cref="ComputeTagCapacity"/>、
    /// <see cref="RegisterAll"/> 和编辑器侧的改名/删除属于冷路径，允许临时分配。
    /// </para>
    /// <para>
    /// 事件主题也登记在这里，按 <c>Event.</c> 前缀命名，例如 <c>Event.Battle.UnitDamaged</c>；
    /// 事件系统和标签系统共用同一个注册表，注册表容量必须同时覆盖玩法标签和事件主题。
    /// </para>
    /// <para>
    /// 线程：只在 Unity 主线程读取和修改，没有锁。运行期不再改资产，标签集合在进入播放模式时定型。
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "GameFramework/Tag Settings", fileName = "TagSettings")]
    public sealed class TagSettings : ScriptableObject
    {
        /// <summary>
        /// 默认加载路径（相对任一 <c>Resources</c> 目录，不含扩展名）。
        /// <c>UnityRuntimeBootstrap</c> 自动安装时按这个路径取资产，取不到就按空表启动。
        /// </summary>
        public const string DefaultResourcePath = "GameFramework/TagSettings";

        /// <summary>运行期额外登记的标签预留数量的默认值。</summary>
        public const int DefaultExtraCapacity = 64;

        /// <summary>
        /// 标签名字列表，编辑器里可增删。每项是完整的点分名字，例如 <c>Unit.Player.Local</c>
        /// 或事件主题 <c>Event.Battle.UnitDamaged</c>；隐式父标签不写在这里，登记时由注册表补齐。
        /// 由本资产持有，序列化保存。
        /// </summary>
        [SerializeField]
        [Tooltip("完整点分标签名或事件主题，例如 Unit.Player.Local、Event.Battle.UnitDamaged。父标签不用写，登记时自动补齐。")]
        private List<string> _tags = new List<string>(64);

        /// <summary>
        /// 标签容量在「去重前缀数」之外的额外预留，给运行期登记（配置加载、Lua 传字符串）留空间。
        /// 序列化保存，编辑器里可调；负值按 0 处理。
        /// </summary>
        [SerializeField]
        [Tooltip("运行期额外登记标签的预留数量，0 表示不留余量。")]
        private int _extraCapacity = DefaultExtraCapacity;

        /// <summary>标签名字列表，只读视图。元素可能为 null 或空白，登记时会跳过。</summary>
        public IReadOnlyList<string> Tags
        {
            get { return _tags; }
        }

        /// <summary>列表里的条目数量，未去重，也不含隐式父标签。</summary>
        public int Count
        {
            get { return _tags == null ? 0 : _tags.Count; }
        }

        /// <summary>运行期额外登记的预留数量。写入负值按 0 保存，只在编辑器改资产时写入。</summary>
        public int ExtraCapacity
        {
            get { return _extraCapacity < 0 ? 0 : _extraCapacity; }
            set { _extraCapacity = value < 0 ? 0 : value; }
        }

        /// <summary>
        /// 按默认路径从 <c>Resources</c> 取标签配置。冷路径，只在启动时调用一次。
        /// 没有放资产时返回 null，宿主按空表启动，不抛异常。
        /// </summary>
        /// <returns>找到的资产；没有时返回 null。资产由 Unity 持有，调用方不释放。</returns>
        public static TagSettings LoadDefault()
        {
            return Resources.Load<TagSettings>(DefaultResourcePath);
        }

        /// <summary>
        /// 计算登记整张表所需的标签容量：去重后的前缀数（含隐式父标签）加 <see cref="ExtraCapacity"/>。
        /// 冷路径，启动时算一次，编辑器窗口也用它显示容量需求。<c>GameRuntime</c> 的
        /// <c>tagCapacity</c> 必须不小于这个值，否则登记会在中途失败。
        /// </summary>
        /// <returns>至少为 1 的容量建议值。</returns>
        public int ComputeTagCapacity()
        {
            HashSet<string> prefixes = CollectPrefixes();
            int capacity = prefixes.Count + ExtraCapacity;
            return capacity > 0 ? capacity : 1;
        }

        /// <summary>
        /// 把整张表登记进标签服务。冷路径，只在组合根构造完成后调用一次；已登记的名字直接复用原句柄，
        /// 重复调用是空操作。非法名字和容量不足逐条写日志并跳过，不抛异常、不回滚已登记项。
        /// </summary>
        /// <param name="service">组合根持有的标签服务，不得为 null。本方法不持有它。</param>
        /// <returns>本次成功登记的条目数量，不含隐式父标签。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        public int RegisterAll(ITagService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            int registered = 0;
            int count = _tags == null ? 0 : _tags.Count;
            for (int i = 0; i < count; i++)
            {
                string tag = _tags[i];
                if (string.IsNullOrWhiteSpace(tag))
                {
                    continue;
                }

                string trimmed = tag.Trim();
                try
                {
                    if (service.Register(trimmed).IsValid)
                    {
                        registered++;
                    }
                    else
                    {
                        Log.Error("标签配置登记失败，容量不足，已跳过：{0}", trimmed);
                    }
                }
                catch (ArgumentException exception)
                {
                    Log.Error("标签配置里的名字不合法，已跳过：{0}（{1}）", trimmed, exception.Message);
                }
            }

            return registered;
        }

        /// <summary>
        /// 校验单个标签名并按 Core 注册表的规则给出失败原因。冷路径，只给编辑器窗口用；
        /// 直接构造一个临时 <see cref="TagRegistry"/> 走真实登记，保证校验规则与运行期完全一致。
        /// </summary>
        /// <param name="tag">待校验的完整名字，前后空白会被忽略。</param>
        /// <param name="error">校验失败时的原因；成功时为 null。</param>
        /// <returns>名字合法时返回 true。</returns>
        public static bool TryValidateName(string tag, out string error)
        {
            error = null;
            if (tag == null)
            {
                error = "标签名不能为 null。";
                return false;
            }

            string trimmed = tag.Trim();
            if (trimmed.Length == 0)
            {
                error = "标签名不能为空。";
                return false;
            }

            try
            {
                // 前缀数量不会超过字符数，用字符数加一作为临时容量一定够，不会写容量警告。
                TagRegistry registry = new TagRegistry(trimmed.Length + 1);
                registry.Register(trimmed);
                return true;
            }
            catch (ArgumentException exception)
            {
                error = exception.Message;
                return false;
            }
        }

        /// <summary>
        /// 计算去重后的前缀集合，包含隐式父标签。冷路径；返回的集合由调用方临时持有，用完即可回收。
        /// </summary>
        /// <returns>不区分大小写的前缀集合，至少为空集合。</returns>
        private HashSet<string> CollectPrefixes()
        {
            int count = _tags == null ? 0 : _tags.Count;
            HashSet<string> prefixes = new HashSet<string>(count * 3 + 1, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                string tag = _tags[i];
                if (string.IsNullOrWhiteSpace(tag))
                {
                    continue;
                }

                string trimmed = tag.Trim();
                int start = 0;
                while (start < trimmed.Length)
                {
                    int dot = trimmed.IndexOf('.', start);
                    int end = dot < 0 ? trimmed.Length : dot;
                    if (end > start)
                    {
                        prefixes.Add(trimmed.Substring(0, end));
                    }

                    if (dot < 0)
                    {
                        break;
                    }

                    start = dot + 1;
                }
            }

            return prefixes;
        }

#if UNITY_EDITOR
        /// <summary>
        /// 追加一个标签名，去重按不区分大小写比较。只在编辑器编译，由标签配置窗口调用。
        /// </summary>
        /// <param name="tag">完整点分名字，前后空白会被去掉。</param>
        /// <param name="error">失败原因；成功时为 null。</param>
        /// <returns>新增成功时返回 true；名字非法或已存在时返回 false，资产不变。</returns>
        public bool TryAdd(string tag, out string error)
        {
            if (!TryValidateName(tag, out error))
            {
                return false;
            }

            string trimmed = tag.Trim();
            int count = _tags == null ? 0 : _tags.Count;
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(_tags[i], trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    error = "标签已存在：" + trimmed;
                    return false;
                }
            }

            if (_tags == null)
            {
                _tags = new List<string>(64);
            }

            _tags.Add(trimmed);
            return true;
        }

        /// <summary>
        /// 删除一个标签及其全部后代。只在编辑器编译，由标签配置窗口调用。
        /// </summary>
        /// <param name="tag">要删除的完整名字，前后空白会被忽略。</param>
        /// <returns>实际删除的条目数量；没找到时返回 0。</returns>
        public int RemoveWithDescendants(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag) || _tags == null)
            {
                return 0;
            }

            string trimmed = tag.Trim();
            string prefix = trimmed + ".";
            int removed = 0;
            for (int i = _tags.Count - 1; i >= 0; i--)
            {
                string candidate = _tags[i];
                if (candidate == null)
                {
                    continue;
                }

                if (string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase) ||
                    candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    _tags.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>
        /// 重命名一个标签及其全部后代，保持层级结构。只在编辑器编译，由标签配置窗口调用。
        /// 新名字非法、和旧名字相同、或重命名后与表里其它标签重复时，资产保持不变。
        /// </summary>
        /// <param name="oldName">原完整名字，前后空白会被忽略。</param>
        /// <param name="newName">新完整名字，会先按注册表规则校验。</param>
        /// <param name="renamed">成功时写入实际改名的条目数量。</param>
        /// <param name="error">失败原因；成功时为 null。</param>
        /// <returns>改名成功时返回 true。</returns>
        public bool TryRenameWithDescendants(string oldName, string newName, out int renamed, out string error)
        {
            renamed = 0;
            if (string.IsNullOrWhiteSpace(oldName) || _tags == null)
            {
                error = "没有要重命名的标签。";
                return false;
            }

            if (!TryValidateName(newName, out error))
            {
                return false;
            }

            string oldTrimmed = oldName.Trim();
            string newTrimmed = newName.Trim();
            if (string.Equals(oldTrimmed, newTrimmed, StringComparison.OrdinalIgnoreCase))
            {
                error = "新名字和旧名字相同。";
                return false;
            }

            string prefix = oldTrimmed + ".";
            List<string> updated = new List<string>(_tags.Count);
            HashSet<string> seen = new HashSet<string>(_tags.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _tags.Count; i++)
            {
                string candidate = _tags[i];
                if (candidate == null)
                {
                    updated.Add(null);
                    continue;
                }

                string replaced = candidate;
                if (string.Equals(candidate, oldTrimmed, StringComparison.OrdinalIgnoreCase))
                {
                    replaced = newTrimmed;
                }
                else if (candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    replaced = newTrimmed + candidate.Substring(oldTrimmed.Length);
                }

                if (!seen.Add(replaced))
                {
                    error = "重命名后与已有标签重复：" + replaced;
                    return false;
                }

                if (!ReferenceEquals(replaced, candidate))
                {
                    renamed++;
                }

                updated.Add(replaced);
            }

            _tags.Clear();
            _tags.AddRange(updated);
            return true;
        }

        /// <summary>
        /// 按不区分大小写的字典序排序，保证资产里的顺序稳定、便于 diff。只在编辑器编译。
        /// </summary>
        public void Sort()
        {
            if (_tags != null)
            {
                _tags.Sort(StringComparer.OrdinalIgnoreCase);
            }
        }
#endif
    }
}
