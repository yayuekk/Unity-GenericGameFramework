// 只在 Unity 编辑器里编译和显示：编辑器播放模式定义 UNITY_EDITOR，播放器构建里不定义，
// 因此发布包既不会画出面板，也不会把这块 IMGUI 代码带进构建产物。
#if UNITY_EDITOR
using System.Text;
using GameFramework.Diagnostics;
using GameFramework.Unity.Host;
using UnityEngine;

namespace GameFramework.Unity.Diagnostics
{
    /// <summary>
    /// 屏幕实时性能面板，位于 Unity 层。把 <see cref="PerformanceMonitor"/> 的当前压力、帧耗时、
    /// CPU/GPU 占用、内存和区间分位画在左上角，方便运行时直接观察；同时画出最近帧耗时的柱状趋势。
    /// 不依赖 UGUI、TextMeshPro 或 Canvas，用 IMGUI 绘制，场景里挂上即可。
    /// <para>
    /// 编译范围：整份文件在 <c>#if UNITY_EDITOR</c> 内。编辑器播放模式有 <c>UNITY_EDITOR</c> 所以可用；
    /// 播放器构建（含 Development Build）不定义这个符号，类型不存在，面板不会出现，代码也不进构建产物。
    /// 需要在开发包里也看面板时，把文件首行的条件改成 <c>#if UNITY_EDITOR || DEVELOPMENT_BUILD</c>。
    /// </para>
    /// <para>
    /// 寿命：由业务在运行时 <c>AddComponent</c> 创建（例如 <c>GameManager</c>），随宿主对象销毁。
    /// GUIStyle、GUIContent、StringBuilder、样本数组都在第一次刷新时一次分配，属于启动期长生命，
    /// 之后不再新建；面板隐藏时不刷新也不绘制。
    /// </para>
    /// <para>
    /// 分配：每帧只有一次缓存字符串的 <c>GUI.Label</c> 和若干 <c>GUI.DrawTexture</c>，本类型不分配；
    /// 文本按 0.25 秒的刷新间隔重建一次，每次只产生一份小字符串，
    /// 不用 <c>string.Format</c>、插值和 <c>ToString</c>。数字格式化走复用缓冲区，逐位追加。
    /// </para>
    /// <para>
    /// 线程：只允许 Unity 主线程使用。默认按 F1 显示或隐藏，按键可通过
    /// <see cref="Configure"/> 改；项目关掉旧输入系统时按键不生效，改用
    /// <see cref="IsVisible"/> 控制显隐。按 F2 在 <c>1 / 1.25 / 1.5 / 2 / 2.5</c> 倍字号之间循环，
    /// 默认 1.5 倍（16 像素基准字号 → 24 像素）。监控器未安装时面板显示提示文字，不抛异常。
    /// </para>
    /// </summary>
    public sealed class PerformanceOverlay : MonoBehaviour
    {
        /// <summary>柱状趋势最多使用的样本数量。超过后只画最新的这一段，避免柱子细到看不见。</summary>
        private const int MaxGraphSamples = 120;

        /// <summary>默认面板宽度，像素。乘以缩放系数后使用。</summary>
        private const float BasePanelWidth = 520f;

        /// <summary>默认字号，像素。乘以缩放系数后使用。</summary>
        private const float BaseFontSize = 16f;

        /// <summary>默认每行文字高度，像素。乘以缩放系数后使用，约为字号的 1.4 倍。</summary>
        private const float BaseLineHeight = 22f;

        /// <summary>默认趋势图高度，像素。乘以缩放系数后使用。</summary>
        private const float BaseGraphHeight = 56f;

        /// <summary>面板与屏幕边缘的距离，像素。</summary>
        private const float Margin = 10f;

        /// <summary>面板内文字与左右边框的距离，像素。</summary>
        private const float PaddingX = 8f;

        /// <summary>面板内文字与上下边框的距离，像素。</summary>
        private const float PaddingY = 6f;

        /// <summary>固定的文本行数，用于一次算完面板高度。</summary>
        private const int LineCount = 8;

        /// <summary>调整字号的按键。按下后按 <see cref="ScaleSteps"/> 循环，面板隐藏时同样生效。</summary>
        private const KeyCode ScaleKey = KeyCode.F2;

        /// <summary>可用字号档位。运行时按 F2 循环，静态只读，启动期一次分配。</summary>
        private static readonly float[] ScaleSteps = { 1f, 1.25f, 1.5f, 2f, 2.5f };

        /// <summary>压力等级的名字，按 <see cref="PerformancePressure"/> 的数值索引。静态只读，启动期一次分配。</summary>
        private static readonly string[] PressureNames = { "未知", "正常", "偏高", "高", "临界" };

        /// <summary>压力等级对应的富文本颜色标签，与 <see cref="PressureColors"/> 一一对应。</summary>
        private static readonly string[] PressureColorTags = { "#9E9E9E", "#00C853", "#FF9800", "#F44336", "#FF4081" };

        /// <summary>趋势柱使用的颜色，按 <see cref="PerformancePressure"/> 的数值索引。静态只读，启动期一次分配。</summary>
        private static readonly Color[] PressureColors =
        {
            new Color32(158, 158, 158, 255),
            new Color32(0, 200, 83, 255),
            new Color32(255, 152, 0, 255),
            new Color32(244, 67, 54, 255),
            new Color32(255, 64, 129, 255),
        };

        /// <summary>监控器。为 null 时每次刷新都从 <see cref="UnityRuntimeBootstrap.DebugMonitor"/> 取。</summary>
        private PerformanceMonitor _monitor;

        /// <summary>趋势图用的样本快照。第一次刷新时按监控器历史容量分配，之后复用。</summary>
        private PerformanceSample[] _samples;

        /// <summary>文本缓冲。容量一次给足，刷新时 <c>Clear</c> 复用，不扩容。</summary>
        private StringBuilder _builder;

        /// <summary>数字逐位追加时用的字符缓冲。只在刷新时使用，一个实例复用。</summary>
        private readonly char[] _digits = new char[24];

        /// <summary>给 <c>GUI.Label</c> 用的缓存内容。刷新时只改 <c>text</c> 字段，不新建对象。</summary>
        private GUIContent _content;

        /// <summary>标签样式。第一次绘制时从皮肤复制一次，之后复用。</summary>
        private GUIStyle _style;

        /// <summary>面板文本重建间隔，秒。热路径每帧只读缓存字符串。</summary>
        private float _refreshIntervalSeconds = 0.25f;

        /// <summary>统计窗口秒数，用于 P50/P95/P99。小于等于 0 时统计全部历史。</summary>
        private float _statsWindowSeconds = 30f;

        /// <summary>面板缩放系数，影响字号、行高和面板宽高。默认 1.5 倍，即 24 像素字号。</summary>
        private float _scale = 1.5f;

        /// <summary>当前缩放档位在 <see cref="ScaleSteps"/> 里的下标。F2 循环时使用。</summary>
        private int _scaleIndex = 2;

        /// <summary>显示或隐藏面板的按键。</summary>
        private KeyCode _toggleKey = KeyCode.F1;

        /// <summary>按键名字，用于面板标题提示。初始化时取一次，避免每帧 <c>ToString</c>。</summary>
        private string _toggleKeyName = "F1";

        /// <summary>是否显示面板。默认显示。</summary>
        private bool _visible = true;

        /// <summary>上次重建文本的时间，非缩放秒。</summary>
        private float _lastRefreshTime = float.NegativeInfinity;

        /// <summary>趋势图当前有效样本数，刷新时更新。</summary>
        private int _graphCount;

        /// <summary>趋势图纵轴参考值，毫秒。刷新时按样本最大值更新，至少覆盖一帧 60 FPS。</summary>
        private float _graphMaxMilliseconds = 16.7f;

        /// <summary>实时帧耗时的平滑值，毫秒。每帧更新，用来给面板一个跟手的 FPS。</summary>
        private float _smoothedFrameMilliseconds;

        /// <summary>当前是否显示面板。写入后下一帧生效，不分配。</summary>
        public bool IsVisible
        {
            get { return _visible; }
            set { _visible = value; }
        }

        /// <summary>当前使用的监控器。未安装时为 null。</summary>
        public PerformanceMonitor Monitor
        {
            get { return EnsureMonitor(); }
        }

        /// <summary>
        /// 绑定监控器并可选地调整刷新节奏。由创建方在 <c>AddComponent</c> 之后调用一次；
        /// 不调用也能工作，面板会自己从 <see cref="UnityRuntimeBootstrap.DebugMonitor"/> 取监控器。
        /// </summary>
        /// <param name="monitor">要显示的监控器，不得为 null；调用方保留所有权，本组件不释放它。</param>
        /// <param name="refreshIntervalSeconds">文本重建间隔秒数，必须大于 0；小于等于 0 时退回 0.25。</param>
        /// <param name="toggleKey">显示/隐藏按键。</param>
        /// <param name="scale">整体缩放系数，必须大于 0；小于等于 0 时退回 1.5。运行时按 F2 在
        /// <see cref="ScaleSteps"/> 的档位之间循环，最小档为 1 倍（16 像素字号）。</param>
        public void Configure(
            PerformanceMonitor monitor,
            float refreshIntervalSeconds = 0.25f,
            KeyCode toggleKey = KeyCode.F1,
            float scale = 1.5f)
        {
            _monitor = monitor;
            _refreshIntervalSeconds = refreshIntervalSeconds > 0f ? refreshIntervalSeconds : 0.25f;
            _toggleKey = toggleKey;
            _toggleKeyName = toggleKey.ToString();
            _scale = scale > 0f ? scale : 1.5f;
            _scaleIndex = FindNearestScaleIndex(_scale);
            _lastRefreshTime = float.NegativeInfinity;

            // 缩放变了，字号要跟着变；样式在下次 OnGUI 里重建。
            _style = null;
        }

        /// <summary>
        /// 每帧更新平滑帧耗时并处理显隐按键；到达刷新间隔时重建面板文本。主线程调用，本方法不分配。
        /// </summary>
        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(_toggleKey))
            {
                _visible = !_visible;
            }

            if (Input.GetKeyDown(ScaleKey))
            {
                CycleScale();
            }
#endif

            float deltaSeconds = UnityEngine.Time.unscaledDeltaTime;
            if (deltaSeconds > 0f)
            {
                float frameMilliseconds = deltaSeconds * 1000f;
                _smoothedFrameMilliseconds = _smoothedFrameMilliseconds <= 0f
                    ? frameMilliseconds
                    : Mathf.Lerp(_smoothedFrameMilliseconds, frameMilliseconds, 0.1f);
            }

            if (!_visible)
            {
                return;
            }

            float now = UnityEngine.Time.unscaledTime;
            if (now - _lastRefreshTime < _refreshIntervalSeconds)
            {
                return;
            }

            _lastRefreshTime = now;
            Rebuild();
        }

        /// <summary>
        /// 切到 <see cref="ScaleSteps"/> 的下一档并丢弃旧样式，下一帧按新字号重建。
        /// 由 F2 触发，主线程调用，不分配。
        /// </summary>
        private void CycleScale()
        {
            _scaleIndex++;
            if (_scaleIndex >= ScaleSteps.Length)
            {
                _scaleIndex = 0;
            }

            _scale = ScaleSteps[_scaleIndex];
            _style = null;
        }

        /// <summary>
        /// 找与给定缩放最接近的档位下标，供 <see cref="Configure"/> 对齐 F2 的循环起点。不分配。
        /// </summary>
        /// <param name="scale">调用方传入的缩放系数，必须大于 0。</param>
        /// <returns><see cref="ScaleSteps"/> 里的下标，始终落在数组范围内。</returns>
        private static int FindNearestScaleIndex(float scale)
        {
            int best = 0;
            float bestDelta = float.MaxValue;
            for (int i = 0; i < ScaleSteps.Length; i++)
            {
                float delta = Mathf.Abs(ScaleSteps[i] - scale);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// 绘制面板。只在 Repaint 事件里画，布局用固定矩形，不需要 Layout 事件；
        /// 面板隐藏或没有文本时直接返回。主线程调用。
        /// </summary>
        private void OnGUI()
        {
            if (!_visible || UnityEngine.Event.current.type != EventType.Repaint)
            {
                return;
            }

            EnsureBuffers();
            if (_content.text == null || _builder.Length == 0)
            {
                Rebuild();
            }

            EnsureStyle();

            float scale = _scale;
            float panelWidth = BasePanelWidth * scale;
            float lineHeight = BaseLineHeight * scale;
            float graphHeight = BaseGraphHeight * scale;
            float textHeight = (LineCount + 0.4f) * lineHeight;
            float panelHeight = textHeight + graphHeight + PaddingY * 2f * scale + lineHeight * 0.4f;

            Rect panel = new Rect(Margin, Margin, panelWidth, panelHeight);

            // 先铺一层不透明深色底，白字在任何场景亮度下都能看清。
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Box(panel, GUIContent.none);

            float textX = panel.x + PaddingX * scale;
            float textY = panel.y + PaddingY * scale;
            Rect textRect = new Rect(textX, textY, panelWidth - PaddingX * 2f * scale, textHeight);
            GUI.Label(textRect, _content, _style);

            DrawGraph(
                new Rect(textX, textY + textHeight + lineHeight * 0.2f, panelWidth - PaddingX * 2f * scale, graphHeight),
                scale);
        }

        /// <summary>
        /// 画柱状趋势图，最右侧是最新样本，柱高按 <see cref="_graphMaxMilliseconds"/> 归一化，
        /// 柱色取该样本的总体压力。只在 Repaint 调用，不分配。
        /// </summary>
        /// <param name="area">趋势图区域。</param>
        /// <param name="scale">整体缩放系数。</param>
        private void DrawGraph(Rect area, float scale)
        {
            float budgetLine = area.yMax - area.height * (16.7f / _graphMaxMilliseconds);
            if (budgetLine > area.yMin && budgetLine < area.yMax)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.25f);
                GUI.DrawTexture(new Rect(area.x, budgetLine, area.width, 1f), Texture2D.whiteTexture);
            }

            int count = _graphCount;
            if (count > 0)
            {
                float stride = 3f * scale;
                int maxBars = (int)(area.width / stride);
                int bars = count < maxBars ? count : maxBars;

                for (int i = 0; i < bars; i++)
                {
                    PerformanceSample sample = _samples[i];
                    float ratio = sample.FrameMilliseconds / _graphMaxMilliseconds;
                    ratio = ratio < 0f ? 0f : (ratio > 1f ? 1f : ratio);

                    float height = area.height * ratio;
                    if (height < 1f)
                    {
                        height = 1f;
                    }

                    int colorIndex = (int)sample.OverallPressure;
                    if (colorIndex < 0 || colorIndex >= PressureColors.Length)
                    {
                        colorIndex = 0;
                    }

                    GUI.color = PressureColors[colorIndex];
                    GUI.DrawTexture(
                        new Rect(area.xMax - (i + 1) * stride + 1f, area.yMax - height, stride - 1f, height),
                        Texture2D.whiteTexture);
                }
            }

            GUI.color = Color.white;
        }

        /// <summary>
        /// 重建面板文本和趋势样本。按刷新间隔调用一次，属于 4 Hz 的冷路径：
        /// 数字用复用缓冲逐位追加，只有最后 <c>ToString</c> 产生一份小字符串。
        /// </summary>
        private void Rebuild()
        {
            EnsureBuffers();

            PerformanceMonitor monitor = EnsureMonitor();
            StringBuilder builder = _builder;
            builder.Clear();

            if (monitor == null)
            {
                builder.Append("<b>GF 性能</b>   监控器未安装\n");
                builder.Append("等 UnityRuntimeBootstrap 安装后再读数据");
                _graphCount = 0;
                _content.text = builder.ToString();
                return;
            }

            PerformanceSample current = monitor.Current;

            builder.Append("<b>GF 性能</b>   ");
            builder.Append(_toggleKeyName);
            builder.Append(" 隐藏   F2 字号\n");

            builder.Append("FPS ");
            AppendFixed(builder, _smoothedFrameMilliseconds > 0f ? 1000f / _smoothedFrameMilliseconds : 0f, 1);
            builder.Append("   帧 ");
            AppendFixed(builder, _smoothedFrameMilliseconds, 2);
            builder.Append(" ms   窗口 ");
            AppendInt(builder, current.FrameCount);
            builder.Append(" 帧\n");

            builder.Append("总体 ");
            AppendPressure(builder, monitor.OverallPressure);
            builder.Append("   预算 x");
            AppendFixed(builder, monitor.GetBudgetFactor(), 2);
            builder.Append('\n');

            builder.Append("CPU ");
            AppendPressure(builder, monitor.CpuPressure);
            if (current.HasCpu)
            {
                builder.Append(' ');
                AppendFixed(builder, current.CpuUsage * 100f, 1);
                builder.Append("%   ");
                AppendFixed(builder, current.CpuFrameMilliseconds, 2);
                builder.Append(" ms");
            }
            else
            {
                builder.Append("   无数据");
            }

            builder.Append('\n');

            builder.Append("GPU ");
            AppendPressure(builder, monitor.GpuPressure);
            if (current.HasGpu)
            {
                builder.Append(' ');
                AppendFixed(builder, current.GpuUsage * 100f, 1);
                builder.Append("%   ");
                AppendFixed(builder, current.GpuFrameMilliseconds, 2);
                builder.Append(" ms");
            }
            else
            {
                builder.Append("   无数据（平台不提供）");
            }

            builder.Append('\n');

            builder.Append("内存 ");
            AppendPressure(builder, monitor.MemoryPressure);
            long budgetBytes = monitor.Options.MemoryBudgetBytes;
            if (budgetBytes > 0L)
            {
                builder.Append(' ');
                AppendFixed(builder, current.Memory.UsageBytes / 1048576f, 1);
                builder.Append('/');
                AppendFixed(builder, budgetBytes / 1048576f, 1);
                builder.Append(" MB");
            }

            builder.Append("   托管 ");
            AppendFixed(builder, current.Memory.ManagedHeapBytes / 1048576f, 1);
            builder.Append(" MB\n");

            if (monitor.TryGetStats(_statsWindowSeconds, out PerformanceStats stats))
            {
                builder.Append("P50 ");
                AppendFixed(builder, stats.P50FrameMilliseconds, 2);
                builder.Append("   P95 ");
                AppendFixed(builder, stats.P95FrameMilliseconds, 2);
                builder.Append("   P99 ");
                AppendFixed(builder, stats.P99FrameMilliseconds, 2);
                builder.Append(" ms   样本 ");
                AppendInt(builder, stats.SampleCount);
            }
            else
            {
                builder.Append("统计   等第一个采样点（间隔 ");
                AppendFixed(builder, monitor.Options.SampleIntervalSeconds, 2);
                builder.Append(" 秒）");
            }

            builder.Append('\n');

            builder.Append("总分配 ");
            AppendFixed(builder, current.Memory.TotalAllocatedBytes / 1048576f, 1);
            builder.Append(" MB");
            if (current.Memory.TotalReservedBytes > 0L)
            {
                builder.Append("   预留 ");
                AppendFixed(builder, current.Memory.TotalReservedBytes / 1048576f, 1);
                builder.Append(" MB");
            }

            _content.text = builder.ToString();

            _graphCount = monitor.CopyRecentSamples(_samples);
            float maxMilliseconds = 16.7f;
            for (int i = 0; i < _graphCount; i++)
            {
                float frameMilliseconds = _samples[i].FrameMilliseconds;
                if (frameMilliseconds > maxMilliseconds)
                {
                    maxMilliseconds = frameMilliseconds;
                }
            }

            _graphMaxMilliseconds = maxMilliseconds;
        }

        /// <summary>
        /// 取监控器：优先用 <see cref="Configure"/> 传入的实例，没有就退回
        /// <see cref="UnityRuntimeBootstrap.DebugMonitor"/> 当前的实例。只读字段，不分配。
        /// </summary>
        /// <returns>可用的监控器；都没有时返回 null。</returns>
        private PerformanceMonitor EnsureMonitor()
        {
            if (_monitor == null)
            {
                _monitor = UnityRuntimeBootstrap.DebugMonitor;
            }

            return _monitor;
        }

        /// <summary>
        /// 确保文本缓冲、样式内容和样本数组存在。只在这里分配一次，属于启动期长生命；
        /// 不访问 <c>GUI.skin</c>，可以在 <c>Update</c> 里调用。
        /// </summary>
        private void EnsureBuffers()
        {
            if (_builder != null)
            {
                return;
            }

            _builder = new StringBuilder(1024);
            _content = new GUIContent();

            int capacity = 32;
            PerformanceMonitor monitor = EnsureMonitor();
            if (monitor != null)
            {
                capacity = monitor.Options.HistoryCapacity;
            }

            if (capacity > MaxGraphSamples)
            {
                capacity = MaxGraphSamples;
            }

            if (capacity < 2)
            {
                capacity = 2;
            }

            _samples = new PerformanceSample[capacity];
        }

        /// <summary>
        /// 从当前皮肤复制标签样式。只能在 <c>OnGUI</c> 里调用一次，属于启动期长生命分配。
        /// </summary>
        private void EnsureStyle()
        {
            if (_style != null)
            {
                return;
            }

            _style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(8, Mathf.RoundToInt(BaseFontSize * _scale)),
                richText = true,
                alignment = TextAnchor.UpperLeft,
                wordWrap = false,
            };
            _style.padding = new RectOffset(0, 0, 0, 0);
            _style.margin = new RectOffset(0, 0, 0, 0);

            // 底色已经压暗，文字统一用白色，压力词再用富文本标签上色。
            _style.normal.textColor = Color.white;
        }

        /// <summary>
        /// 追加压力等级：先写富文本颜色标签，再写名字，最后闭合标签。刷新时调用，不分配。
        /// </summary>
        /// <param name="builder">目标缓冲。</param>
        /// <param name="pressure">要写入的压力等级；越界按未知处理。</param>
        private static void AppendPressure(StringBuilder builder, PerformancePressure pressure)
        {
            int index = (int)pressure;
            if (index < 0 || index >= PressureNames.Length)
            {
                index = 0;
            }

            builder.Append("<color=");
            builder.Append(PressureColorTags[index]);
            builder.Append('>');
            builder.Append(PressureNames[index]);
            builder.Append("</color>");
        }

        /// <summary>
        /// 追加一个非负整数，逐位写进复用缓冲后一次追加，不调用 <c>ToString</c>。
        /// </summary>
        /// <param name="builder">目标缓冲。</param>
        /// <param name="value">要写入的值；负数按 0 处理。</param>
        private void AppendInt(StringBuilder builder, long value)
        {
            if (value < 0L)
            {
                value = 0L;
            }

            int index = _digits.Length;
            do
            {
                _digits[--index] = (char)('0' + (int)(value % 10L));
                value /= 10L;
            }
            while (value > 0L);

            builder.Append(_digits, index, _digits.Length - index);
        }

        /// <summary>
        /// 追加固定小数位的浮点数，四舍五入后逐位写入，不调用 <c>ToString</c> 或 <c>string.Format</c>。
        /// NaN 和无穷大写成 <c>n/a</c>。
        /// </summary>
        /// <param name="builder">目标缓冲。</param>
        /// <param name="value">要写入的值。</param>
        /// <param name="decimals">小数位数，0 到 2。</param>
        private void AppendFixed(StringBuilder builder, float value, int decimals)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                builder.Append("n/a");
                return;
            }

            if (decimals < 0)
            {
                decimals = 0;
            }
            else if (decimals > 2)
            {
                decimals = 2;
            }

            bool negative = value < 0f;
            if (negative)
            {
                value = -value;
            }

            long scale = decimals == 2 ? 100L : (decimals == 1 ? 10L : 1L);
            long scaled = (long)(value * scale + 0.5f);

            if (negative && scaled > 0L)
            {
                builder.Append('-');
            }

            AppendInt(builder, scaled / scale);

            if (decimals > 0)
            {
                builder.Append('.');
                long fraction = scaled % scale;
                int digits = decimals;
                long divisor = scale / 10L;
                while (digits > 0)
                {
                    builder.Append((char)('0' + (int)(fraction / divisor % 10L)));
                    divisor /= 10L;
                    digits--;
                }
            }
        }
    }
}
#endif
