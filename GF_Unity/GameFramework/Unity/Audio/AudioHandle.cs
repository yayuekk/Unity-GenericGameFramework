namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// 一次播放的凭证，位于 Unity 层。由 <see cref="IAudioService.Play"/>、<see cref="IAudioService.PlayAt"/>、
    /// <see cref="IAudioService.PlayFollow"/> 和 <see cref="IAudioService.PlayMusic"/> 返回，之后用来暂停、恢复、
    /// 停止、淡入淡出和改位置。
    /// <para>
    /// 职责：只保存声源槽位号和代次号，不持有 <c>AudioSource</c> 和音频资源。槽位被回收后重新用于
    /// 另一次播放时，代次号变化，旧凭证自动失效，不会误操作新的播放。
    /// </para>
    /// <para>
    /// 寿命与分配：值类型，栈上传递，不装箱；创建、比较和判断有效性都不分配。
    /// </para>
    /// <para>线程：只由 Unity 主线程创建和读取。</para>
    /// </summary>
    public readonly struct AudioHandle
    {
        /// <summary>无效凭证，表示播放没有开始或已经结束。</summary>
        public static AudioHandle Invalid
        {
            get { return default; }
        }

        /// <summary>声源槽位在模块内部表中的下标。</summary>
        internal readonly int SlotIndex;

        /// <summary>槽位代次。槽位每开始一次新播放就自增，旧凭证据此失效。</summary>
        internal readonly int Generation;

        /// <summary>创建一次播放凭证。只由音频模块在占用槽位后调用。</summary>
        /// <param name="slotIndex">槽位下标，必须大于等于 0。</param>
        /// <param name="generation">槽位代次，必须大于 0。</param>
        internal AudioHandle(int slotIndex, int generation)
        {
            SlotIndex = slotIndex;
            Generation = generation;
        }

        /// <summary>凭证是否指向一次还没有结束的播放。槽位被回收后返回 false。</summary>
        public bool IsValid
        {
            get { return SlotIndex >= 0 && Generation > 0; }
        }
    }
}
