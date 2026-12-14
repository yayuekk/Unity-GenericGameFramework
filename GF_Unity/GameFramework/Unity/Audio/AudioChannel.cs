namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// Unity 音频声道，位于 Unity 层。业务只按声道给音量和播放请求，不直接操作 <c>AudioSource</c>；
    /// 每个声道有各自独立的一套声源槽位和音量，互不抢占。
    /// <para>
    /// 职责：只做分类。具体音量、声源数量和播放策略由 <see cref="AudioModule"/> 和
    /// <see cref="AudioOptions"/> 决定。
    /// </para>
    /// <para>线程：枚举是纯数据，主线程读取。</para>
    /// </summary>
    public enum AudioChannel
    {
        /// <summary>背景音乐。默认只有一个声源，循环播放由调用方指定。</summary>
        Music = 0,

        /// <summary>技能、打击和场景音效。同时播放的数量最多。</summary>
        Effect = 1,

        /// <summary>语音和旁白。和音效分开，方便单独压低。</summary>
        Voice = 2,

        /// <summary>界面点击、弹窗等 UI 音效。通常不受暂停影响，由业务决定。</summary>
        UI = 3,
    }
}
