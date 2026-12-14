namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 异步写档完成回调，位于 Runtime。存档模块在主拍调用一次，报告是否成功落盘。
    /// <para>
    /// 职责：只接收结果，不持有文档；写档不可取消，取消请求不会被回调。
    /// </para>
    /// <para>
    /// 寿命：由调用方创建并持有，存档模块只保存引用到操作结束；回调返回后模块不再持有它。
    /// 每次写档新建一个或复用缓存实例都可以，属于冷路径。
    /// </para>
    /// <para>
    /// 线程：只在主拍调用，不并发；回调里可以发起下一次写档。
    /// </para>
    /// </summary>
    public interface ISaveCallback
    {
        /// <summary>
        /// 写档结束时在主拍调用一次。成功表示文件已刷盘；失败表示编码失败、目录不可用或写文件出错。
        /// </summary>
        /// <param name="slot">本次写档的槽位名。</param>
        /// <param name="success">确实写入并刷盘成功返回 true。</param>
        void OnSaveCompleted(string slot, bool success);
    }
}
