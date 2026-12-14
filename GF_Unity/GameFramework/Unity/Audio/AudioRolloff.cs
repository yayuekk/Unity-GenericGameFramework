namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// Unity 音频的距离衰减模式，位于 Unity 层。只描述 3D 声源从最小距离到最大距离之间如何衰减，
    /// 不携带音量，也不代表某一次播放。
    /// <para>
    /// 职责：给 <see cref="AudioSpatialSettings"/> 和 <see cref="IAudioService.PlayAt"/> 提供一个
    /// 不依赖 <c>UnityEngine.AudioRolloffMode</c> 的稳定枚举，Lua 侧按整数传值。
    /// </para>
    /// <para>线程：纯数据，主线程读取。</para>
    /// </summary>
    public enum AudioRolloff
    {
        /// <summary>对数衰减，Unity 的默认模式。近处变化快，远处趋于平缓。</summary>
        Logarithmic = 0,

        /// <summary>线性衰减，从最小距离到最大距离按直线下降到零。</summary>
        Linear = 1,
    }
}
