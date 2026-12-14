using System;

namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// 一次 3D 播放的空间参数，位于 Unity 层。由调用方在播放时传入，音频模块复制其中的值，
    /// 不长期持有本对象；播放中可以再用 <see cref="IAudioService.SetPosition"/> 等接口调整。
    /// <para>
    /// 职责：描述最小距离、最大距离、距离衰减模式和是否参与遮挡检测。音量和淡入不在本类型里，
    /// 由 <see cref="IAudioService.PlayAt"/> 的独立参数给出。
    /// </para>
    /// <para>
    /// 寿命与分配：值类型，栈上传递，不装箱；构造时校验一次，之后只读。
    /// </para>
    /// <para>线程：只在 Unity 主线程读取。</para>
    /// </summary>
    public readonly struct AudioSpatialSettings
    {
        /// <summary>默认空间参数：最小距离 1，最大距离 30，对数衰减，参与遮挡检测。</summary>
        public static AudioSpatialSettings Default
        {
            get { return new AudioSpatialSettings(1f, 30f, AudioRolloff.Logarithmic, true); }
        }

        /// <summary>
        /// 创建一次 3D 播放的空间参数。参数非法直接抛异常，不做静默截断。
        /// </summary>
        /// <param name="minDistance">最小距离，单位米，必须大于 0；在这个距离内保持最大音量。</param>
        /// <param name="maxDistance">最大距离，单位米，必须大于 <paramref name="minDistance"/>；超出后听不到。</param>
        /// <param name="rolloff">距离衰减模式，默认对数衰减。</param>
        /// <param name="occlusionEnabled">是否参与障碍物遮挡检测；全局遮挡关闭时仍然不检测。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="minDistance"/> 不是有限正数，或 <paramref name="maxDistance"/> 不大于
        /// <paramref name="minDistance"/>。
        /// </exception>
        public AudioSpatialSettings(
            float minDistance,
            float maxDistance,
            AudioRolloff rolloff = AudioRolloff.Logarithmic,
            bool occlusionEnabled = true)
        {
            if (!(minDistance > 0f) || float.IsInfinity(minDistance))
            {
                throw new ArgumentOutOfRangeException(nameof(minDistance), "最小距离必须是大于 0 的有限值。");
            }

            if (!(maxDistance > minDistance) || float.IsInfinity(maxDistance))
            {
                throw new ArgumentOutOfRangeException(nameof(maxDistance), "最大距离必须大于最小距离且为有限值。");
            }

            MinDistance = minDistance;
            MaxDistance = maxDistance;
            Rolloff = rolloff;
            OcclusionEnabled = occlusionEnabled;
        }

        /// <summary>最小距离，单位米。小于等于这个距离时保持最大音量。</summary>
        public float MinDistance { get; }

        /// <summary>最大距离，单位米。大于等于这个距离时音量为零。</summary>
        public float MaxDistance { get; }

        /// <summary>距离衰减模式。</summary>
        public AudioRolloff Rolloff { get; }

        /// <summary>是否参与障碍物遮挡检测。全局遮挡关闭时这个值不生效。</summary>
        public bool OcclusionEnabled { get; }
    }
}
