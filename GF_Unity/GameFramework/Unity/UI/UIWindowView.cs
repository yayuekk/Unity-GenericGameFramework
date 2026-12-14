namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 窗口层视图基类，位于 Unity 层。挂在预制体根节点上，模块把它挂到 <c>Layer_Window</c> 下，
    /// 用于从主界面推进的二级窗口。
    /// <para>寿命与分配：随预制体实例创建，卸载时归还实例池。线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public class UIWindowView : UIViewBase
    {
        /// <summary>层级固定为 <see cref="UILayer.Window"/>。</summary>
        public override UILayer Layer
        {
            get { return UILayer.Window; }
        }
    }
}
