using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Runtime.Save;
using GameFramework.Save;
using XLua;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的存档入口，位于 XLua 层。把 <see cref="SaveService"/> 的槽位读写收成 Lua 表：
    /// 读档把整份文档转成一张嵌套表，写档把传入的表重建为整份文档。
    /// <para>
    /// 职责：做 Lua 表与 <see cref="SaveDocument"/> 之间的双向转换，并持有异步读档回调。
    /// 文件格式、轮换、校验、加密和刷盘仍由存档模块完成，本类型不碰文件和字节。
    /// </para>
    /// <para>
    /// 数据形状：顶层分节就是表的键，分节里的值也直接是键。数字统一按 Lua 数字传递，
    /// 整数写回时按 <see cref="long"/> 保存，浮点按 <see cref="double"/> 保存，字符串和布尔保持原类型，
    /// 字节串按 Lua 字符串读入。保留键 <c>__version</c> 对应业务档版本号，写档时不会当作数据。
    /// </para>
    /// <para>
    /// 覆盖范围：写档只写传入的表，所以 Lua 侧要先 <see cref="Read"/> 再修改再写，才能保留
    /// C# 分节编解码器写下的其它顶层分节；从空表写起会丢掉那些分节。
    /// </para>
    /// <para>
    /// 寿命与分配：读档和写档都是冷路径，转换过程允许分配 <see cref="List{T}"/> 和 Lua 表。
    /// 写档时表在提交那一刻被复制进文档，调用方之后可以立刻修改；异步回调由本类型创建的适配器持有，
    /// 回调返回或操作被替换后自动释放。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。异步读档的回调也在主拍。</para>
    /// </summary>
    public static class LuaSave
    {
        /// <summary>业务档版本号的保留键。读档时写入，写档时读取，不当作业务数据。</summary>
        private const string VersionKey = "__version";

        /// <summary>
        /// Lua 表允许的最大嵌套层数。超过就停止下钻并写警告，避免循环引用的表把主线程栈打爆。
        /// </summary>
        private const int MaxTableDepth = 8;

        /// <summary>
        /// 同步读档，把槽位里的整份文档转成一张表。阻塞主拍，只给工具、调试和启动早期使用；
        /// 游戏内加载请用 <see cref="LoadAsync"/>。
        /// </summary>
        /// <param name="slot">槽位名，必须符合存档模块的命名规则。</param>
        /// <returns>读到的表；槽位不存在、校验失败或模块未初始化时返回 null，失败原因写日志。</returns>
        public static LuaTable Read(string slot)
        {
            SaveDocument document;
            SaveLoadStatus status;
            try
            {
                status = SaveService.TryLoad(slot, out document);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }

            if (status != SaveLoadStatus.Ok || document == null)
            {
                Log.Warning("LuaSave.Read 读档失败：{0}，{1}", slot, status);
                return null;
            }

            return ToTable(document);
        }

        /// <summary>
        /// 异步读档。文件读取、校验和转换交给工作线程，完成时在主拍调用 Lua 回调，
        /// 参数为槽位名、状态码（<see cref="SaveLoadStatus"/> 的整数值）和读到的表或 nil。
        /// </summary>
        /// <param name="slot">槽位名，必须符合存档模块的命名规则。</param>
        /// <param name="handler">Lua 回调，不得为 null。本方法取得所有权，回调后释放引用。</param>
        /// <returns>请求已受理返回 true；参数为空、Lua 已关闭或存档模块未初始化返回 false。</returns>
        public static bool LoadAsync(string slot, LuaFunction handler)
        {
            if (handler == null)
            {
                Log.Warning("LuaSave.LoadAsync 忽略空回调。");
                return false;
            }

            if (!LuaBridge.IsAlive || LuaBridge.Environment == null)
            {
                LuaBridge.Release(ref handler);
                return false;
            }

            LuaSaveLoadCallback callback = new LuaSaveLoadCallback(handler);
            try
            {
                if (SaveService.LoadAsync(slot, callback))
                {
                    return true;
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }

            callback.Dispose();
            return false;
        }

        /// <summary>
        /// 异步写档。把传入的表复制成一份文档后提交，提交后 Lua 侧可以立刻修改原表。
        /// 完成时在主拍调用 Lua 回调，参数为槽位名和是否成功。
        /// </summary>
        /// <param name="slot">槽位名，必须符合存档模块的命名规则。</param>
        /// <param name="data">要保存的表，不得为 null。本方法只读它，不释放。</param>
        /// <param name="handler">Lua 回调，可为 null。本方法取得所有权，回调后释放引用。</param>
        /// <returns>请求已受理返回 true；表为空、表里有不支持的值或模块未初始化返回 false。</returns>
        public static bool Write(string slot, LuaTable data, LuaFunction handler)
        {
            if (data == null)
            {
                Log.Warning("LuaSave.Write 忽略空存档表。");
                LuaBridge.Release(ref handler);
                return false;
            }

            if (!LuaBridge.IsAlive)
            {
                LuaBridge.Release(ref handler);
                return false;
            }

            SaveDocument document;
            try
            {
                document = new SaveDocument(ReadPayloadVersion(data));
                FillSection(document.Root, data, 0);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                LuaBridge.Release(ref handler);
                return false;
            }

            LuaSaveCallback callback = handler == null ? null : new LuaSaveCallback(handler);
            try
            {
                if (SaveService.SaveAsync(slot, document, callback))
                {
                    return true;
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }

            if (callback != null)
            {
                callback.Dispose();
            }

            return false;
        }

        /// <summary>删除一个槽位的两个轮换文件。槽位不存在也算成功。</summary>
        /// <param name="slot">槽位名，必须符合存档模块的命名规则。</param>
        /// <returns>删除成功返回 true；模块未初始化或槽位名非法返回 false。</returns>
        public static bool Delete(string slot)
        {
            try
            {
                return SaveService.Delete(slot);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>
        /// 读取单个槽位的摘要，只读文件头。给读档界面显示序号、版本和保存时间用。
        /// </summary>
        /// <param name="slot">槽位名，必须符合存档模块的命名规则。</param>
        /// <returns>摘要表，键为 <c>slot</c>、<c>sequence</c>、<c>version</c>、<c>saved_at_ms</c>、
        /// <c>bytes</c>、<c>status</c>、<c>valid</c>；槽位不存在或模块未初始化返回 null。</returns>
        public static LuaTable Info(string slot)
        {
            SaveSlotInfo info;
            bool found;
            try
            {
                found = SaveService.TryGetSlotInfo(slot, out info);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }

            if (!found)
            {
                return null;
            }

            LuaEnv environment = LuaBridge.Environment;
            if (environment == null)
            {
                return null;
            }

            return ToInfoTable(environment, info);
        }

        /// <summary>
        /// 列出所有槽位摘要，按保存时间从新到旧排序。冷路径，会分配数组和每槽一张表。
        /// </summary>
        /// <returns>摘要表数组，空目录返回空表；模块未初始化返回 null。</returns>
        public static LuaTable List()
        {
            SaveSlotInfo[] slots;
            try
            {
                slots = SaveService.ListSlots();
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return null;
            }

            LuaEnv environment = LuaBridge.Environment;
            if (environment == null)
            {
                return null;
            }

            LuaTable result = environment.NewTable();
            for (int i = 0; i < slots.Length; i++)
            {
                LuaTable row = ToInfoTable(environment, slots[i]);
                result.Set(i + 1, row);
                row.Dispose();
            }

            return result;
        }

        /// <summary>
        /// 把一份文档转成 Lua 表。给读档和异步读档回调共用。
        /// </summary>
        /// <param name="document">要转换的文档，不得为 null；调用方保留所有权。</param>
        /// <returns>新建的表；Lua 虚拟机已关闭时返回 null。调用方负责不再使用后释放。</returns>
        internal static LuaTable ToTable(SaveDocument document)
        {
            LuaEnv environment = LuaBridge.Environment;
            if (environment == null)
            {
                return null;
            }

            LuaTable table = environment.NewTable();
            table.Set(VersionKey, document.PayloadVersion);
            FillFromSection(environment, table, document.Root);
            return table;
        }

        /// <summary>把槽位摘要写成一张 Lua 表。</summary>
        /// <param name="environment">当前 Lua 虚拟机，不得为 null。</param>
        /// <param name="info">槽位摘要。</param>
        /// <returns>新建的表，归调用方所有。</returns>
        private static LuaTable ToInfoTable(LuaEnv environment, SaveSlotInfo info)
        {
            LuaTable table = environment.NewTable();
            table.Set("slot", info.Slot);
            table.Set("sequence", (long)info.Sequence);
            table.Set("version", info.PayloadVersion);
            table.Set("saved_at_ms", new DateTimeOffset(info.SavedAtUtc).ToUnixTimeMilliseconds());
            table.Set("bytes", info.ByteLength);
            table.Set("status", (int)info.Status);
            table.Set("valid", info.IsValid);
            return table;
        }

        /// <summary>
        /// 把一个分节的值和子分节写进一张表。子分节按名字递归成嵌套表，写完立刻释放临时包装，
        /// 表本身留在 Lua 侧。
        /// </summary>
        /// <param name="environment">当前 Lua 虚拟机，不得为 null。</param>
        /// <param name="table">目标表，不得为 null。</param>
        /// <param name="section">源分节，不得为 null；本方法只读。</param>
        private static void FillFromSection(LuaEnv environment, LuaTable table, SaveSection section)
        {
            int valueCount = section.ValueCount;
            if (valueCount > 0)
            {
                List<string> keys = new List<string>(valueCount);
                section.CopyKeys(keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    string key = keys[i];
                    SaveValueType type;
                    if (!section.TryGetValueType(key, out type))
                    {
                        continue;
                    }

                    switch (type)
                    {
                        case SaveValueType.Int:
                            table.Set(key, section.GetInt(key));
                            break;
                        case SaveValueType.Long:
                            table.Set(key, section.GetLong(key));
                            break;
                        case SaveValueType.Float:
                            table.Set(key, section.GetFloat(key));
                            break;
                        case SaveValueType.Double:
                            table.Set(key, section.GetDouble(key));
                            break;
                        case SaveValueType.Bool:
                            table.Set(key, section.GetBool(key));
                            break;
                        case SaveValueType.String:
                            table.Set(key, section.GetString(key));
                            break;
                        case SaveValueType.Bytes:
                            byte[] bytes = section.GetBytes(key);
                            if (bytes != null)
                            {
                                table.Set(key, bytes);
                            }

                            break;
                    }
                }
            }

            int childCount = section.ChildCount;
            if (childCount == 0)
            {
                return;
            }

            List<string> names = new List<string>(childCount);
            section.CopyChildNames(names);
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                SaveSection child = section.GetChild(name);
                if (child == null)
                {
                    continue;
                }

                LuaTable childTable = environment.NewTable();
                FillFromSection(environment, childTable, child);
                table.Set(name, childTable);
                childTable.Dispose();
            }
        }

        /// <summary>
        /// 把一张 Lua 表写进一个分节。嵌套表变成子分节，标量按 C# 类型写入，
        /// 其它类型（函数、userdata、线程）写警告并跳过。
        /// </summary>
        /// <param name="section">目标分节，不得为 null。</param>
        /// <param name="table">源表，不得为 null；本方法只读。</param>
        /// <param name="depth">当前嵌套层数，根表为 0；超过 <see cref="MaxTableDepth"/> 停止下钻。</param>
        private static void FillSection(SaveSection section, LuaTable table, int depth)
        {
            if (depth > MaxTableDepth)
            {
                Log.Warning("LuaSave 存档表嵌套超过 {0} 层，更深的内容已跳过。", MaxTableDepth);
                return;
            }

            table.ForEach<object, object>((rawKey, rawValue) =>
            {
                string key = rawKey as string;
                if (key == null)
                {
                    Log.Warning("LuaSave 存档表只接受字符串键，已跳过一个非字符串键。");
                    return;
                }

                if (key.Length == 0 || key.Length > SaveSection.MaxNameLength)
                {
                    Log.Warning("LuaSave 存档键长度非法，已跳过：{0}", key);
                    return;
                }

                if (key == VersionKey)
                {
                    return;
                }

                if (rawValue is LuaTable child)
                {
                    FillSection(section.GetOrAddChild(key), child, depth + 1);
                    return;
                }

                if (rawValue is string text)
                {
                    section.SetString(key, text);
                    return;
                }

                if (rawValue is bool boolean)
                {
                    section.SetBool(key, boolean);
                    return;
                }

                if (rawValue is long longValue)
                {
                    section.SetLong(key, longValue);
                    return;
                }

                if (rawValue is int intValue)
                {
                    section.SetInt(key, intValue);
                    return;
                }

                if (rawValue is double doubleValue)
                {
                    section.SetDouble(key, doubleValue);
                    return;
                }

                if (rawValue is float floatValue)
                {
                    section.SetFloat(key, floatValue);
                    return;
                }

                if (rawValue is byte[] bytes)
                {
                    section.SetBytes(key, bytes);
                    return;
                }

                Log.Warning("LuaSave 存档表里有不支持的值类型，已跳过：{0}", key);
            });
        }

        /// <summary>读取表里的业务档版本号，缺失或不是正整数时按 1 处理。</summary>
        /// <param name="table">源表，不得为 null；本方法只读。</param>
        /// <returns>大于 0 的版本号。</returns>
        private static int ReadPayloadVersion(LuaTable table)
        {
            if (!table.ContainsKey(VersionKey))
            {
                return 1;
            }

            double raw;
            try
            {
                raw = table.Get<double>(VersionKey);
            }
            catch (Exception exception)
            {
                Log.Warning("LuaSave 存档表的 __version 不是数字，按 1 处理。");
                Log.Error(exception);
                return 1;
            }

            if (raw < 1d || raw > int.MaxValue)
            {
                return 1;
            }

            return (int)raw;
        }
    }

    /// <summary>
    /// 写档完成的 Lua 回调适配器，位于 XLua 层。实现 <see cref="ISaveCallback"/>。
    /// <para>寿命：由 <see cref="LuaSave.Write"/> 创建，回调一次后自己释放 Lua 引用。</para>
    /// <para>线程：只在主拍回调，没有锁。</para>
    /// </summary>
    internal sealed class LuaSaveCallback : ISaveCallback, IDisposable
    {
        /// <summary>Lua 回调；释放后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器并接管回调引用。</summary>
        /// <param name="handler">Lua 回调，不得为 null；本类型取得所有权。</param>
        public LuaSaveCallback(LuaFunction handler)
        {
            _handler = handler;
        }

        /// <summary>写档结束时在主拍调用一次 Lua 回调，参数为槽位名和是否成功。</summary>
        /// <param name="slot">本次写档的槽位名。</param>
        /// <param name="success">确实写入并刷盘成功返回 true。</param>
        public void OnSaveCompleted(string slot, bool success)
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                Dispose();
                return;
            }

            try
            {
                handler.Call(slot, success);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
            finally
            {
                Dispose();
            }
        }

        /// <summary>释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }

    /// <summary>
    /// 读档完成的 Lua 回调适配器，位于 XLua 层。实现 <see cref="ISaveLoadCallback"/>。
    /// <para>寿命：由 <see cref="LuaSave.LoadAsync"/> 创建，回调一次后自己释放 Lua 引用和临时表包装。</para>
    /// <para>线程：只在主拍回调，没有锁。</para>
    /// </summary>
    internal sealed class LuaSaveLoadCallback : ISaveLoadCallback, IDisposable
    {
        /// <summary>Lua 回调；释放后为 null。</summary>
        private LuaFunction _handler;

        /// <summary>创建适配器并接管回调引用。</summary>
        /// <param name="handler">Lua 回调，不得为 null；本类型取得所有权。</param>
        public LuaSaveLoadCallback(LuaFunction handler)
        {
            _handler = handler;
        }

        /// <summary>
        /// 读档结束时在主拍调用一次 Lua 回调，参数为槽位名、状态码和读到的表或 nil。
        /// 文档转成表后本类型不再持有它。
        /// </summary>
        /// <param name="slot">本次读档的槽位名。</param>
        /// <param name="status">读取结果。</param>
        /// <param name="document">读出的文档；失败时为 null，成功时所有权转给本适配器。</param>
        public void OnSaveLoaded(string slot, SaveLoadStatus status, SaveDocument document)
        {
            LuaFunction handler = _handler;
            if (handler == null || !LuaBridge.IsAlive)
            {
                Dispose();
                return;
            }

            LuaTable table = null;
            try
            {
                if (status == SaveLoadStatus.Ok && document != null)
                {
                    table = LuaSave.ToTable(document);
                }

                handler.Call(slot, (int)status, table);
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
            finally
            {
                if (table != null)
                {
                    table.Dispose();
                }

                Dispose();
            }
        }

        /// <summary>释放 Lua 回调引用。重复调用是空操作。</summary>
        public void Dispose()
        {
            LuaBridge.Release(ref _handler);
        }
    }
}
