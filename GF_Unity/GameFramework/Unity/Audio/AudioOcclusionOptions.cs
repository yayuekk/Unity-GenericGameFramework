using System;
using UnityEngine;

namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// 3D 音效的障碍物遮挡配置，位于 Unity 层。由 <see cref="AudioOptions"/> 在启动期持有一份，
    /// 音频模块构造时复制，之后只读；运行期要改遮挡参数就重新创建模块。
    /// <para>
    /// 职责：描述遮挡检测的层掩码、检测间隔、被挡住时的音量系数、低通截止频率和平滑速度。
    /// 检测方式是从监听者到声源做一次不分配的 <c>Physics.Linecast</c>，命中掩码内的碰撞体就视为被遮挡。
    /// </para>
    /// <para>
    /// 寿命与分配：一个引用对象，启动期分配一次，属于启动期长生命；检测本身零分配。
    /// </para>
    /// <para>线程：构造完成后只读，只在 Unity 主线程使用。</para>
    /// </summary>
    public sealed class AudioOcclusionOptions
    {
        /// <summary>默认遮挡配置：开启，检测所有层，0.2 秒检测一次，被挡住时音量乘 0.45，低通 900 Hz，平滑 8。</summary>
        public static readonly AudioOcclusionOptions Default = new AudioOcclusionOptions();

        /// <summary>
        /// 创建遮挡配置。参数非法直接抛异常，不做静默截断。
        /// </summary>
        /// <param name="enabled">是否开启遮挡检测；关闭后所有 3D 声源都不再射线检测。</param>
        /// <param name="layerMask">参与遮挡检测的层掩码，默认全部层。建议只包含障碍物层，避免射线打到玩家或触发器。</param>
        /// <param name="checkIntervalSeconds">每个 3D 声源的检测间隔，必须大于 0，默认 0.2 秒。</param>
        /// <param name="volumeFactor">被遮挡时的音量系数，0 到 1，默认 0.45；做成平滑过渡而不是瞬间切换。</param>
        /// <param name="lowPassCutoff">被遮挡时低通滤波的截止频率，10 到 22000 Hz，默认 900。</param>
        /// <param name="smoothSpeed">音量系数向目标值靠拢的速度，必须大于 0，默认 8。</param>
        /// <param name="maxDistance">超过这个距离不再做遮挡检测，必须大于 0，默认 60 米。</param>
        /// <exception cref="ArgumentOutOfRangeException">任意参数超出上面的范围。</exception>
        public AudioOcclusionOptions(
            bool enabled = true,
            int layerMask = ~0,
            float checkIntervalSeconds = 0.2f,
            float volumeFactor = 0.45f,
            float lowPassCutoff = 900f,
            float smoothSpeed = 8f,
            float maxDistance = 60f)
        {
            if (!(checkIntervalSeconds > 0f) || float.IsInfinity(checkIntervalSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(checkIntervalSeconds), "遮挡检测间隔必须是大于 0 的有限值。");
            }

            if (!(volumeFactor >= 0f && volumeFactor <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(volumeFactor), "遮挡音量系数必须在 0 到 1 之间。");
            }

            if (!(lowPassCutoff >= 10f && lowPassCutoff <= 22000f))
            {
                throw new ArgumentOutOfRangeException(nameof(lowPassCutoff), "低通截止频率必须在 10 到 22000 之间。");
            }

            if (!(smoothSpeed > 0f) || float.IsInfinity(smoothSpeed))
            {
                throw new ArgumentOutOfRangeException(nameof(smoothSpeed), "遮挡平滑速度必须是大于 0 的有限值。");
            }

            if (!(maxDistance > 0f) || float.IsInfinity(maxDistance))
            {
                throw new ArgumentOutOfRangeException(nameof(maxDistance), "遮挡检测最大距离必须是大于 0 的有限值。");
            }

            Enabled = enabled;
            Mask = layerMask;
            CheckIntervalSeconds = checkIntervalSeconds;
            VolumeFactor = volumeFactor;
            LowPassCutoff = lowPassCutoff;
            SmoothSpeed = smoothSpeed;
            MaxDistance = maxDistance;
        }

        /// <summary>是否开启遮挡检测。</summary>
        public bool Enabled { get; }

        /// <summary>参与遮挡检测的层掩码。射线只命中这些层的碰撞体。</summary>
        public LayerMask Mask { get; }

        /// <summary>每个 3D 声源执行一次遮挡检测的间隔，单位秒。</summary>
        public float CheckIntervalSeconds { get; }

        /// <summary>被遮挡时叠加到音量上的系数，0 到 1。</summary>
        public float VolumeFactor { get; }

        /// <summary>被遮挡时低通滤波的截止频率，单位 Hz。</summary>
        public float LowPassCutoff { get; }

        /// <summary>遮挡音量系数向目标值平滑的速度，越大切换越快。</summary>
        public float SmoothSpeed { get; }

        /// <summary>超过这个距离不再执行遮挡检测，单位米。</summary>
        public float MaxDistance { get; }
    }
}
