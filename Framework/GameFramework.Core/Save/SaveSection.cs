using System;
using System.Collections.Generic;

namespace GameFramework.Save
{
    /// <summary>
    /// 存档文档里的一个分节，位于 Core。分节同时持有若干带键的值和若干子分节，形成一棵可嵌套的树；
    /// 顶层分节按业务模块划分，例如 <c>player</c>、<c>world</c>、<c>settings</c>。
    /// <para>
    /// 职责：只做键值容器和类型读写，不做编码、不做版本迁移、不碰文件。编码由 <see cref="SaveDocumentCodec"/> 完成。
    /// 键区分大小写，不做父子路径解析；需要在 Lua 里按路径取值的场景由桥展开成嵌套分节。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="SaveDocument"/> 或父分节持有。值字典和子分节字典在第一次写入时按容量创建，
    /// 之后随分节存活；存档是冷路径，允许分配。<see cref="SetString"/> 和 <see cref="SetBytes"/> 不复制调用方的数据，
    /// 写入方在文档交给存档模块后不得再改这些对象。
    /// </para>
    /// <para>
    /// 线程：只在主拍读写，没有锁。读写文件时整份文档交给工作线程，交给之后调用方不得再改。
    /// </para>
    /// </summary>
    public sealed class SaveSection
    {
        /// <summary>单个键名或分节名的最大字符数。解码时超过这个长度按格式错误拒绝。</summary>
        public const int MaxNameLength = 256;

        /// <summary>本分节的名字。根分节是空字符串，其余由写入方指定。</summary>
        private readonly string _name;

        /// <summary>值字典的初始容量。第一次写入时按这个容量创建，避免连续扩容。</summary>
        private readonly int _valueCapacity;

        /// <summary>子分节字典的初始容量。第一次创建子分节时使用。</summary>
        private readonly int _childCapacity;

        /// <summary>键到值的映射。没有写入过任何值时保持 null。</summary>
        private Dictionary<string, SaveValue>? _values;

        /// <summary>名字到子分节的映射。没有子分节时保持 null。</summary>
        private Dictionary<string, SaveSection>? _children;

        /// <summary>
        /// 创建一个分节。构造属于冷路径分配，只分配名字引用，不分配字典。
        /// </summary>
        /// <param name="name">分节名，可为空字符串（根分节），不得为 null。</param>
        /// <param name="valueCapacity">值字典初始容量，必须大于 0。</param>
        /// <param name="childCapacity">子分节字典初始容量，必须大于 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        /// <exception cref="ArgumentOutOfRangeException">任一容量小于等于 0。</exception>
        public SaveSection(string name, int valueCapacity = 8, int childCapacity = 4)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (valueCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(valueCapacity));
            }

            if (childCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(childCapacity));
            }

            _name = name;
            _valueCapacity = valueCapacity;
            _childCapacity = childCapacity;
        }

        /// <summary>分节名。根分节返回空字符串。</summary>
        public string Name
        {
            get { return _name; }
        }

        /// <summary>本分节直接持有的值的数量，不含子分节里的值。</summary>
        public int ValueCount
        {
            get { return _values == null ? 0 : _values.Count; }
        }

        /// <summary>子分节数量。</summary>
        public int ChildCount
        {
            get { return _children == null ? 0 : _children.Count; }
        }

        /// <summary>写入一个 32 位整数。已存在同名键时覆盖，类型一并替换。</summary>
        /// <param name="key">键名，不得为 null 或空，长度不超过 <see cref="MaxNameLength"/>。</param>
        /// <param name="value">要保存的值。</param>
        public void SetInt(string key, int value)
        {
            SetInteger(key, SaveValueType.Int, value);
        }

        /// <summary>写入一个 64 位整数。已存在同名键时覆盖。</summary>
        /// <param name="key">键名，不得为 null 或空。</param>
        /// <param name="value">要保存的值。</param>
        public void SetLong(string key, long value)
        {
            SetInteger(key, SaveValueType.Long, value);
        }

        /// <summary>写入一个单精度浮点。已存在同名键时覆盖。</summary>
        /// <param name="key">键名，不得为 null 或空。</param>
        /// <param name="value">要保存的值。</param>
        public void SetFloat(string key, float value)
        {
            SetNumber(key, SaveValueType.Float, value);
        }

        /// <summary>写入一个双精度浮点。已存在同名键时覆盖。</summary>
        /// <param name="key">键名，不得为 null 或空。</param>
        /// <param name="value">要保存的值。</param>
        public void SetDouble(string key, double value)
        {
            SetNumber(key, SaveValueType.Double, value);
        }

        /// <summary>写入一个布尔。已存在同名键时覆盖。</summary>
        /// <param name="key">键名，不得为 null 或空。</param>
        /// <param name="value">要保存的值。</param>
        public void SetBool(string key, bool value)
        {
            SetInteger(key, SaveValueType.Bool, value ? 1L : 0L);
        }

        /// <summary>
        /// 写入一个文本。传 null 时按空字符串保存。本方法不复制字符串，字符串本身不可变，可以安全共享。
        /// </summary>
        /// <param name="key">键名，不得为 null 或空。</param>
        /// <param name="value">要保存的文本，可为 null。</param>
        public void SetString(string key, string? value)
        {
            ValidateKey(key);
            SaveValue entry = default;
            entry.Type = SaveValueType.String;
            entry.Text = value ?? string.Empty;
            SetValue(key, entry);
        }

        /// <summary>
        /// 写入一段原始字节。传 null 时按零长度保存。本方法不复制数组，交给文档后调用方不得再改。
        /// </summary>
        /// <param name="key">键名，不得为 null 或空。</param>
        /// <param name="value">要保存的字节，可为 null。</param>
        public void SetBytes(string key, byte[]? value)
        {
            ValidateKey(key);
            SaveValue entry = default;
            entry.Type = SaveValueType.Bytes;
            entry.Bytes = value ?? Array.Empty<byte>();
            SetValue(key, entry);
        }

        /// <summary>按整数读取。键不存在、类型不是整数或超出 32 位范围时返回 false，不抛异常。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryGetInt(string key, out int value)
        {
            value = 0;
            SaveValue entry;
            if (!TryGetValue(key, out entry) ||
                (entry.Type != SaveValueType.Int && entry.Type != SaveValueType.Long))
            {
                return false;
            }

            if (entry.Integer < int.MinValue || entry.Integer > int.MaxValue)
            {
                return false;
            }

            value = (int)entry.Integer;
            return true;
        }

        /// <summary>按长整数读取。键不存在或类型不是整数时返回 false。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryGetLong(string key, out long value)
        {
            value = 0;
            SaveValue entry;
            if (!TryGetValue(key, out entry) ||
                (entry.Type != SaveValueType.Int && entry.Type != SaveValueType.Long))
            {
                return false;
            }

            value = entry.Integer;
            return true;
        }

        /// <summary>按单精度读取。键不存在或类型不是浮点时返回 false。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryGetFloat(string key, out float value)
        {
            value = 0f;
            SaveValue entry;
            if (!TryGetValue(key, out entry) ||
                (entry.Type != SaveValueType.Float && entry.Type != SaveValueType.Double))
            {
                return false;
            }

            value = (float)entry.Number;
            return true;
        }

        /// <summary>按双精度读取。键不存在或类型不是浮点时返回 false。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的值；失败时写入 0。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryGetDouble(string key, out double value)
        {
            value = 0d;
            SaveValue entry;
            if (!TryGetValue(key, out entry) ||
                (entry.Type != SaveValueType.Float && entry.Type != SaveValueType.Double))
            {
                return false;
            }

            value = entry.Number;
            return true;
        }

        /// <summary>按布尔读取。键不存在或类型不是布尔时返回 false。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的值；失败时写入 false。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryGetBool(string key, out bool value)
        {
            value = false;
            SaveValue entry;
            if (!TryGetValue(key, out entry) || entry.Type != SaveValueType.Bool)
            {
                return false;
            }

            value = entry.Integer != 0L;
            return true;
        }

        /// <summary>按文本读取。键不存在或类型不是文本时返回 false。返回的字符串归本分节所有。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的文本；失败时写入空字符串。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryGetString(string key, out string value)
        {
            value = string.Empty;
            SaveValue entry;
            if (!TryGetValue(key, out entry) || entry.Type != SaveValueType.String)
            {
                return false;
            }

            value = entry.Text ?? string.Empty;
            return true;
        }

        /// <summary>
        /// 按字节读取。键不存在或类型不是字节时返回 false。返回的数组归本分节所有，调用方不得修改。
        /// </summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的字节；失败时写入 null。</param>
        /// <returns>读取成功返回 true。</returns>
        public bool TryGetBytes(string key, out byte[]? value)
        {
            value = null;
            SaveValue entry;
            if (!TryGetValue(key, out entry) || entry.Type != SaveValueType.Bytes)
            {
                return false;
            }

            value = entry.Bytes;
            return true;
        }

        /// <summary>读取整数，缺失或类型不符时返回默认值。不会抛异常。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="defaultValue">缺失时使用的值。</param>
        /// <returns>读到的值或默认值。</returns>
        public int GetInt(string key, int defaultValue = 0)
        {
            int value;
            return TryGetInt(key, out value) ? value : defaultValue;
        }

        /// <summary>读取长整数，缺失或类型不符时返回默认值。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="defaultValue">缺失时使用的值。</param>
        /// <returns>读到的值或默认值。</returns>
        public long GetLong(string key, long defaultValue = 0L)
        {
            long value;
            return TryGetLong(key, out value) ? value : defaultValue;
        }

        /// <summary>读取单精度浮点，缺失或类型不符时返回默认值。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="defaultValue">缺失时使用的值。</param>
        /// <returns>读到的值或默认值。</returns>
        public float GetFloat(string key, float defaultValue = 0f)
        {
            float value;
            return TryGetFloat(key, out value) ? value : defaultValue;
        }

        /// <summary>读取双精度浮点，缺失或类型不符时返回默认值。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="defaultValue">缺失时使用的值。</param>
        /// <returns>读到的值或默认值。</returns>
        public double GetDouble(string key, double defaultValue = 0d)
        {
            double value;
            return TryGetDouble(key, out value) ? value : defaultValue;
        }

        /// <summary>读取布尔，缺失或类型不符时返回默认值。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="defaultValue">缺失时使用的值。</param>
        /// <returns>读到的值或默认值。</returns>
        public bool GetBool(string key, bool defaultValue = false)
        {
            bool value;
            return TryGetBool(key, out value) ? value : defaultValue;
        }

        /// <summary>读取文本，缺失或类型不符时返回默认值。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="defaultValue">缺失时使用的文本，不得为 null。</param>
        /// <returns>读到的文本或默认值。</returns>
        public string GetString(string key, string defaultValue = "")
        {
            string value;
            return TryGetString(key, out value) ? value : defaultValue;
        }

        /// <summary>读取字节，缺失或类型不符时返回 null。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <returns>读到的字节或 null。</returns>
        public byte[]? GetBytes(string key)
        {
            byte[]? value;
            return TryGetBytes(key, out value) ? value : null;
        }

        /// <summary>判断本分节是否直接持有这个键。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <returns>存在返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 null。</exception>
        public bool ContainsKey(string key)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            return _values != null && _values.ContainsKey(key);
        }

        /// <summary>
        /// 读取一个键的值类型。给不知道存了什么类型的调用方按类型分派，例如 Lua 桥把分节转成表。
        /// </summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="type">键存在时写入它的类型，不存在时写 <see cref="SaveValueType.None"/>。</param>
        /// <returns>键存在返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 null。</exception>
        public bool TryGetValueType(string key, out SaveValueType type)
        {
            type = SaveValueType.None;
            SaveValue value;
            if (!TryGetValue(key, out value))
            {
                return false;
            }

            type = value.Type;
            return true;
        }

        /// <summary>
        /// 移除一个键。移除只删引用，不释放字符串或数组；调用方自己管理它们的寿命。
        /// </summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <returns>确实移除了键返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 null。</exception>
        public bool Remove(string key)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            return _values != null && _values.Remove(key);
        }

        /// <summary>清空本分节的直接值和所有子分节，保留字典容量以便复用。</summary>
        public void Clear()
        {
            _values?.Clear();
            _children?.Clear();
        }

        /// <summary>
        /// 取子分节，不存在时创建。构造属于冷路径分配，只在第一次创建这个子分节时发生。
        /// </summary>
        /// <param name="name">子分节名，不得为 null 或空，长度不超过 <see cref="MaxNameLength"/>。</param>
        /// <returns>已存在的或新建的子分节，归本分节所有。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        /// <exception cref="ArgumentException">名字为空或过长。</exception>
        public SaveSection GetOrAddChild(string name)
        {
            ValidateName(name);
            if (_children == null)
            {
                _children = new Dictionary<string, SaveSection>(_childCapacity, StringComparer.Ordinal);
            }

            SaveSection? child;
            if (_children.TryGetValue(name, out child))
            {
                return child;
            }

            child = new SaveSection(name, _valueCapacity, _childCapacity);
            _children.Add(name, child);
            return child;
        }

        /// <summary>取子分节，不存在时返回 null。</summary>
        /// <param name="name">子分节名，不得为 null。</param>
        /// <returns>子分节或 null。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        public SaveSection? GetChild(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            SaveSection? child;
            return _children != null && _children.TryGetValue(name, out child) ? child : null;
        }

        /// <summary>取子分节，不存在时返回 false。</summary>
        /// <param name="name">子分节名，不得为 null。</param>
        /// <param name="child">找到时写入子分节，否则写入 null。</param>
        /// <returns>存在返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        public bool TryGetChild(string name, out SaveSection? child)
        {
            child = GetChild(name);
            return child != null;
        }

        /// <summary>移除一个子分节。只摘引用，不递归清空；需要回收内容时先自己 <see cref="Clear"/>。</summary>
        /// <param name="name">子分节名，不得为 null。</param>
        /// <returns>确实移除返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        public bool RemoveChild(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            return _children != null && _children.Remove(name);
        }

        /// <summary>
        /// 把本分节的键名拷贝到调用方给的列表，先清空列表。给遍历和确定性编码用，不分配集合。
        /// </summary>
        /// <param name="destination">目标列表，不得为 null；本方法先清空它。</param>
        /// <exception cref="ArgumentNullException"><paramref name="destination"/> 为 null。</exception>
        public void CopyKeys(List<string> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();
            if (_values == null)
            {
                return;
            }

            foreach (KeyValuePair<string, SaveValue> pair in _values)
            {
                destination.Add(pair.Key);
            }
        }

        /// <summary>
        /// 把子分节名拷贝到调用方给的列表，先清空列表。给遍历和确定性编码用，不分配集合。
        /// </summary>
        /// <param name="destination">目标列表，不得为 null；本方法先清空它。</param>
        /// <exception cref="ArgumentNullException"><paramref name="destination"/> 为 null。</exception>
        public void CopyChildNames(List<string> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();
            if (_children == null)
            {
                return;
            }

            foreach (KeyValuePair<string, SaveSection> pair in _children)
            {
                destination.Add(pair.Key);
            }
        }

        /// <summary>
        /// 按类型和值取内部条目。只由文档编解码和同程序集的分节编解码器使用。
        /// </summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="value">读到的条目；失败时写入默认条目。</param>
        /// <returns>存在返回 true。</returns>
        internal bool TryGetValue(string key, out SaveValue value)
        {
            value = default;
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            return _values != null && _values.TryGetValue(key, out value);
        }

        /// <summary>
        /// 直接写入一个内部条目。只由文档编解码使用。
        /// </summary>
        /// <param name="key">键名，必须已经校验过。</param>
        /// <param name="value">要写入的条目。</param>
        internal void SetValue(string key, SaveValue value)
        {
            if (_values == null)
            {
                _values = new Dictionary<string, SaveValue>(_valueCapacity, StringComparer.Ordinal);
            }

            _values[key] = value;
        }

        /// <summary>写入整数值，覆盖同名键。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="type">整数类型标签，只能是 Int、Long 或 Bool。</param>
        /// <param name="value">要保存的整数值。</param>
        private void SetInteger(string key, SaveValueType type, long value)
        {
            ValidateKey(key);
            SaveValue entry = default;
            entry.Type = type;
            entry.Integer = value;
            SetValue(key, entry);
        }

        /// <summary>写入浮点值，覆盖同名键。</summary>
        /// <param name="key">键名，不得为 null。</param>
        /// <param name="type">浮点类型标签，只能是 Float 或 Double。</param>
        /// <param name="value">要保存的浮点值。</param>
        private void SetNumber(string key, SaveValueType type, double value)
        {
            ValidateKey(key);
            SaveValue entry = default;
            entry.Type = type;
            entry.Number = value;
            SetValue(key, entry);
        }

        /// <summary>校验键名：非 null、非空、不超过长度上限。</summary>
        /// <param name="key">待校验的键名。</param>
        /// <exception cref="ArgumentNullException"><paramref name="key"/> 为 null。</exception>
        /// <exception cref="ArgumentException">键名为空或过长。</exception>
        private static void ValidateKey(string key)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            if (key.Length == 0)
            {
                throw new ArgumentException("存档键不能为空。", nameof(key));
            }

            if (key.Length > MaxNameLength)
            {
                throw new ArgumentException("存档键超过长度上限。", nameof(key));
            }
        }

        /// <summary>校验分节名：非 null、非空、不超过长度上限。</summary>
        /// <param name="name">待校验的分节名。</param>
        /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
        /// <exception cref="ArgumentException">名字为空或过长。</exception>
        private static void ValidateName(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (name.Length == 0)
            {
                throw new ArgumentException("存档分节名不能为空。", nameof(name));
            }

            if (name.Length > MaxNameLength)
            {
                throw new ArgumentException("存档分节名超过长度上限。", nameof(name));
            }
        }
    }
}
