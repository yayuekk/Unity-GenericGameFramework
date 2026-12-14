namespace GameFramework.Unity.UI
{
    /// <summary>
    /// 子视图基类，位于 Unity 层。挂在父视图内部的小界面预制体根节点上，不占七个层级，
    /// 由父视图通过资源模块创建并管理。父视图关闭或卸载时递归销毁，实例归还对象池，不进入缓存。
    /// <para>
    /// 子视图有完整生命周期、事件袋、组件绑定和子视图树，可以继续创建更小的子视图。
    /// 寿命与分配：随父视图创建和销毁，属于池化复用。线程：只在 Unity 主线程使用。
    /// </para>
    /// </summary>
    public class UIChildView : UIViewBase
    {
        /// <summary>层级固定为 <see cref="UILayer.None"/>，永远挂在父视图下面。</summary>
        public override UILayer Layer
        {
            get { return UILayer.None; }
        }
    }
}
