using System;

namespace GameFramework.Unity.UI
{
    /// <summary>
    /// UI 层级，位于 Unity 层。七个层级各对应 <c>GameFramework.prefab</c> 里 <c>UISystem</c> 下的
    /// 一个 Canvas，索引越大排序号越高、越靠前显示。
    /// <para>
    /// 层级由预制体根节点挂的视图基类决定：<see cref="UIBackgroundView"/> 对应 <see cref="Background"/>，
    /// <see cref="UINormalView"/> 对应 <see cref="Normal"/>，依此类推；<see cref="UIChildView"/> 对应
    /// <see cref="None"/>，不占层级。
    /// </para>
    /// <para>寿命与分配：枚举值编译进程序集，不分配。线程：只在 Unity 主线程读取。</para>
    /// </summary>
    public enum UILayer
    {
        /// <summary>不占层级，只给挂在父视图下面的子视图使用。</summary>
        None = -1,

        /// <summary>背景层，常驻底层内容，排序号最低。</summary>
        Background = 0,

        /// <summary>常规层，主界面、背包和普通功能界面。</summary>
        Normal = 1,

        /// <summary>窗口层，从主界面推进的二级窗口。</summary>
        Window = 2,

        /// <summary>弹窗层，确认框和提示弹窗。</summary>
        Popup = 3,

        /// <summary>飘字层，短时提示和浮动文字。</summary>
        Tips = 4,

        /// <summary>引导层，新手引导的遮罩和高亮。</summary>
        Guide = 5,

        /// <summary>最顶层，调试面板和断线重连等必须压住其它界面的内容。</summary>
        Top = 6,
    }

    /// <summary>
    /// UI 层级常量，位于 Unity 层。给编辑器工具和运行期提供一致的层数、名字和默认排序参数，
    /// 避免在预制体、模块和工具里各写一份。
    /// <para>寿命与分配：只读静态数组，启动前由类型初始化一次。线程：只读，主线程使用。</para>
    /// </summary>
    public static class UILayers
    {
        /// <summary>正式层级数量，不含 <see cref="UILayer.None"/>。</summary>
        public const int Count = 7;

        /// <summary>默认排序号起点，对应 Background 层。</summary>
        public const int DefaultSortingStart = 100;

        /// <summary>相邻层级的排序号步长。</summary>
        public const int DefaultSortingStep = 100;

        /// <summary>层级对象名，下标与 <see cref="UILayer"/> 的 0 到 6 一一对应。</summary>
        private static readonly string[] Names =
        {
            "Layer_Background",
            "Layer_Normal",
            "Layer_Window",
            "Layer_Popup",
            "Layer_Tips",
            "Layer_Guide",
            "Layer_Top",
        };

        /// <summary>层级中文名，下标与 <see cref="UILayer"/> 的 0 到 6 一一对应，给编辑器下拉框显示。</summary>
        private static readonly string[] DisplayNames =
        {
            "背景层 Background（100）",
            "常规层 Normal（200）",
            "窗口层 Window（300）",
            "弹窗层 Popup（400）",
            "飘字层 Tips（500）",
            "引导层 Guide（600）",
            "顶层 Top（700）",
        };

        /// <summary>层级的中文显示名，编辑器工具和日志共用。不分配内存。</summary>
        /// <param name="layer">任意层级。</param>
        /// <returns>正式层级对应的中文名；<see cref="UILayer.None"/> 返回子视图说明。</returns>
        public static string GetDisplayName(UILayer layer)
        {
            int index = (int)layer;
            return index >= 0 && index < DisplayNames.Length ? DisplayNames[index] : "子视图（不占层级）";
        }

        /// <summary>取层级对应的视图基类。编辑器切换层级时用它替换预制体根节点的组件类型。</summary>
        /// <param name="layer">任意层级。</param>
        /// <returns>该层级要求的视图基类，不会返回 null。</returns>
        public static Type GetViewType(UILayer layer)
        {
            switch (layer)
            {
                case UILayer.Background:
                    return typeof(UIBackgroundView);
                case UILayer.Normal:
                    return typeof(UINormalView);
                case UILayer.Window:
                    return typeof(UIWindowView);
                case UILayer.Popup:
                    return typeof(UIPopupView);
                case UILayer.Tips:
                    return typeof(UITipsView);
                case UILayer.Guide:
                    return typeof(UIGuideView);
                case UILayer.Top:
                    return typeof(UITopView);
                default:
                    return typeof(UIChildView);
            }
        }

        /// <summary>取视图组件类型对应的层级；其它类型返回 <see cref="UILayer.None"/>。</summary>
        /// <param name="viewType">视图组件类型，可为 null。</param>
        /// <returns>对应层级，未知类型返回 <see cref="UILayer.None"/>。</returns>
        public static UILayer GetLayerOf(Type viewType)
        {
            if (viewType == null)
            {
                return UILayer.None;
            }

            for (int i = 0; i < Count; i++)
            {
                if (GetViewType((UILayer)i) == viewType)
                {
                    return (UILayer)i;
                }
            }

            return UILayer.None;
        }

        /// <summary>层级对象名，编辑器和运行期共用。</summary>
        /// <param name="layer">正式层级，不能是 <see cref="UILayer.None"/>。</param>
        /// <returns>该层级在 UISystem 下的子对象名。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="layer"/> 不是正式层级。</exception>
        public static string GetName(UILayer layer)
        {
            int index = (int)layer;
            if (index < 0 || index >= Names.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(layer), layer, "UILayer.None 没有层级对象名。");
            }

            return Names[index];
        }

        /// <summary>取排序号；<see cref="UILayer.None"/> 返回 0。</summary>
        /// <param name="layer">层级。</param>
        /// <param name="start">Background 的排序号。</param>
        /// <param name="step">相邻层级的步长。</param>
        /// <returns>该层 Canvas 的排序号。</returns>
        public static int GetSortingOrder(UILayer layer, int start, int step)
        {
            int index = (int)layer;
            return index < 0 ? 0 : start + index * step;
        }

        /// <summary>把整数转成层级，越界返回 <see cref="UILayer.None"/>。给 Lua 和诊断使用。</summary>
        /// <param name="value">整数层级。</param>
        /// <returns>合法层级或 <see cref="UILayer.None"/>。</returns>
        public static UILayer FromInt32(int value)
        {
            return value >= 0 && value < Count ? (UILayer)value : UILayer.None;
        }
    }
}
