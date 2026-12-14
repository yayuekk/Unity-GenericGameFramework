using System;

namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// Unity 音频模块的配置，位于 Unity 层。由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，
    /// <see cref="AudioModule"/> 构造时复制其中的值，之后修改本对象不影响已经创建的模块。
    /// <para>
    /// 职责：描述每个声道的声源数量、总音量、背景音乐分组容量和遮挡配置。具体曲目由资源键决定，
    /// 不在配置里。
    /// </para>
    /// <para>
    /// 寿命与分配：一个引用对象，启动期分配一次，属于启动期长生命；遮挡配置对象由构造方保留，
    /// 本类型只读取它的值，不复制引用以外的状态。
    /// </para>
    /// <para>线程：构造完成后只读；只在 Unity 主线程使用。</para>
    /// </summary>
    public sealed class AudioOptions
    {
        /// <summary>默认配置：每个声道 8 个声源，总音量 1，背景音乐分组容量 8，遮挡使用默认配置。</summary>
        public static readonly AudioOptions Default = new AudioOptions();

        /// <summary>
        /// 创建音频模块配置。参数在构造期校验，非法值直接抛异常。
        /// </summary>
        /// <param name="sourcesPerChannel">每个声道的声源数量，必须大于 0；默认 8。</param>
        /// <param name="masterVolume">总音量，必须在 0 到 1 之间；默认 1。</param>
        /// <param name="musicGroupCapacity">背景音乐分组容量，必须大于 0；默认 8。</param>
        /// <param name="occlusion">障碍物遮挡配置，可为 null；null 时使用 <see cref="AudioOcclusionOptions.Default"/>。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="sourcesPerChannel"/> 小于 1，<paramref name="musicGroupCapacity"/> 小于 1，
        /// 或 <paramref name="masterVolume"/> 不在 0 到 1 之间。
        /// </exception>
        public AudioOptions(
            int sourcesPerChannel = 8,
            float masterVolume = 1f,
            int musicGroupCapacity = 8,
            AudioOcclusionOptions occlusion = null)
        {
            if (sourcesPerChannel < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(sourcesPerChannel), "每个声道至少要有一个声源。");
            }

            if (musicGroupCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(musicGroupCapacity), "背景音乐分组容量至少为 1。");
            }

            if (!(masterVolume >= 0f && masterVolume <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(masterVolume), "总音量必须在 0 到 1 之间。");
            }

            SourcesPerChannel = sourcesPerChannel;
            MasterVolume = masterVolume;
            MusicGroupCapacity = musicGroupCapacity;
            Occlusion = occlusion ?? AudioOcclusionOptions.Default;
        }

        /// <summary>每个声道创建的声源数量。构造模块时一次创建，之后不扩容。</summary>
        public int SourcesPerChannel { get; }

        /// <summary>启动时的总音量，0 到 1。运行期用 <see cref="IAudioService.MasterVolume"/> 调整。</summary>
        public float MasterVolume { get; }

        /// <summary>背景音乐分组容量。达到上限后 <see cref="IAudioService.CreateMusicGroup"/> 返回无效分组。</summary>
        public int MusicGroupCapacity { get; }

        /// <summary>3D 音效的障碍物遮挡配置。构造模块时复制，之后不再读取本对象。</summary>
        public AudioOcclusionOptions Occlusion { get; }
    }
}
