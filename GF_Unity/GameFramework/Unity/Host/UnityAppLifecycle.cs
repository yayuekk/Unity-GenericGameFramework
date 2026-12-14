using GameFramework.Runtime.Host;

namespace GameFramework.Unity.Host
{
    /// <summary>
    /// Unity 生命周期端口，位于 Unity 层。由隐藏的 <see cref="UnityRuntimeDriver"/> 在
    /// <c>OnApplicationPause</c>、<c>OnApplicationFocus</c>、<c>OnApplicationQuit</c> 里写入，
    /// Runtime 只读取三个布尔状态。
    /// <para>
    /// 层：Unity 宿主实现。写入只发生在 Unity 主线程；工作线程可能读取，所以字段用 <c>volatile</c>，
    /// 保证读到最新值。本类型不调用任何 Unity API，也不分配。
    /// </para>
    /// <para>
    /// 寿命：与 <see cref="UnityRuntimeBootstrap"/> 同寿命，启动期创建一次，关闭后丢弃。
    /// </para>
    /// <para>
    /// 线程：所有属性可在任意线程读取；写入方法由驱动对象在 Unity 主线程调用。
    /// </para>
    /// </summary>
    public sealed class UnityAppLifecycle : IAppLifecycle
    {
        /// <summary>是否暂停。移动端切后台时为 true，默认 false。</summary>
        private volatile bool _isPaused;

        /// <summary>是否拥有焦点。默认 true，窗口失焦时由驱动对象写入 false。</summary>
        private volatile bool _isFocused = true;

        /// <summary>是否正在退出。默认 false，退出回调里置 true 后不再复位。</summary>
        private volatile bool _isQuitting;

        /// <summary>应用是否处于暂停状态。</summary>
        public bool IsPaused
        {
            get { return _isPaused; }
        }

        /// <summary>应用是否拥有焦点。</summary>
        public bool IsFocused
        {
            get { return _isFocused; }
        }

        /// <summary>应用是否正在退出。</summary>
        public bool IsQuitting
        {
            get { return _isQuitting; }
        }

        /// <summary>写入暂停状态。由 Unity 主线程的驱动对象调用，工作线程可读。</summary>
        /// <param name="isPaused">true 表示切到后台或挂起。</param>
        public void SetPaused(bool isPaused)
        {
            _isPaused = isPaused;
        }

        /// <summary>写入焦点状态。由 Unity 主线程的驱动对象调用，工作线程可读。</summary>
        /// <param name="isFocused">true 表示窗口重新获得焦点。</param>
        public void SetFocused(bool isFocused)
        {
            _isFocused = isFocused;
        }

        /// <summary>标记应用正在退出。只置位不复位，重复调用是空操作。</summary>
        public void MarkQuitting()
        {
            _isQuitting = true;
        }
    }
}
