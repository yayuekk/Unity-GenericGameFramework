using GameFramework.Save;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 存档服务接口，位于 Runtime。上层通过静态类 <see cref="SaveService"/> 使用它，不持有模块实例。
    /// <para>
    /// 职责：按槽位保存和读取文档，管理分节编解码器，列出槽位摘要，删除槽位，以及在停后台前把待写请求刷盘。
    /// 一个槽位对应两个轮换文件，写入永远落在较旧的那个，所以写一半掉电最多丢这一次保存。
    /// </para>
    /// <para>
    /// 寿命：由组合根在启动期创建并持有，关闭后所有写档返回 false、读档返回
    /// <see cref="SaveLoadStatus.Unavailable"/>；模块实例由创建者释放。
    /// </para>
    /// <para>
    /// 线程：只允许主拍调用。带 <c>Async</c> 后缀的两个方法把编码、校验和文件读写交给工作线程，
    /// 完成回调回到主拍；<c>TrySave</c>、<c>TryLoad</c> 和 <c>FlushBlocking</c> 是阻塞调用，
    /// 只给工具、自检和停后台前的兜底用，不要在每拍里调用。
    /// </para>
    /// </summary>
    public interface ISaveService
    {
        /// <summary>已注册的分节编解码器数量。</summary>
        int CodecCount { get; }

        /// <summary>是否已经关闭。关闭后写档返回 false，读档返回 <see cref="SaveLoadStatus.Unavailable"/>。</summary>
        bool IsShutdown { get; }

        /// <summary>
        /// 注册一个分节编解码器。同名分节重复注册抛异常，避免两个模块抢同一个分节。
        /// </summary>
        /// <param name="codec">编解码器，不得为 null。存档模块只保存引用，不释放实现。</param>
        /// <exception cref="System.ArgumentNullException"><paramref name="codec"/> 为 null。</exception>
        /// <exception cref="System.ArgumentException">分节名为空或已经注册。</exception>
        void RegisterCodec(ISaveSectionCodec codec);

        /// <summary>注销一个分节编解码器，按分节名匹配。不存在返回 false。</summary>
        /// <param name="sectionName">分节名，不得为 null。</param>
        /// <returns>确实注销返回 true。</returns>
        /// <exception cref="System.ArgumentNullException"><paramref name="sectionName"/> 为 null。</exception>
        bool UnregisterCodec(string sectionName);

        /// <summary>
        /// 列出所有槽位摘要，按保存时间从新到旧排序。两个轮换文件都损坏的槽位也会列出，状态为
        /// <see cref="SaveLoadStatus.Corrupted"/>。冷路径，会分配数组和字符串。
        /// </summary>
        /// <returns>槽位摘要数组，目录为空时返回空数组，不返回 null。</returns>
        SaveSlotInfo[] ListSlots();

        /// <summary>
        /// 读取单个槽位的摘要，只读文件头，不加载整份存档。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="info">读到的摘要；槽位不存在时状态为 NotFound，读取失败时为具体原因。</param>
        /// <returns>槽位至少有一个文件时返回 true，即使文件已损坏。</returns>
        bool TryGetSlotInfo(string slot, out SaveSlotInfo info);

        /// <summary>
        /// 用已注册的分节编解码器组装文档并同步写档。阻塞主拍，只给工具和自检用。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        bool TrySave(string slot);

        /// <summary>
        /// 同步保存调用方给的文档。阻塞主拍，交给工作线程之前调用方不得再改文档。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">要保存的文档，不得为 null；调用方保留所有权。</param>
        /// <returns>写入并刷盘成功返回 true。</returns>
        bool TrySave(string slot, SaveDocument document);

        /// <summary>
        /// 异步写档，文档由已注册的分节编解码器在提交时组装。同一槽位已有写请求在飞时，
        /// 本次请求替换队列里尚未开始的那一个，保证最后提交的数据落盘。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="callback">完成回调，可为 null；不为 null 时在主拍调用一次。</param>
        /// <returns>请求已受理返回 true。受理后即使中途被更新的请求替换，回调仍会以 false 报一次。</returns>
        bool SaveAsync(string slot, ISaveCallback? callback);

        /// <summary>
        /// 异步写档。提交后调用方不得立即修改文档，要等回调返回或确认操作已被更新请求替换。
        /// </summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">要保存的文档，不得为 null。操作结束前归存档模块使用。</param>
        /// <param name="callback">完成回调，可为 null。</param>
        /// <returns>请求已受理返回 true。</returns>
        bool SaveAsync(string slot, SaveDocument document, ISaveCallback? callback);

        /// <summary>同步读档。阻塞主拍并直接做文件读取和校验，只给工具、自检和停后台前兜底用。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="document">读出的文档；失败时为 null。归调用方所有。</param>
        /// <returns>读取结果。</returns>
        SaveLoadStatus TryLoad(string slot, out SaveDocument? document);

        /// <summary>异步读档，编码、校验和文件读取在工作线程完成，回调在主拍。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <param name="callback">完成回调，不得为 null；成功时文档所有权转移给它。</param>
        /// <returns>请求已受理返回 true；槽位名非法或模块已关闭返回 false。</returns>
        bool LoadAsync(string slot, ISaveLoadCallback callback);

        /// <summary>
        /// 对文档应用所有已注册的分节编解码器的 <see cref="ISaveSectionCodec.Read"/>。缺分节时跳过，
        /// 单个实现抛异常只写日志，不影响其它分节。
        /// </summary>
        /// <param name="document">要应用的文档，不得为 null；调用方保留所有权。</param>
        void ApplyCodecs(SaveDocument document);

        /// <summary>删除一个槽位的两个轮换文件。槽位不存在也算成功。</summary>
        /// <param name="slot">槽位名，必须符合命名规则。</param>
        /// <returns>文件都删除成功返回 true。</returns>
        bool Delete(string slot);

        /// <summary>
        /// 把待写请求刷到磁盘：等待正在写的操作完成，把排队中的请求就地同步写完，并同步触发它们的回调。
        /// 停后台和退出前调用，避免被系统杀掉时丢掉最后一次存档。返回实际完成的操作数。
        /// </summary>
        /// <param name="timeoutMilliseconds">等待在飞写操作的毫秒数，必须大于 0；超时后放弃等待并写 Error 日志。</param>
        /// <returns>本次真正完成（成功或失败）的写操作数量。</returns>
        int FlushBlocking(int timeoutMilliseconds);
    }
}
