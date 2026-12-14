namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 背景层视图基类，位于 Unity 层。挂在预制体根节点上，模块把它挂到 <c>Layer_Background</c> 下，
    /// 排序号最低，适合常驻背景。
    /// <para>寿命与分配：随预制体实例创建，卸载时归还实例池。线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public class UIBackgroundView : UIViewBase
    {
        /// <summary>层级固定为 <see cref="UILayer.Background"/>。</summary>
        public override UILayer Layer
        {
            get { return UILayer.Background; }
        }
    }
}
