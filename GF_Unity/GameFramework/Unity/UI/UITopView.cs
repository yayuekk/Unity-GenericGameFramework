namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 最顶层视图基类，位于 Unity 层。挂在预制体根节点上，模块把它挂到 <c>Layer_Top</c> 下，
    /// 用于调试面板和断线重连等必须压住其它界面的内容。
    /// <para>寿命与分配：随预制体实例创建，卸载时归还实例池。线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public class UITopView : UIViewBase
    {
        /// <summary>层级固定为 <see cref="UILayer.Top"/>。</summary>
        public override UILayer Layer
        {
            get { return UILayer.Top; }
        }
    }
}
