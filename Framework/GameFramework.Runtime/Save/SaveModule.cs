using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using GameFramework.Async;
using GameFramework.Logging;
using GameFramework.Runtime.Async;
using GameFramework.Runtime.Host;
using GameFramework.Save;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 存档模块，位于 Runtime。把 Core 的文档与文件编解码组合到宿主的持久化目录上，负责槽位轮换、异步读写、
    /// 分节编解码器登记和停后台前的刷盘。
    /// <para>
    /// 职责：一个槽位对应 <c>{槽位}.0.sav</c> 和 <c>{槽位}.1.sav</c> 两个文件。写入永远落在序号较旧的那个文件上，
    /// 读完再校验；读取时取两个文件里序号最大且校验通过的一个。这样写一半掉电最多丢这一次保存，
    /// 不需要依赖 <c>File.Replace</c> 或覆盖式 <c>File.Move</c> 的原子性——三端对它们的实现并不一致。
    /// </para>
    /// <para>
    /// 寿命：由组合根在启动期创建并持有。目录、密钥副本、编解码器表和队列在构造时一次分配，属于启动期长生命；
    /// 每份文档、编码缓冲和操作对象属于冷路径。模块不释放宿主端口和存储实现。
    /// </para>
    /// <para>
    /// 线程：只有主拍调用队列管理、列槽位和回调；编码、校验和文件读写交给工作线程。同一槽位同一时刻只有一个
    /// 写在飞，后续请求排队并替换尚未开始的那一个；读档可以并发，但共用同一份存储实现。
    /// </para>
    /// </summary>
    public sealed class SaveModule : ISaveService
    {
        /// <summary>槽位文件名后缀。两个轮换文件用 <c>.0</c> 和 <c>.1</c> 区分。</summary>
        private const string SlotFileSuffix = ".sav";

        /// <summary>槽位名最大长度。太长会超出多数文件系统的文件名限制。</summary>
        private const int MaxSlotNameLength = 64;

        /// <summary>底层存储。构造时注入或按宿主路径创建，模块不释放。</summary>
        private readonly ISaveStorage _storage;

        /// <summary>异步服务。写档和读档通过它投到工作线程，完成回调回到主拍。</summary>
        private readonly IAsyncService _async;

        /// <summary>密钥副本。构造时从配置复制，外部再改配置对象不影响本模块。</summary>
        private readonly byte[] _key;

        /// <summary>是否对存档体做异或混淆。</summary>
        private readonly bool _obfuscate;

        /// <summary>单个文件字节上限。</summary>
        private readonly int _maxFileBytes;

        /// <summary>队列与表容量提示，构造时一次分配用。</summary>
        private readonly int _capacity;

        /// <summary>关闭时等待写盘完成的毫秒数。</summary>
        private readonly int _flushTimeoutMilliseconds;

        /// <summary>分节名到编解码器的映射。启动期登记，运行期只读；关闭时清空。</summary>
        private readonly Dictionary<string, ISaveSectionCodec> _codecs;

        /// <summary>同一槽位最多一个正在写的操作。按提交顺序排列，冷路径线性查找。</summary>
        private readonly List<SaveOperation> _inFlight;

        /// <summary>等待在飞写操作结束的请求，同一槽位只保留最后一个。</summary>
        private readonly List<SaveOperation> _queued;

        /// <summary>列槽位时复用的文件名缓冲。只在主拍使用。</summary>
        private readonly List<string> _scratchFiles;

        /// <summary>列槽位时复用的槽位名缓冲。只在主拍使用。</summary>
        private readonly List<string> _scratchSlots;

        /// <summary>列槽位时复用的去重集合。只在主拍使用。</summary>
        private readonly HashSet<string> _scratchSeen;

        /// <summary>是否已经关闭。关闭后不再受理写档，读档返回 <see cref="SaveLoadStatus.Unavailable"/>。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 按宿主给的持久化目录创建存档模块，目录为 <c>{持久化目录}/{DirectoryName}</c>。
        /// 构造属于启动期分配，目录创建失败只写日志并把存储标记为不可用，不抛异常。
        /// </summary>
        /// <param name="paths">宿主路径端口，不得为 null；模块只读取持久化目录，不释放端口。</param>
        /// <param name="async">异步服务，不得为 null；模块不释放它。</param>
        /// <param name="options">配置，可为 null；null 时使用默认配置。</param>
        /// <exception cref="ArgumentNullException"><paramref name="paths"/> 或 <paramref name="async"/> 为 null。</exception>
        public SaveModule(IPathProvider paths, IAsyncService async, SaveOptions? options = null)
            : this(
                new FileSaveStorage(Path.Combine(
                    (paths ?? throw new ArgumentNullException(nameof(paths))).PersistentDataPath,
                    (options ?? new SaveOptions()).DirectoryName)),
                async,
                options)
        {
        }

        /// <summary>
        /// 直接注入存储实现创建存档模块。给自检和需要自定义目录策略的宿主用。
        /// 构造属于启动期分配，配置在这里被复制，之后修改 <paramref name="options"/> 不再影响模块。
        /// </summary>
        /// <param name="storage">存储实现，不得为 null；模块不释放它。</param>
        /// <param name="async">异步服务，不得为 null；模块不释放它。</param>
        /// <param name="options">配置，可为 null；null 时使用默认配置。</param>
        /// <exception cref="ArgumentNullException"><paramref name="storage"/> 或 <paramref name="async"/> 为 null。</exception>
        public SaveModule(ISaveStorage storage, IAsyncService async, SaveOptions? options = null)
        {
            if (storage == null)
            {
                throw new ArgumentNullException(nameof(storage));
            }

            if (async == null)
            {
                throw new ArgumentNullException(nameof(async));
            }

            SaveOptions resolved = options ?? new SaveOptions();
            _storage = storage;
            _async = async;
            _obfuscate = resolved.Obfuscate;
            _maxFileBytes = resolved.MaxFileBytes;
            _capacity = resolved.SlotCapacity;
            _flushTimeoutMilliseconds = resolved.FlushTimeoutMilliseconds;
            _key = new byte[resolved.Key.Length];
            Array.Copy(resolved.Key, _key, _key.Length);
            _codecs = new Dictionary<string, ISaveSectionCodec>(_capacity, StringComparer.Ordinal);
            _inFlight = new List<SaveOperation>(_capacity);
            _queued = new List<SaveOperation>(_capacity);
            _scratchFiles = new List<string>(_capacity * 2);
            _scratchSlots = new List<string>(_capacity);
            _scratchSeen = new HashSet<string>(_capacity, StringComparer.Ordinal);

            Log.Info("存档目录：{0}", storage.DirectoryPath);
        }

        /// <summary>已注册的分节编解码器数量。</summary>
        public int CodecCount
        {
            get { return _codecs.Count; }
        }

        /// <summary>是否已经关闭。</summary>
        public bool IsShutdown
        {
            get { return _isShutdown; }
        }

        /// <summary>存档目录绝对路径，给排查问题用。</summary>
        public string DirectoryPath
        {
            get { return _storage.DirectoryPath; }
        }

        /// <summary>
        /// 注册一个分节编解码器。冷路径，只在启动期调用；同名分节重复注册抛异常。
        /// </summary>
        /// <param name="codec">编解码器，不得为 null；模块只保存引用，不释放实现。</param>
        /// <exception cref="ArgumentNullException"><paramref name="codec"/> 为 null。</exception>
        /// <exception cref="ArgumentException">分节名为空、过长或已经注册。</exception>
        public void RegisterCodec(ISaveSectionCodec codec)
        {
            if (codec == null)
            {
                throw new ArgumentNullException(nameof(codec));
            }

            string name = codec.SectionName;
            if (name == null || name.Length == 0)
            {
                throw new ArgumentException("分节名不能为空。", nameof(codec));
            }

            if (name.Length > SaveSection.MaxNameLength)
            {
                throw new ArgumentException("分节名超过长度上限。", nameof(codec));
            }

            if (_codecs.ContainsKey(name))
            {
                throw new ArgumentException("分节已经注册：" + name, nameof(codec));
            }

            _codecs.Add(name, codec);
        }

        /// <summary>注销一个分节编解码器。</summary>
        /// <param name="sectionName">分节名，不得为 null。</param>
        /// <returns>确实注销返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="sectionName"/> 为 null。</exception>
        public bool UnregisterCodec(string sectionName)
        {
            if (sectionName == null)
            {
                throw new ArgumentNullException(nameof(sectionName));
            }

            return _codecs.Remove(sectionName);
        }

        /// <summary>
        /// 列出所有槽位摘要，按保存时间从新到旧排序。两个轮换文件都损坏的槽位也会列出。
        /// 冷路径，会分配数组和槽位名字符串。
        /// </summary>
        /// <returns>槽位摘要数组，目录为空时返回空数组。</returns>
        public SaveSlotInfo[] ListSlots()
        {
            _storage.ListFileNames(_scratchFiles);
            _scratchSlots.Clear();
            _scratchSeen.Clear();
            for (int i = 0; i < _scratchFiles.Count; i++)
            {
                string slot;
                if (!TryParseSlotFileName(_scratchFiles[i], out slot))
                {
                    continue;
                }

                if (_scratchSeen.Add(slot))
                {
                    _scratchSlots.Add(slot);
                }
            }

            SaveSlotInfo[] result = new SaveSlotInfo[_scratchSlots.Count];
            for (int i = 0; i < _scratchSlots.Count; i++)
            {
                SaveSlotInfo info;
                TryGetSlotInfo(_scratchSlots[i], out info);
                result[i] = info;
            }

            if (result.Length > 1)
            {
                Array.Sort(result, CompareSlots);
            }

            return result;
        }

        /// <summary>
        /// 读取单个槽位的摘要，只读两个文件的头部，不加载整份存档。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="info">读到的摘要；槽位不存在时状态为 NotFound，名字非法时为 InvalidSlot。</param>
        /// <returns>槽位至少有一个文件时返回 true，即使文件已损坏。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="slot"/> 为 null。</exception>
        public bool TryGetSlotInfo(string slot, out SaveSlotInfo info)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            info = new SaveSlotInfo(slot, 0u, 0, DateTime.MinValue, 0, SaveLoadStatus.NotFound);
            if (!IsValidSlotName(slot))
            {
                info = new SaveSlotInfo(slot, 0u, 0, DateTime.MinValue, 0, SaveLoadStatus.InvalidSlot);
                return false;
            }

            SaveFileHeader header;
            if (TryReadBestHeader(slot, out header, out _))
            {
                int byteLength = SaveFileHeader.Size + header.PayloadLength + SaveFileCodec.MacSize;
                info = new SaveSlotInfo(
                    slot,
                    header.Sequence,
                    header.PayloadVersion,
                    header.SavedAtUtc,
                    byteLength,
                    SaveLoadStatus.Ok);
                return true;
            }

            if (!_storage.Exists(BuildFileName(slot, 0)) && !_storage.Exists(BuildFileName(slot, 1)))
            {
                return false;
            }

            info = new SaveSlotInfo(slot, 0u, 0, DateTime.MinValue, 0, SaveLoadStatus.Corrupted);
            return true;
        }

        /// <summary>
        /// 用已注册的分节编解码器组装文档并同步写档。阻塞主拍，只给工具和自检用。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        public bool TrySave(string slot)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            if (_isShutdown)
            {
                Log.Warning("存档模块已关闭，写档被跳过：{0}", slot);
                return false;
            }

            if (!IsValidSlotName(slot))
            {
                Log.Warning("存档槽位名不合法：{0}", slot);
                return false;
            }

            SaveDocument document = BuildDocument();
            return ExecuteSave(slot, document);
        }

        /// <summary>
        /// 同步保存调用方给的文档。阻塞主拍，只在工具、自检和停后台兜底时使用。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">要保存的文档，不得为 null；调用方保留所有权。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        public bool TrySave(string slot, SaveDocument document)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (_isShutdown)
            {
                Log.Warning("存档模块已关闭，写档被跳过：{0}", slot);
                return false;
            }

            if (!IsValidSlotName(slot))
            {
                Log.Warning("存档槽位名不合法：{0}", slot);
                return false;
            }

            return ExecuteSave(slot, document);
        }

        /// <summary>
        /// 异步写档，文档由已注册的分节编解码器在提交时组装。同一槽位已有写在飞时排队并替换未开始的那一个。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="callback">完成回调，可为 null。</param>
        /// <returns>请求已受理返回 true。</returns>
        public bool SaveAsync(string slot, ISaveCallback? callback)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            if (_isShutdown)
            {
                Log.Warning("存档模块已关闭，写档被跳过：{0}", slot);
                return false;
            }

            if (!IsValidSlotName(slot))
            {
                Log.Warning("存档槽位名不合法：{0}", slot);
                return false;
            }

            SaveDocument document = BuildDocument();
            return SubmitSave(slot, document, callback);
        }

        /// <summary>
        /// 异步写档。提交后调用方不得立即修改文档，要等回调返回或确认已被更新请求替换。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">要保存的文档，不得为 null。</param>
        /// <param name="callback">完成回调，可为 null。</param>
        /// <returns>请求已受理返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        public bool SaveAsync(string slot, SaveDocument document, ISaveCallback? callback)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (_isShutdown)
            {
                Log.Warning("存档模块已关闭，写档被跳过：{0}", slot);
                return false;
            }

            if (!IsValidSlotName(slot))
            {
                Log.Warning("存档槽位名不合法：{0}", slot);
                return false;
            }

            return SubmitSave(slot, document, callback);
        }

        /// <summary>
        /// 同步读档。阻塞主拍，直接在调用线程读取和校验。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">读出的文档；失败时为 null。归调用方所有。</param>
        /// <returns>读取结果。</returns>
        public SaveLoadStatus TryLoad(string slot, out SaveDocument? document)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            document = null;
            if (!IsValidSlotName(slot))
            {
                return SaveLoadStatus.InvalidSlot;
            }

            if (_isShutdown)
            {
                return SaveLoadStatus.Unavailable;
            }

            return ExecuteLoad(slot, out document);
        }

        /// <summary>
        /// 异步读档。编码、校验和文件读取在工作线程完成，回调在主拍。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="callback">完成回调，不得为 null；成功时文档所有权转移给它。</param>
        /// <returns>请求已受理返回 true；槽位名非法或模块已关闭返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        public bool LoadAsync(string slot, ISaveLoadCallback callback)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (_isShutdown)
            {
                Log.Warning("存档模块已关闭，读档被跳过：{0}", slot);
                return false;
            }

            if (!IsValidSlotName(slot))
            {
                Log.Warning("存档槽位名不合法：{0}", slot);
                return false;
            }

            SaveOperation operation = new SaveOperation(this, slot, false, null, null, callback);
            AsyncHandle handle = _async.RunOnWorker(operation, operation);
            if (!handle.IsValid)
            {
                Log.Warning("读档请求未受理：异步队列已满。槽位 {0}", slot);
                operation.Deliver();
                operation.Release();
                return false;
            }

            return true;
        }

        /// <summary>
        /// 对文档应用所有已注册分节编解码器的 <see cref="ISaveSectionCodec.Read"/>。缺分节跳过，
        /// 单个实现抛异常只写日志。
        /// </summary>
        /// <param name="document">要应用的文档，不得为 null；调用方保留所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        public void ApplyCodecs(SaveDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            foreach (KeyValuePair<string, ISaveSectionCodec> pair in _codecs)
            {
                SaveSection? section = document.GetSection(pair.Key);
                if (section == null)
                {
                    continue;
                }

                try
                {
                    pair.Value.Read(section);
                }
                catch (Exception exception)
                {
                    Log.Error(exception);
                }
            }
        }

        /// <summary>删除一个槽位的两个轮换文件。槽位不存在也算成功。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <returns>两个文件都删除成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="slot"/> 为 null。</exception>
        public bool Delete(string slot)
        {
            if (slot == null)
            {
                throw new ArgumentNullException(nameof(slot));
            }

            if (!IsValidSlotName(slot))
            {
                Log.Warning("存档槽位名不合法：{0}", slot);
                return false;
            }

            bool first = _storage.TryDelete(BuildFileName(slot, 0));
            bool second = _storage.TryDelete(BuildFileName(slot, 1));
            return first && second;
        }

        /// <summary>
        /// 把待写请求刷到磁盘：等待正在写的操作完成，再把排队中的请求就地同步写完并触发回调。
        /// 停后台和退出前调用，避免被系统杀掉时丢掉最后一次存档。
        /// </summary>
        /// <param name="timeoutMilliseconds">等待在飞写操作的毫秒数，必须大于 0。</param>
        /// <returns>本次真正完成（成功或失败）的写操作数量。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeoutMilliseconds"/> 小于等于 0。</exception>
        public int FlushBlocking(int timeoutMilliseconds)
        {
            if (timeoutMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds));
            }

            if (_isShutdown)
            {
                return 0;
            }

            int completed = 0;
            long frequency = Stopwatch.Frequency;
            long deadline = Stopwatch.GetTimestamp() + (long)(timeoutMilliseconds * (frequency / 1000.0));

            for (int i = _inFlight.Count - 1; i >= 0; i--)
            {
                SaveOperation operation = _inFlight[i];
                int remaining = RemainingMilliseconds(deadline, frequency);
                if (!operation.WaitForCompletion(remaining))
                {
                    Log.Error("存档刷盘超时，等待写操作：" + operation.Slot);
                    continue;
                }

                _inFlight.RemoveAt(i);
                operation.Deliver();
                operation.Release();
                completed++;
            }

            while (_queued.Count > 0)
            {
                SaveOperation operation = _queued[0];
                _queued.RemoveAt(0);
                operation.ExecuteSynchronously();
                operation.Deliver();
                operation.Release();
                completed++;
            }

            return completed;
        }

        /// <summary>
        /// 关闭模块：先停止受理新请求，等正在写的操作结束，再丢弃排队请求。关闭不会触发未完成请求的回调，
        /// 因为调用方可能已经在关 Lua 虚拟机或拆业务模块。重复调用是空操作。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;

            for (int i = 0; i < _inFlight.Count; i++)
            {
                SaveOperation operation = _inFlight[i];
                if (!operation.WaitForCompletion(_flushTimeoutMilliseconds))
                {
                    Log.Error("关闭存档模块时等待写盘超时：" + operation.Slot);
                }

                operation.Release();
            }

            _inFlight.Clear();

            for (int i = 0; i < _queued.Count; i++)
            {
                Log.Warning("关闭存档模块时丢弃未开始的写档请求：" + _queued[i].Slot);
                _queued[i].Release();
            }

            _queued.Clear();
            _codecs.Clear();
        }

        /// <summary>
        /// 工作线程或主拍执行一次写档：选择较旧的文件、按最新序号编码并刷盘。任何异常都只返回 false。
        /// </summary>
        /// <param name="slot">已经校验过的槽位名。</param>
        /// <param name="document">要保存的文档。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        internal bool ExecuteSave(string slot, SaveDocument document)
        {
            SaveFileHeader header;
            int bestIndex;
            bool hasBest = TryReadBestHeader(slot, out header, out bestIndex);

            uint sequence = 1;
            int writeIndex = 0;
            if (hasBest)
            {
                sequence = header.Sequence < uint.MaxValue ? header.Sequence + 1u : 1u;
                writeIndex = bestIndex == 0 ? 1 : 0;
            }

            byte[]? file;
            int length;
            if (!SaveFileCodec.TryEncode(
                    document,
                    sequence,
                    DateTime.UtcNow.Ticks,
                    _key,
                    _obfuscate,
                    _maxFileBytes,
                    out file,
                    out length) ||
                file == null)
            {
                Log.Error("存档编码失败，槽位：" + slot);
                return false;
            }

            string fileName = BuildFileName(slot, writeIndex);
            if (!_storage.TryWrite(fileName, file, length))
            {
                Log.Error("存档写入失败，槽位：" + slot);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 工作线程或主拍执行一次读档：两个轮换文件都读，取序号最大且校验通过的；两个都坏时返回最后一个错误原因。
        /// </summary>
        /// <param name="slot">已经校验过的槽位名。</param>
        /// <param name="document">读出的文档；失败时为 null。归调用方所有。</param>
        /// <returns>读取结果。</returns>
        internal SaveLoadStatus ExecuteLoad(string slot, out SaveDocument? document)
        {
            document = null;
            SaveDocument? best = null;
            SaveFileHeader bestHeader = default;
            SaveLoadStatus lastStatus = SaveLoadStatus.NotFound;
            bool anyFile = false;

            for (int index = 0; index < 2; index++)
            {
                string fileName = BuildFileName(slot, index);
                long length;
                if (!_storage.TryGetLength(fileName, out length))
                {
                    continue;
                }

                anyFile = true;
                if (length > _maxFileBytes)
                {
                    lastStatus = SaveLoadStatus.TooLarge;
                    continue;
                }

                byte[]? data;
                if (!_storage.TryRead(fileName, _maxFileBytes, out data) || data == null)
                {
                    lastStatus = SaveLoadStatus.IoError;
                    continue;
                }

                SaveDocument? decoded;
                SaveFileHeader header;
                SaveLoadStatus status = SaveFileCodec.TryDecode(data, _key, _maxFileBytes, out decoded, out header);
                if (status != SaveLoadStatus.Ok || decoded == null)
                {
                    lastStatus = status == SaveLoadStatus.Ok ? SaveLoadStatus.Corrupted : status;
                    continue;
                }

                if (best == null || header.Sequence > bestHeader.Sequence)
                {
                    best = decoded;
                    bestHeader = header;
                }
            }

            if (best != null)
            {
                document = best;
                return SaveLoadStatus.Ok;
            }

            return anyFile ? lastStatus : SaveLoadStatus.NotFound;
        }

        /// <summary>
        /// 主拍推进：把完成的写操作从在飞表移除、交付回调，并启动该槽位排队中的下一次写档。
        /// </summary>
        /// <param name="operation">刚刚完成的操作，不得为 null。</param>
        internal void CompleteOperation(SaveOperation operation)
        {
            for (int i = 0; i < _inFlight.Count; i++)
            {
                if (ReferenceEquals(_inFlight[i], operation))
                {
                    _inFlight.RemoveAt(i);
                    break;
                }
            }

            if (_isShutdown)
            {
                operation.Release();
                return;
            }

            operation.Deliver();
            operation.Release();
            StartQueued(operation.Slot);
        }

        /// <summary>
        /// 把已组装好的文档提交为一次异步写档：同槽位已有写在飞则排队，否则立即提交。
        /// </summary>
        /// <param name="slot">已经校验过的槽位名。</param>
        /// <param name="document">要保存的文档。</param>
        /// <param name="callback">完成回调，可为 null。</param>
        /// <returns>请求已受理返回 true。</returns>
        private bool SubmitSave(string slot, SaveDocument document, ISaveCallback? callback)
        {
            SaveOperation operation = new SaveOperation(this, slot, true, document, callback, null);
            if (FindInFlight(slot) != null)
            {
                QueueOperation(operation);
                return true;
            }

            return StartOperation(operation);
        }

        /// <summary>
        /// 提交一次写操作到工作线程。异步队列已满时立即以失败回调一次并返回 false。
        /// </summary>
        /// <param name="operation">要提交的操作，不得为 null。</param>
        /// <returns>提交成功返回 true。</returns>
        private bool StartOperation(SaveOperation operation)
        {
            AsyncHandle handle = _async.RunOnWorker(operation, operation);
            if (!handle.IsValid)
            {
                Log.Warning("写档请求未受理：异步队列已满或已关闭。槽位 {0}", operation.Slot);
                operation.Deliver();
                operation.Release();
                return false;
            }

            _inFlight.Add(operation);
            return true;
        }

        /// <summary>
        /// 把等待中的写操作放进队列。同一槽位只保留最后一个，被替换的那个立即以失败交付。
        /// </summary>
        /// <param name="operation">新提交的操作，不得为 null。</param>
        private void QueueOperation(SaveOperation operation)
        {
            for (int i = 0; i < _queued.Count; i++)
            {
                if (string.Equals(_queued[i].Slot, operation.Slot, StringComparison.Ordinal))
                {
                    SaveOperation replaced = _queued[i];
                    _queued[i] = operation;
                    replaced.Deliver();
                    replaced.Release();
                    return;
                }
            }

            _queued.Add(operation);
        }

        /// <summary>
        /// 启动某个槽位排队的下一次写档。队列里没有该槽位时是空操作。
        /// </summary>
        /// <param name="slot">刚完成写档的槽位名。</param>
        private void StartQueued(string slot)
        {
            if (_isShutdown)
            {
                return;
            }

            for (int i = 0; i < _queued.Count; i++)
            {
                if (string.Equals(_queued[i].Slot, slot, StringComparison.Ordinal))
                {
                    SaveOperation next = _queued[i];
                    _queued.RemoveAt(i);
                    StartOperation(next);
                    return;
                }
            }
        }

        /// <summary>按槽位查找正在写的操作。</summary>
        /// <param name="slot">槽位名，不得为 null。</param>
        /// <returns>找到返回操作，否则返回 null。</returns>
        private SaveOperation? FindInFlight(string slot)
        {
            for (int i = 0; i < _inFlight.Count; i++)
            {
                if (string.Equals(_inFlight[i].Slot, slot, StringComparison.Ordinal))
                {
                    return _inFlight[i];
                }
            }

            return null;
        }

        /// <summary>
        /// 用已注册的分节编解码器组装一份新文档。编解码器抛异常时记录并跳过该分节。
        /// </summary>
        /// <returns>组装好的文档，归调用方所有。</returns>
        private SaveDocument BuildDocument()
        {
            SaveDocument document = new SaveDocument(1);
            foreach (KeyValuePair<string, ISaveSectionCodec> pair in _codecs)
            {
                try
                {
                    pair.Value.Write(document.GetOrAddSection(pair.Key));
                }
                catch (Exception exception)
                {
                    Log.Error(exception);
                }
            }

            return document;
        }

        /// <summary>
        /// 读两个轮换文件的头部，取序号最大的有效文件。文件不存在或头部损坏都跳过。
        /// </summary>
        /// <param name="slot">已经校验过的槽位名。</param>
        /// <param name="header">序号最大的有效头部；没有有效文件时为默认值。</param>
        /// <param name="bestIndex">有效文件的下标 0 或 1；没有有效文件时为 -1。</param>
        /// <returns>至少一个文件有有效头部返回 true。</returns>
        private bool TryReadBestHeader(string slot, out SaveFileHeader header, out int bestIndex)
        {
            header = default;
            bestIndex = -1;
            bool found = false;
            for (int index = 0; index < 2; index++)
            {
                byte[]? prefix;
                if (!_storage.TryReadPrefix(BuildFileName(slot, index), SaveFileHeader.Size, out prefix) || prefix == null)
                {
                    continue;
                }

                SaveFileHeader candidate;
                if (SaveFileHeader.TryRead(prefix, out candidate) != SaveLoadStatus.Ok)
                {
                    continue;
                }

                if (!found || candidate.Sequence > header.Sequence)
                {
                    header = candidate;
                    bestIndex = index;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>把槽位名和轮换下标拼成文件名。</summary>
        /// <param name="slot">已经校验过的槽位名。</param>
        /// <param name="index">轮换下标，只能是 0 或 1。</param>
        /// <returns>相对文件名。</returns>
        private static string BuildFileName(string slot, int index)
        {
            return string.Concat(slot, index == 0 ? ".0" : ".1", SlotFileSuffix);
        }

        /// <summary>
        /// 从文件名解析槽位名。只认 <c>{槽位}.0.sav</c> 和 <c>{槽位}.1.sav</c>，槽位名本身还必须合法。
        /// </summary>
        /// <param name="fileName">目录里的文件名，不含路径。</param>
        /// <param name="slot">解析出的槽位名；不是存档文件时为 null。</param>
        /// <returns>是存档文件返回 true。</returns>
        private static bool TryParseSlotFileName(string fileName, out string slot)
        {
            slot = string.Empty;
            int length = fileName.Length;
            if (length < SlotFileSuffix.Length + 3)
            {
                return false;
            }

            int suffixStart = length - SlotFileSuffix.Length;
            if (fileName[suffixStart] != '.' ||
                fileName[suffixStart + 1] != 's' ||
                fileName[suffixStart + 2] != 'a' ||
                fileName[suffixStart + 3] != 'v')
            {
                return false;
            }

            int indexStart = suffixStart - 1;
            char digit = fileName[indexStart];
            if (digit != '0' && digit != '1')
            {
                return false;
            }

            int separator = indexStart - 1;
            if (separator <= 0 || fileName[separator] != '.')
            {
                return false;
            }

            string candidate = fileName.Substring(0, separator);
            if (!IsValidSlotName(candidate))
            {
                return false;
            }

            slot = candidate;
            return true;
        }

        /// <summary>
        /// 校验槽位名：长度 1 到 64，只允许字母、数字、下划线和连字符。这样拼出的文件名在三端都安全，
        /// 也不会出现路径穿越。
        /// </summary>
        /// <param name="slot">待校验的槽位名，可为 null。</param>
        /// <returns>合法返回 true。</returns>
        private static bool IsValidSlotName(string? slot)
        {
            if (slot == null || slot.Length == 0 || slot.Length > MaxSlotNameLength)
            {
                return false;
            }

            for (int i = 0; i < slot.Length; i++)
            {
                char current = slot[i];
                bool valid = (current >= 'a' && current <= 'z') ||
                             (current >= 'A' && current <= 'Z') ||
                             (current >= '0' && current <= '9') ||
                             current == '_' ||
                             current == '-';
                if (!valid)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>按保存时间倒序比较两个槽位摘要，时间相同再按槽位名序数比较。</summary>
        /// <param name="left">左槽位。</param>
        /// <param name="right">右槽位。</param>
        /// <returns>负数表示左在前。</returns>
        private static int CompareSlots(SaveSlotInfo left, SaveSlotInfo right)
        {
            int byTime = right.SavedAtUtc.CompareTo(left.SavedAtUtc);
            return byTime != 0 ? byTime : string.CompareOrdinal(left.Slot, right.Slot);
        }

        /// <summary>把截止时刻换算成剩余毫秒数，至少返回 1，避免等待方被当成非阻塞调用。</summary>
        /// <param name="deadline">单调时钟截止刻度。</param>
        /// <param name="frequency">单调时钟频率。</param>
        /// <returns>剩余毫秒数，至少 1。</returns>
        private static int RemainingMilliseconds(long deadline, long frequency)
        {
            long remainingTicks = deadline - Stopwatch.GetTimestamp();
            if (remainingTicks <= 0)
            {
                return 1;
            }

            long milliseconds = remainingTicks * 1000L / frequency;
            if (milliseconds < 1L)
            {
                return 1;
            }

            return milliseconds > int.MaxValue ? int.MaxValue : (int)milliseconds;
        }
    }
}
