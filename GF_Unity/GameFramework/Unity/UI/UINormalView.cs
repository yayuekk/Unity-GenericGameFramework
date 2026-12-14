namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 常规层视图基类，位于 Unity 层。挂在预制体根节点上，模块把它挂到 <c>Layer_Normal</c> 下，
    /// 用于主界面、背包和普通功能界面。
    /// <para>寿命与分配：随预制体实例创建，卸载时归还实例池。线程：只在 Unity 主线程使用。</para>
    /// </summary>
    public class UINormalView : UIViewBase
    {
        /// <summary>层级固定为 <see cref="UILayer.Normal"/>。</summary>
        public override UILayer Layer
        {
            get { return UILayer.Normal; }
        }
    }
}
