using GameFramework.Save;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 异步读档完成回调，位于 Runtime。存档模块在主拍调用一次，成功时把整份文档交给回调。
    /// <para>
    /// 职责：接收状态和文档。文档的所有权在回调时转移给调用方，回调返回后模块不再持有，
    /// 调用方自己决定缓存、应用后丢弃，或用完归还给对象池。
    /// </para>
    /// <para>
    /// 寿命：由调用方创建并持有，存档模块只保存引用到操作结束，属于冷路径。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用，不并发；回调里可以发起写档或下一次读档。
    /// </para>
    /// </summary>
    public interface ISaveLoadCallback
    {
        /// <summary>
        /// 读档结束时在主拍调用一次。只有 <paramref name="status"/> 为
        /// <see cref="SaveLoadStatus.Ok"/> 时 <paramref name="document"/> 才非 null。
        /// </summary>
        /// <param name="slot">本次读档的槽位名。</param>
        /// <param name="status">读取结果。</param>
        /// <param name="document">读出的文档；失败时为 null。成功时所有权转移给回调。</param>
        void OnSaveLoaded(string slot, SaveLoadStatus status, SaveDocument? document);
    }
}
