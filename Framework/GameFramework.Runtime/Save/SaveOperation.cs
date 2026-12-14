using System;
using GameFramework.Async;
using GameFramework.Logging;
using GameFramework.Save;
using GameFramework.Threading;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 一次异步读档或写档请求，位于 Runtime。同时是工作线程作业和主拍完成回调：工作线程只做编码、校验和文件读写，
    /// 主拍只做回调派发和队列推进。
    /// <para>
    /// 职责：携带槽位、文档和回调，记录结果，并给 <see cref="SaveModule.FlushBlocking"/> 提供一个可等待的完成标志。
    /// 不持有存储，也不管理队列；队列由存档模块持有。
    /// </para>
    /// <para>
    /// 寿命与分配：每次异步操作创建一个，属于冷路径分配；完成后由模块调用 <see cref="Release"/> 断开引用，
    /// 文档和回调的所有权按接口约定转移。同步写档路径不创建本类型。
    /// </para>
    /// <para>
    /// 线程：<see cref="Execute"/> 在工作线程；<see cref="OnCompleted"/>、<see cref="Deliver"/> 和
    /// <see cref="Release"/> 在主拍。结果字段靠 <c>volatile</c> 完成标志发布，等待方读到 true 之后才能读结果。
    /// </para>
    /// </summary>
    internal sealed class SaveOperation : IWorkerJob, IAsyncCallback
    {
        /// <summary>所属存档模块。由模块创建并持有本对象的引用到操作结束。</summary>
        private readonly SaveModule _module;

        /// <summary>槽位名。创建后不变。</summary>
        private readonly string _slot;

        /// <summary>要保存的文档；读档操作为 null。提交后到回调前归本操作使用。</summary>
        private SaveDocument? _document;

        /// <summary>写档完成回调，可为 null。</summary>
        private readonly ISaveCallback? _saveCallback;

        /// <summary>读档完成回调，可为 null；成功时文档所有权转给它。</summary>
        private readonly ISaveLoadCallback? _loadCallback;

        /// <summary>true 表示写档，false 表示读档。</summary>
        private readonly bool _isSave;

        /// <summary>工作线程写完之后置 true；volatile 用来向主线的等待方发布结果字段。</summary>
        private volatile bool _finished;

        /// <summary>写档结果。只在 <see cref="_finished"/> 为 true 后可信。</summary>
        private bool _success;

        /// <summary>读档结果。只在 <see cref="_finished"/> 为 true 后可信。</summary>
        private SaveLoadStatus _status;

        /// <summary>读出的文档。只在 <see cref="_finished"/> 为 true 后可信，交付后置 null。</summary>
        private SaveDocument? _result;

        /// <summary>回调是否已经交付过。主线和刷盘路径都可能交付，用这个标志避免重复回调。</summary>
        private bool _delivered;

        /// <summary>
        /// 创建一次操作。只由 <see cref="SaveModule"/> 调用。
        /// </summary>
        /// <param name="module">所属模块，不得为 null。</param>
        /// <param name="slot">槽位名，必须是已经校验过的名字。</param>
        /// <param name="isSave">true 表示写档。</param>
        /// <param name="document">写档文档；读档时传 null。</param>
        /// <param name="saveCallback">写档回调，可为 null。</param>
        /// <param name="loadCallback">读档回调，可为 null。</param>
        public SaveOperation(
            SaveModule module,
            string slot,
            bool isSave,
            SaveDocument? document,
            ISaveCallback? saveCallback,
            ISaveLoadCallback? loadCallback)
        {
            _module = module;
            _slot = slot;
            _isSave = isSave;
            _document = document;
            _saveCallback = saveCallback;
            _loadCallback = loadCallback;
            _status = SaveLoadStatus.Unavailable;
        }

        /// <summary>槽位名。只读。</summary>
        public string Slot
        {
            get { return _slot; }
        }

        /// <summary>true 表示写档，false 表示读档。</summary>
        public bool IsSave
        {
            get { return _isSave; }
        }

        /// <summary>写档回调，可为 null。只在交付时读取。</summary>
        public ISaveCallback? SaveCallback
        {
            get { return _saveCallback; }
        }

        /// <summary>读档回调，可为 null。只在交付时读取。</summary>
        public ISaveLoadCallback? LoadCallback
        {
            get { return _loadCallback; }
        }

        /// <summary>写档结果。只在 <see cref="IsFinished"/> 为 true 后可信。</summary>
        public bool Success
        {
            get { return _success; }
        }

        /// <summary>读档结果。只在 <see cref="IsFinished"/> 为 true 后可信。</summary>
        public SaveLoadStatus Status
        {
            get { return _status; }
        }

        /// <summary>读出的文档。交付后置 null，避免模块继续持有。</summary>
        public SaveDocument? Result
        {
            get { return _result; }
        }

        /// <summary>工作线程是否已经写完结果。</summary>
        public bool IsFinished
        {
            get { return _finished; }
        }

        /// <summary>
        /// 工作线程入口：写档就编码并写文件，读档就读取并校验。异常一律转成失败结果，
        /// 保证完成标志一定置位，主拍等待不会卡死。取消令牌被忽略，写盘不允许中途放弃。
        /// </summary>
        /// <param name="cancellation">本次提交的取消令牌，本类型不使用。</param>
        public void Execute(CancellationToken cancellation)
        {
            try
            {
                if (_isSave)
                {
                    _success = _document != null && _module.ExecuteSave(_slot, _document);
                }
                else
                {
                    _status = _module.ExecuteLoad(_slot, out _result);
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                _success = false;
                _status = SaveLoadStatus.IoError;
                _result = null;
            }
            finally
            {
                _finished = true;
            }
        }

        /// <summary>
        /// 异步系统在主拍派发完成时调用一次，把控制权交回模块推进队列。
        /// </summary>
        /// <param name="handle">刚刚完成的异步操作凭证，本类型不使用。</param>
        public void OnCompleted(AsyncHandle handle)
        {
            _module.CompleteOperation(this);
        }

        /// <summary>
        /// 在主拍就地执行一次。只给 <see cref="SaveModule.FlushBlocking"/> 在停后台前补齐排队请求用。
        /// </summary>
        public void ExecuteSynchronously()
        {
            Execute(default);
        }

        /// <summary>
        /// 等结果写完，最多等指定毫秒。主拍调用；等待期间工作线程照常推进。
        /// </summary>
        /// <param name="timeoutMilliseconds">最长等待毫秒数，必须大于 0。</param>
        /// <returns>在超时前写完返回 true。</returns>
        public bool WaitForCompletion(int timeoutMilliseconds)
        {
            if (_finished)
            {
                return true;
            }

            long frequency = System.Diagnostics.Stopwatch.Frequency;
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() +
                            (long)(timeoutMilliseconds * (frequency / 1000.0));
            while (!_finished)
            {
                if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadline)
                {
                    return false;
                }

                System.Threading.Thread.Sleep(1);
            }

            return true;
        }

        /// <summary>
        /// 交付回调。重复调用是空操作；回调抛出的异常被捕获并写日志，不影响队列推进。
        /// 交付后文档所有权转移给回调或随 <see cref="Release"/> 丢弃。
        /// </summary>
        public void Deliver()
        {
            if (_delivered)
            {
                return;
            }

            _delivered = true;
            SaveDocument? result = _result;
            _result = null;
            try
            {
                if (_isSave)
                {
                    ISaveCallback? saveCallback = _saveCallback;
                    if (saveCallback != null)
                    {
                        saveCallback.OnSaveCompleted(_slot, _success);
                    }
                }
                else
                {
                    ISaveLoadCallback? loadCallback = _loadCallback;
                    if (loadCallback != null)
                    {
                        loadCallback.OnSaveLoaded(_slot, _status, result);
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }
        }

        /// <summary>
        /// 断开文档和回调引用，让本次操作尽快不可达。重复调用是空操作，不触发回调。
        /// </summary>
        public void Release()
        {
            _document = null;
            _result = null;
        }
    }
}
