using System;
using System.IO;
using GameFramework.Logging;
using GameFramework.Threading;

namespace GameFramework.Runtime.Host
{
    /// <summary>
    /// <see cref="IRuntimeHost"/> 的 Runtime 默认组合，位于 Runtime。给服务器自检和还没接入引擎的宿主用：
    /// 主线程端口把构造组合根的线程当作主拍，生命周期固定为「未暂停、有焦点、未退出」，
    /// 路径取进程工作目录和系统临时目录。真实宿主应自己实现三个端口并注入。
    /// <para>
    /// 层：Runtime 的默认实现，不引用 <c>UnityEngine</c>。Unity 层不使用它，改用 <c>UnityRuntimeHost</c>。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="CreateDefault"/> 在创建组合根时一次分配，组合根只持有引用；路径字符串和图个端口对象
    /// 都属于启动期长生命分配。<see cref="CreateDefault"/> 是冷路径，允许分配。
    /// </para>
    /// <para>
    /// 线程：创建后字段不再变化；<see cref="IMainThread.TryPost"/> 只在构造线程上就地执行，其它线程调用返回 false，
    /// 不会把命令误跑到工作线程。
    /// </para>
    /// </summary>
    public sealed class RuntimeHost : IRuntimeHost
    {
        /// <summary>主线程端口。构造时捕获当前线程，之后不再更换。</summary>
        private readonly IMainThread _mainThread;

        /// <summary>生命周期端口。默认实现固定返回未暂停、有焦点、未退出。</summary>
        private readonly IAppLifecycle _lifecycle;

        /// <summary>路径端口。路径字符串在构造时一次算好。</summary>
        private readonly IPathProvider _paths;

        /// <summary>
        /// 用显式端口创建宿主集合。构造属于启动期分配，之后字段不再变化。
        /// </summary>
        /// <param name="mainThread">主线程端口，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <param name="lifecycle">生命周期端口，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <param name="paths">路径端口，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException">任一端口为 null。</exception>
        public RuntimeHost(IMainThread mainThread, IAppLifecycle lifecycle, IPathProvider paths)
        {
            if (mainThread == null)
            {
                throw new ArgumentNullException(nameof(mainThread));
            }

            if (lifecycle == null)
            {
                throw new ArgumentNullException(nameof(lifecycle));
            }

            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            _mainThread = mainThread;
            _lifecycle = lifecycle;
            _paths = paths;
        }

        /// <summary>主线程端口，构造时注入，只读。</summary>
        public IMainThread MainThread
        {
            get { return _mainThread; }
        }

        /// <summary>生命周期端口，构造时注入，只读。</summary>
        public IAppLifecycle Lifecycle
        {
            get { return _lifecycle; }
        }

        /// <summary>路径端口，构造时注入，只读。</summary>
        public IPathProvider Paths
        {
            get { return _paths; }
        }

        /// <summary>
        /// 创建默认组合：构造线程为主拍，生命周期固定空闲，路径取进程工作目录和系统临时目录。
        /// 冷路径，一次分配；不算静态单例，每次调用返回独立实例。
        /// </summary>
        /// <returns>可直接交给组合根的宿主集合。</returns>
        public static RuntimeHost CreateDefault()
        {
            return new RuntimeHost(
                new SingleThreadMainThread(),
                new DefaultAppLifecycle(),
                new DefaultPathProvider());
        }
    }

    /// <summary>
    /// 单线程宿主的主线程端口，位于 Runtime。构造时记下当前线程作为主拍：
    /// <see cref="IsMainThread"/> 只和这个线程比较，<see cref="TryPost"/> 只有在该线程上才就地执行命令。
    /// 没有主拍队列，所以别的线程投递一律返回 false，避免命令悄悄跑到工作线程上。
    /// <para>
    /// 寿命：由 <see cref="RuntimeHost.CreateDefault"/> 在启动期创建，属于启动期长生命分配；
    /// 只保存一个线程 ID。
    /// </para>
    /// <para>
    /// 线程：两个成员都可以从任意线程调用，不分配。命令抛出的异常写 Error 日志后继续返回 true。
    /// </para>
    /// </summary>
    internal sealed class SingleThreadMainThread : IMainThread
    {
        /// <summary>创建组合根的线程 ID，之后不变。</summary>
        private readonly int _threadId;

        /// <summary>把当前线程记为主拍。构造属于启动期分配。</summary>
        public SingleThreadMainThread()
        {
            _threadId = Environment.CurrentManagedThreadId;
        }

        /// <summary>当前线程是否就是构造时的线程。</summary>
        public bool IsMainThread
        {
            get { return Environment.CurrentManagedThreadId == _threadId; }
        }

        /// <summary>
        /// 在主拍线程上就地执行命令；不在主拍线程时返回 false，不执行。
        /// </summary>
        /// <param name="command">要执行的命令，不得为 null。执行完调用方可以归还它。</param>
        /// <returns>在主拍线程上执行返回 true；其它线程返回 false。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="command"/> 为 null。</exception>
        public bool TryPost(IMainThreadCommand command)
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (Environment.CurrentManagedThreadId != _threadId)
            {
                return false;
            }

            try
            {
                command.Execute();
            }
            catch (Exception exception)
            {
                Log.Error(exception);
            }

            return true;
        }
    }

    /// <summary>
    /// 默认生命周期端口，位于 Runtime。所有查询固定返回「未暂停、有焦点、未退出」，
    /// 给没有生命周期概念的服务器自检和单线程宿主使用。
    /// <para>
    /// 寿命与线程：无状态，启动期创建一次；所有成员只读，任意线程可调用，不分配。
    /// </para>
    /// </summary>
    internal sealed class DefaultAppLifecycle : IAppLifecycle
    {
        /// <summary>固定为 false。</summary>
        public bool IsPaused
        {
            get { return false; }
        }

        /// <summary>固定为 true。</summary>
        public bool IsFocused
        {
            get { return true; }
        }

        /// <summary>固定为 false。</summary>
        public bool IsQuitting
        {
            get { return false; }
        }
    }

    /// <summary>
    /// 默认路径端口，位于 Runtime。持久化目录取进程工作目录，只读资源目录取程序集所在目录，
    /// 临时目录取系统临时目录。路径在构造时一次算好，之后不再拼接。
    /// <para>
    /// 寿命：由 <see cref="RuntimeHost.CreateDefault"/> 在启动期创建，三个字符串属于启动期长生命分配。
    /// </para>
    /// <para>
    /// 线程：只读属性，任意线程可调用，不分配；目录不保证已经存在。
    /// </para>
    /// </summary>
    internal sealed class DefaultPathProvider : IPathProvider
    {
        /// <summary>持久化目录，构造时由工作目录算出。</summary>
        private readonly string _persistentDataPath;

        /// <summary>只读资源目录，构造时由程序集目录算出。</summary>
        private readonly string _streamingAssetsPath;

        /// <summary>临时目录，构造时由系统临时目录算出。</summary>
        private readonly string _temporaryCachePath;

        /// <summary>计算三个路径。构造属于启动期分配。</summary>
        public DefaultPathProvider()
        {
            string baseDirectory = AppContext.BaseDirectory;
            _persistentDataPath = Path.Combine(baseDirectory, "Data");
            _streamingAssetsPath = Path.Combine(baseDirectory, "StreamingAssets");
            _temporaryCachePath = Path.Combine(Path.GetTempPath(), "GameFramework");
        }

        /// <summary>持久化目录。</summary>
        public string PersistentDataPath
        {
            get { return _persistentDataPath; }
        }

        /// <summary>只读资源目录。</summary>
        public string StreamingAssetsPath
        {
            get { return _streamingAssetsPath; }
        }

        /// <summary>临时目录。</summary>
        public string TemporaryCachePath
        {
            get { return _temporaryCachePath; }
        }
    }
}
