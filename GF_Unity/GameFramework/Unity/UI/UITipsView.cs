namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 飘字层视图基类，位于 Unity 层。挂在预制体根节点上，模块把它挂到 <c>Layer_Tips</c> 下，
    /// 用于短时提示和浮动文字。
    /// <para>寿命与分配：随预制体实例创建，卸载时归还实例池。线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public class UITipsView : UIViewBase
    {
        /// <summary>层级固定为 <see cref="UILayer.Tips"/>。</summary>
        public override UILayer Layer
        {
            get { return UILayer.Tips; }
        }
    }
}
