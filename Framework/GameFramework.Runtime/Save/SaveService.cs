using System;
using GameFramework.Save;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 存档模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器都通过本类型保存、读取和列出槽位，
    /// 不持有 <see cref="SaveModule"/>，也不自己创建存储或编解码器。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入。
    /// 存档模块没有每拍工作，本类型不暴露 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，不释放模块，
    /// 也不释放传给它的编解码器。所有成员只做一次转发，本身零分配。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class SaveService
    {
        /// <summary>已装入的存档服务。为 null 表示组合根还没初始化。</summary>
        private static ISaveService? _service;

        /// <summary>是否已装入存档服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>已注册的分节编解码器数量。</summary>
        public static int CodecCount
        {
            get { return CurrentOrThrow.CodecCount; }
        }

        /// <summary>模块是否已经关闭。关闭后写档返回 false，读档返回 <see cref="SaveLoadStatus.Unavailable"/>。</summary>
        public static bool IsShutdown
        {
            get { return CurrentOrThrow.IsShutdown; }
        }

        /// <summary>
        /// 注册一个分节编解码器。冷路径，只在启动期调用；同名分节重复注册抛异常。
        /// </summary>
        /// <param name="codec">编解码器，不得为 null；调用方保留所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="codec"/> 为 null。</exception>
        /// <exception cref="ArgumentException">分节名为空、过长或已经注册。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void RegisterCodec(ISaveSectionCodec codec)
        {
            CurrentOrThrow.RegisterCodec(codec);
        }

        /// <summary>注销一个分节编解码器，按分节名匹配。不存在返回 false。</summary>
        /// <param name="sectionName">分节名，不得为 null。</param>
        /// <returns>确实注销返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="sectionName"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool UnregisterCodec(string sectionName)
        {
            return CurrentOrThrow.UnregisterCodec(sectionName);
        }

        /// <summary>
        /// 列出所有槽位摘要，按保存时间从新到旧排序。冷路径，会分配数组和槽位名字符串。
        /// </summary>
        /// <returns>槽位摘要数组，目录为空时返回空数组。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static SaveSlotInfo[] ListSlots()
        {
            return CurrentOrThrow.ListSlots();
        }

        /// <summary>读取单个槽位的摘要，只读文件头。冷路径。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="info">读到的摘要；槽位不存在时状态为 NotFound，名字非法时为 InvalidSlot。</param>
        /// <returns>槽位至少有一个文件时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="slot"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool TryGetSlotInfo(string slot, out SaveSlotInfo info)
        {
            return CurrentOrThrow.TryGetSlotInfo(slot, out info);
        }

        /// <summary>
        /// 用已注册的分节编解码器组装文档并同步写档。阻塞主拍，只给工具和自检用。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool TrySave(string slot)
        {
            return CurrentOrThrow.TrySave(slot);
        }

        /// <summary>
        /// 同步保存调用方给的文档。阻塞主拍，只在工具、自检和停后台兜底时使用。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">要保存的文档，不得为 null；调用方保留所有权。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool TrySave(string slot, SaveDocument document)
        {
            return CurrentOrThrow.TrySave(slot, document);
        }

        /// <summary>
        /// 异步写档，文档由已注册的分节编解码器在提交时组装。同一槽位已有写在飞时排队并替换未开始的那一个。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="callback">完成回调，可为 null。</param>
        /// <returns>请求已受理返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool SaveAsync(string slot, ISaveCallback? callback)
        {
            return CurrentOrThrow.SaveAsync(slot, callback);
        }

        /// <summary>
        /// 异步写档。提交后调用方不得立即修改文档，要等回调返回或确认已被更新请求替换。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">要保存的文档，不得为 null。</param>
        /// <param name="callback">完成回调，可为 null。</param>
        /// <returns>请求已受理返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool SaveAsync(string slot, SaveDocument document, ISaveCallback? callback)
        {
            return CurrentOrThrow.SaveAsync(slot, document, callback);
        }

        /// <summary>同步读档。阻塞主拍，只在工具、自检和停后台兜底时使用。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">读出的文档；失败时为 null。归调用方所有。</param>
        /// <returns>读取结果。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static SaveLoadStatus TryLoad(string slot, out SaveDocument? document)
        {
            return CurrentOrThrow.TryLoad(slot, out document);
        }

        /// <summary>异步读档，编码、校验和文件读取在工作线程完成，回调在主拍。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="callback">完成回调，不得为 null；成功时文档所有权转移给它。</param>
        /// <returns>请求已受理返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool LoadAsync(string slot, ISaveLoadCallback callback)
        {
            return CurrentOrThrow.LoadAsync(slot, callback);
        }

        /// <summary>
        /// 对文档应用所有已注册分节编解码器的 <see cref="ISaveSectionCodec.Read"/>。缺分节跳过，
        /// 单个实现抛异常只写日志。
        /// </summary>
        /// <param name="document">要应用的文档，不得为 null；调用方保留所有权。</param>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void ApplyCodecs(SaveDocument document)
        {
            CurrentOrThrow.ApplyCodecs(document);
        }

        /// <summary>删除一个槽位的两个轮换文件。槽位不存在也算成功。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <returns>两个文件都删除成功返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Delete(string slot)
        {
            return CurrentOrThrow.Delete(slot);
        }

        /// <summary>
        /// 停后台和退出前调用：等待在飞写操作完成，把排队请求就地同步写完并触发回调。
        /// </summary>
        /// <param name="timeoutMilliseconds">等待在飞写操作的毫秒数，必须大于 0。</param>
        /// <returns>本次真正完成的写操作数量。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeoutMilliseconds"/> 小于等于 0。</exception>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int FlushBlocking(int timeoutMilliseconds)
        {
            return CurrentOrThrow.FlushBlocking(timeoutMilliseconds);
        }

        /// <summary>
        /// 装入存档服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">存档服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(ISaveService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("存档服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下存档服务。只由组合根在停止 Tick 之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检，
        /// 避免一个模块装上、另一个模块冲突时留下半装状态。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(ISaveService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static ISaveService CurrentOrThrow
        {
            get
            {
                ISaveService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "存档服务未初始化：Runtime 组合根先调用 SaveService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
