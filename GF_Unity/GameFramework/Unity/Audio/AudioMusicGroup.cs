namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// 一个背景音乐分组，位于 Unity 层。每个分组有自己的音量和一个独立播放通道，分组之间可以同时播放，
    /// 互不抢占；例如「探索」「战斗」「环境」各放各的 BGM。
    /// <para>
    /// 职责：只保存分组下标和代次号，不持有 <c>AudioSource</c> 和音频资源。分组被销毁后，
    /// 新分组复用同一个下标时代次号变化，旧凭证自动失效。
    /// </para>
    /// <para>
    /// 寿命与分配：值类型，栈上传递，不装箱；创建、比较和判断有效性都不分配。
    /// </para>
    /// <para>线程：只由 Unity 主线程创建和读取。</para>
    /// </summary>
    public readonly struct AudioMusicGroup
    {
        /// <summary>无效分组，表示创建失败或分组已经销毁。</summary>
        public static AudioMusicGroup Invalid
        {
            get { return default; }
        }

        /// <summary>分组在模块内部表中的下标。</summary>
        internal readonly int GroupIndex;

        /// <summary>分组代次。分组每被重新创建一次就自增，旧凭证据此失效。</summary>
        internal readonly int Generation;

        /// <summary>创建一次分组凭证。只由音频模块在占用分组槽位后调用。</summary>
        /// <param name="groupIndex">分组下标，必须大于等于 0。</param>
        /// <param name="generation">分组代次，必须大于 0。</param>
        internal AudioMusicGroup(int groupIndex, int generation)
        {
            GroupIndex = groupIndex;
            Generation = generation;
        }

        /// <summary>分组是否有效，并且还没有被销毁。分组销毁后返回 false。</summary>
        public bool IsValid
        {
            get { return GroupIndex >= 0 && Generation > 0; }
        }
    }
}
