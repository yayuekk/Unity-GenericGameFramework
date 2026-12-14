using System;
using System.Collections.Generic;
using GameFramework.Logging;
using GameFramework.Unity.Resource;
using UnityEngine;

namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// Unity 音频模块，位于 Unity 层。按资源键加载音频，在固定数量的声源槽位或背景音乐分组上播放，
    /// 维护总音量、声道音量、分组音量、淡入淡出、2D / 3D 空间化和障碍物遮挡。
    /// 由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，业务和 Lua 只通过静态类 <see cref="AudioService"/> 访问。
    /// <para>
    /// 职责：声源槽位分配、播放、暂停、恢复、停止、音量、淡入淡出、位置跟随和遮挡检测；音频资源的加载和
    /// 引用计数交给 <see cref="IResourceService"/>，播放自然结束、被抢占或停止时归还引用。
    /// </para>
    /// <para>
    /// 结构：声道音效槽位是扁平数组，每个声道一段连续下标，槽位用完后按轮转抢占；背景音乐分组每个有
    /// 两条声源，新曲目淡入时旧曲目淡出，实现交叉淡化。所有播放共用一套槽位状态，<see cref="AudioHandle"/>
    /// 用槽位下标加代次号标识，槽位复用后旧凭证自动失效。
    /// </para>
    /// <para>
    /// 自动化行为：同一音频已经加载时同拍播放；播放结束由 <see cref="Tick"/> 检测并归还资源引用；
    /// 3D 声源每拍同步跟随目标、推进淡入淡出并检测遮挡；没有业务手动停止的一次性音效会自动回收。
    /// </para>
    /// <para>
    /// 寿命与分配：根节点、声道声源、低通滤波器和槽位对象在构造时一次分配，属于启动期长生命；背景音乐
    /// 分组的声源在第一次创建分组时分配，属于冷路径；<see cref="Play"/>、<see cref="PlayAt"/>、
    /// <see cref="PlayMusic"/> 和分组创建属于冷路径，允许分配；<see cref="Tick"/>、音量调整、暂停、停止、
    /// 位置更新和遮挡检测不分配。
    /// </para>
    /// <para>线程：只在 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public sealed class AudioModule : IAudioService
    {
        /// <summary>声道的固定数量，与 <see cref="AudioChannel"/> 的取值一一对应。数组按它一次分配。</summary>
        private const int ChannelCount = 4;

        /// <summary>每个背景音乐分组持有的声源数量。两条声源用于新旧曲目交叉淡化。</summary>
        private const int MusicVoicesPerGroup = 2;

        /// <summary>资源服务，音频按资源键异步加载。由组合根注入，不归本模块释放。</summary>
        private readonly IResourceService _resources;

        /// <summary>音频根节点，所有声源和根节点一起常驻。模块关闭时销毁。</summary>
        private readonly GameObject _root;

        /// <summary>背景音乐分组的声源父节点，挂在音频根节点下。</summary>
        private readonly GameObject _musicRoot;

        /// <summary>遮挡配置，构造时复制，之后只读。</summary>
        private readonly AudioOcclusionOptions _occlusion;

        /// <summary>全部播放槽位：前面是声道音效槽位，后面是背景音乐分组的声源槽位。</summary>
        private readonly PlaybackSlot[] _slots;

        /// <summary>每个声道的声源数量。由配置决定，构造后不变。</summary>
        private readonly int _sourcesPerChannel;

        /// <summary>声道音效槽位总数，等于声道数乘每声道声源数。背景音乐槽位从这个下标之后开始。</summary>
        private readonly int _channelSlotCount;

        /// <summary>背景音乐分组状态表，按分组容量一次分配。空位为 null。</summary>
        private readonly MusicGroupState[] _musicGroups;

        /// <summary>分组名到分组下标的查找表。只在创建、销毁和按名查找时使用，不在每拍路径上。</summary>
        private readonly Dictionary<string, int> _musicGroupIndices;

        /// <summary>每个声道下一次抢占的槽位编号，轮转使用。</summary>
        private readonly int[] _nextIndex;

        /// <summary>每个声道的音量，0 到 1。构造时全部为 1，运行期调整。</summary>
        private readonly float[] _channelVolumes;

        /// <summary>当前有效的背景音乐分组数量。创建时增加，销毁时减少。</summary>
        private int _musicGroupCount;

        /// <summary>总音量，0 到 1。修改后立即作用到所有正在播放的声源。</summary>
        private float _masterVolume;

        /// <summary>模块是否已经关闭。关闭后播放只写 Warning。</summary>
        private bool _isShutdown;

        /// <summary>遮挡检测使用的监听者。构造时自动查找，找不到时每拍重试。</summary>
        private Transform _listener;

        /// <summary>下次自动查找监听者的剩余秒数。只有监听者为 null 时使用。</summary>
        private float _listenerSearchCooldown;

        /// <summary>是否已经因为找不到监听者写过一次 Warning，避免每拍刷屏。</summary>
        private bool _listenerWarningIssued;

        /// <summary>
        /// 创建音频模块，并按配置一次创建全部声道声源。构造属于启动期分配。
        /// </summary>
        /// <param name="resources">资源服务，不得为 null。调用方保留所有权，本模块不释放它。</param>
        /// <param name="options">音频配置，可为 null；null 时使用 <see cref="AudioOptions.Default"/>。</param>
        /// <exception cref="ArgumentNullException"><paramref name="resources"/> 为 null。</exception>
        public AudioModule(IResourceService resources, AudioOptions options = null)
        {
            if (resources == null)
            {
                throw new ArgumentNullException(nameof(resources));
            }

            AudioOptions settings = options ?? AudioOptions.Default;
            _resources = resources;
            _occlusion = settings.Occlusion ?? AudioOcclusionOptions.Default;
            _masterVolume = settings.MasterVolume;
            _sourcesPerChannel = settings.SourcesPerChannel;
            _channelSlotCount = ChannelCount * _sourcesPerChannel;

            int slotCount = _channelSlotCount + settings.MusicGroupCapacity * MusicVoicesPerGroup;
            _slots = new PlaybackSlot[slotCount];
            for (int i = 0; i < slotCount; i++)
            {
                _slots[i] = new PlaybackSlot();
            }

            _musicGroups = new MusicGroupState[settings.MusicGroupCapacity];
            _musicGroupIndices = new Dictionary<string, int>(settings.MusicGroupCapacity, StringComparer.Ordinal);
            _nextIndex = new int[ChannelCount];
            _channelVolumes = new float[ChannelCount];
            for (int i = 0; i < ChannelCount; i++)
            {
                _channelVolumes[i] = 1f;
            }

            _root = new GameObject("[GameFramework.Audio]");
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            for (int channel = 0; channel < ChannelCount; channel++)
            {
                for (int slot = 0; slot < _sourcesPerChannel; slot++)
                {
                    CreateChannelSource(channel, slot);
                }
            }

            _musicRoot = new GameObject("[GameFramework.Audio.Music]");
            _musicRoot.transform.SetParent(_root.transform, false);

            _listener = FindListenerTransform();
            _listenerSearchCooldown = 1f;
        }

        /// <summary>总音量，0 到 1。修改后立即作用到所有正在播放的声源，越界值被截断。</summary>
        public float MasterVolume
        {
            get { return _masterVolume; }
            set
            {
                _masterVolume = Clamp01(value);
                ApplyAllVolumes();
            }
        }

        /// <summary>当前正在播放的声源数量。诊断用，遍历计数，不包含已暂停的声源。</summary>
        public int PlayingCount
        {
            get
            {
                int count = 0;
                PlaybackSlot[] slots = _slots;
                for (int i = 0; i < slots.Length; i++)
                {
                    PlaybackSlot slot = slots[i];
                    if (slot.InUse && slot.Started && !slot.Paused && slot.Source != null && slot.Source.isPlaying)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>当前有效的背景音乐分组数量。诊断用，遍历计数。</summary>
        public int MusicGroupCount
        {
            get { return _musicGroupCount; }
        }

        /// <summary>读取某个声道的音量，0 到 1。热路径，不分配。</summary>
        /// <param name="channel">声道，越界时返回 0。</param>
        /// <returns>声道音量。</returns>
        public float GetChannelVolume(AudioChannel channel)
        {
            int index = (int)channel;
            return index < 0 || index >= ChannelCount ? 0f : _channelVolumes[index];
        }

        /// <summary>设置某个声道的音量，0 到 1，越界值被截断，立即作用到正在播放的声源。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        /// <param name="volume">音量，0 到 1。</param>
        public void SetChannelVolume(AudioChannel channel, float volume)
        {
            int index = (int)channel;
            if (index < 0 || index >= ChannelCount)
            {
                return;
            }

            _channelVolumes[index] = Clamp01(volume);
            ApplyAllVolumes();
        }

        /// <summary>
        /// 创建或读取一个背景音乐分组。同名分组已存在时直接返回现有凭证；容量满时返回无效分组。
        /// 属于冷路径。
        /// </summary>
        /// <param name="name">分组名，不得为 null 或空字符串。</param>
        /// <param name="volume">分组音量，0 到 1，越界值被截断；已存在时忽略。</param>
        /// <returns>分组凭证；创建失败时返回无效凭证。</returns>
        public AudioMusicGroup CreateMusicGroup(string name, float volume = 1f)
        {
            if (_isShutdown)
            {
                Log.Warning("创建背景音乐分组 {0} 失败：音频模块已关闭", name);
                return AudioMusicGroup.Invalid;
            }

            if (string.IsNullOrEmpty(name))
            {
                Log.Warning("创建背景音乐分组失败：分组名为空");
                return AudioMusicGroup.Invalid;
            }

            if (_musicGroupIndices.TryGetValue(name, out int existing))
            {
                MusicGroupState existingState = _musicGroups[existing];
                if (existingState != null && existingState.Active)
                {
                    return new AudioMusicGroup(existing, existingState.Generation);
                }

                _musicGroupIndices.Remove(name);
            }

            int index = FindFreeMusicGroupIndex();
            if (index < 0)
            {
                Log.Warning("创建背景音乐分组 {0} 失败：分组容量已满", name);
                return AudioMusicGroup.Invalid;
            }

            MusicGroupState state = _musicGroups[index];
            if (state == null)
            {
                state = new MusicGroupState();
                _musicGroups[index] = state;
            }

            state.Name = name;
            state.Generation++;
            if (state.Generation <= 0)
            {
                state.Generation = 1;
            }

            state.Active = true;
            state.Volume = Clamp01(volume);
            state.ActiveSlot = -1;
            _musicGroupIndices[name] = index;
            EnsureMusicSource(index, 0);
            EnsureMusicSource(index, 1);
            _musicGroupCount++;
            return new AudioMusicGroup(index, state.Generation);
        }

        /// <summary>
        /// 销毁背景音乐分组，停止它的全部声源并归还资源引用。分组名立即移除，凭证立即失效。
        /// </summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <returns>分组存在并被销毁时返回 true。</returns>
        public bool DestroyMusicGroup(AudioMusicGroup group, float fadeOutSeconds = 0f)
        {
            if (!TryGetGroupIndex(group, out int index))
            {
                return false;
            }

            MusicGroupState state = _musicGroups[index];
            string name = state.Name;
            StopGroupVoices(index, fadeOutSeconds);
            state.Active = false;
            state.Generation++;
            if (state.Generation <= 0)
            {
                state.Generation = 1;
            }

            state.Name = null;
            state.ActiveSlot = -1;
            if (!string.IsNullOrEmpty(name))
            {
                _musicGroupIndices.Remove(name);
            }

            if (_musicGroupCount > 0)
            {
                _musicGroupCount--;
            }

            return true;
        }

        /// <summary>按名字查找背景音乐分组。属于冷路径。</summary>
        /// <param name="name">分组名，可为 null。</param>
        /// <param name="group">找到时写入分组凭证，否则写入无效凭证。</param>
        /// <returns>分组成立时返回 true。</returns>
        public bool TryGetMusicGroup(string name, out AudioMusicGroup group)
        {
            if (!_isShutdown && !string.IsNullOrEmpty(name) && _musicGroupIndices.TryGetValue(name, out int index))
            {
                MusicGroupState state = _musicGroups[index];
                if (state != null && state.Active)
                {
                    group = new AudioMusicGroup(index, state.Generation);
                    return true;
                }
            }

            group = AudioMusicGroup.Invalid;
            return false;
        }

        /// <summary>读取背景音乐分组音量，0 到 1。热路径，不分配。</summary>
        /// <param name="group">分组凭证。</param>
        /// <returns>分组音量；凭证无效时返回 0。</returns>
        public float GetMusicGroupVolume(AudioMusicGroup group)
        {
            return TryGetGroupIndex(group, out int index) ? _musicGroups[index].Volume : 0f;
        }

        /// <summary>设置背景音乐分组音量，0 到 1，越界值被截断，立即作用到该分组正在播放的声源。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        /// <param name="volume">音量，0 到 1。</param>
        public void SetMusicGroupVolume(AudioMusicGroup group, float volume)
        {
            if (!TryGetGroupIndex(group, out int index))
            {
                return;
            }

            _musicGroups[index].Volume = Clamp01(volume);
            int voiceA = _channelSlotCount + index * MusicVoicesPerGroup;
            for (int voice = 0; voice < MusicVoicesPerGroup; voice++)
            {
                PlaybackSlot slot = _slots[voiceA + voice];
                if (slot.InUse)
                {
                    ApplySlotVolume(slot);
                }
            }
        }

        /// <summary>
        /// 在背景音乐分组里播放一段音乐。新曲目淡入，旧曲目按同一时长淡出，实现交叉淡化。
        /// </summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="group">分组凭证。</param>
        /// <param name="volume">曲目音量，0 到 1。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="fadeInSeconds">淡入和旧曲目淡出秒数，0 表示立即切换。</param>
        /// <returns>这次播放的凭证；参数非法或分组无效时返回无效凭证。</returns>
        public AudioHandle PlayMusic(string clipKey, AudioMusicGroup group, float volume = 1f, bool loop = true, float fadeInSeconds = 0f)
        {
            if (_isShutdown)
            {
                Log.Warning("播放背景音乐 {0} 失败：音频模块已关闭", clipKey);
                return AudioHandle.Invalid;
            }

            if (string.IsNullOrEmpty(clipKey))
            {
                Log.Warning("播放背景音乐失败：资源键为空");
                return AudioHandle.Invalid;
            }

            if (!TryGetGroupIndex(group, out int groupIndex))
            {
                Log.Warning("播放背景音乐 {0} 失败：分组无效", clipKey);
                return AudioHandle.Invalid;
            }

            MusicGroupState state = _musicGroups[groupIndex];
            int voiceA = _channelSlotCount + groupIndex * MusicVoicesPerGroup;
            int voiceB = voiceA + 1;
            int active = state.ActiveSlot;
            int target = active == voiceA ? voiceB : voiceA;

            AudioHandle handle = PrepareSlot(
                target,
                PlaybackKind.Music,
                (int)AudioChannel.Music,
                groupIndex,
                target - voiceA,
                clipKey,
                volume,
                loop,
                fadeInSeconds,
                false,
                Vector3.zero,
                null,
                default(AudioSpatialSettings));

            if (!handle.IsValid)
            {
                return handle;
            }

            if (active >= 0 && active < _slots.Length && active != target)
            {
                if (fadeInSeconds > 0f)
                {
                    BeginStopFade(active, fadeInSeconds);
                }
                else
                {
                    StopSlotImmediate(active);
                }
            }

            state.ActiveSlot = target;
            return handle;
        }

        /// <summary>按分组名在背景音乐分组里播放，分组不存在时先创建。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="groupName">分组名，不得为 null 或空字符串。</param>
        /// <param name="volume">曲目音量，0 到 1。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="fadeInSeconds">淡入和旧曲目淡出秒数。</param>
        /// <returns>这次播放的凭证；创建分组或参数失败时返回无效凭证。</returns>
        public AudioHandle PlayMusic(string clipKey, string groupName, float volume = 1f, bool loop = true, float fadeInSeconds = 0f)
        {
            AudioMusicGroup group = CreateMusicGroup(groupName);
            return PlayMusic(clipKey, group, volume, loop, fadeInSeconds);
        }

        /// <summary>停止背景音乐分组的全部声源并归还资源引用，分组本身保留。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public void StopMusic(AudioMusicGroup group, float fadeOutSeconds = 0f)
        {
            if (!TryGetGroupIndex(group, out int index))
            {
                return;
            }

            StopGroupVoices(index, fadeOutSeconds);
            _musicGroups[index].ActiveSlot = -1;
        }

        /// <summary>按分组名停止背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public void StopMusic(string groupName, float fadeOutSeconds = 0f)
        {
            if (TryGetMusicGroup(groupName, out AudioMusicGroup group))
            {
                StopMusic(group, fadeOutSeconds);
            }
        }

        /// <summary>暂停背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        public void PauseMusic(AudioMusicGroup group)
        {
            if (!TryGetGroupIndex(group, out int index))
            {
                return;
            }

            int voiceA = _channelSlotCount + index * MusicVoicesPerGroup;
            for (int voice = 0; voice < MusicVoicesPerGroup; voice++)
            {
                PauseSlot(voiceA + voice);
            }
        }

        /// <summary>按分组名暂停背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        public void PauseMusic(string groupName)
        {
            if (TryGetMusicGroup(groupName, out AudioMusicGroup group))
            {
                PauseMusic(group);
            }
        }

        /// <summary>恢复背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        public void ResumeMusic(AudioMusicGroup group)
        {
            if (!TryGetGroupIndex(group, out int index))
            {
                return;
            }

            int voiceA = _channelSlotCount + index * MusicVoicesPerGroup;
            for (int voice = 0; voice < MusicVoicesPerGroup; voice++)
            {
                ResumeSlot(voiceA + voice);
            }
        }

        /// <summary>按分组名恢复背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        public void ResumeMusic(string groupName)
        {
            if (TryGetMusicGroup(groupName, out AudioMusicGroup group))
            {
                ResumeMusic(group);
            }
        }

        /// <summary>异步加载音频并以 2D 方式在指定声道播放。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="channel">播放声道，越界时只写 Warning。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        public AudioHandle Play(string clipKey, AudioChannel channel, float volume = 1f, bool loop = false, float fadeInSeconds = 0f)
        {
            int channelIndex = (int)channel;
            if (!ValidateSfxRequest(clipKey, channelIndex))
            {
                return AudioHandle.Invalid;
            }

            int slot = AllocateChannelSlot(channelIndex);
            return PrepareSlot(
                slot,
                PlaybackKind.Sfx,
                channelIndex,
                -1,
                -1,
                clipKey,
                volume,
                loop,
                fadeInSeconds,
                false,
                Vector3.zero,
                null,
                default(AudioSpatialSettings));
        }

        /// <summary>在指定世界坐标以 3D 方式播放。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="position">世界坐标。</param>
        /// <param name="channel">播放声道，越界时只写 Warning。</param>
        /// <param name="spatial">3D 空间参数。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        public AudioHandle PlayAt(string clipKey, Vector3 position, AudioChannel channel, AudioSpatialSettings spatial, float volume = 1f, float fadeInSeconds = 0f)
        {
            int channelIndex = (int)channel;
            if (!ValidateSfxRequest(clipKey, channelIndex))
            {
                return AudioHandle.Invalid;
            }

            int slot = AllocateChannelSlot(channelIndex);
            return PrepareSlot(
                slot,
                PlaybackKind.Sfx,
                channelIndex,
                -1,
                -1,
                clipKey,
                volume,
                false,
                fadeInSeconds,
                true,
                position,
                null,
                spatial);
        }

        /// <summary>在 3D 方式下播放并跟随一个 Transform。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="target">跟随目标，不得为 null。</param>
        /// <param name="channel">播放声道，越界时只写 Warning。</param>
        /// <param name="spatial">3D 空间参数。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        public AudioHandle PlayFollow(string clipKey, Transform target, AudioChannel channel, AudioSpatialSettings spatial, float volume = 1f, float fadeInSeconds = 0f)
        {
            int channelIndex = (int)channel;
            if (!ValidateSfxRequest(clipKey, channelIndex))
            {
                return AudioHandle.Invalid;
            }

            if (target == null)
            {
                Log.Warning("播放跟随音效 {0} 失败：跟随目标为空", clipKey);
                return AudioHandle.Invalid;
            }

            int slot = AllocateChannelSlot(channelIndex);
            return PrepareSlot(
                slot,
                PlaybackKind.Sfx,
                channelIndex,
                -1,
                -1,
                clipKey,
                volume,
                false,
                fadeInSeconds,
                true,
                target.position,
                target,
                spatial);
        }

        /// <summary>这次播放当前是否在出声。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>正在播放时返回 true。</returns>
        public bool IsPlaying(AudioHandle handle)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return false;
            }

            PlaybackSlot slot = _slots[index];
            return slot.Started && !slot.Paused && slot.Source.isPlaying;
        }

        /// <summary>这次播放是否处于暂停状态。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>已暂停时返回 true。</returns>
        public bool IsPaused(AudioHandle handle)
        {
            return TryGetSlot(handle, out int index) && _slots[index].Paused;
        }

        /// <summary>暂停一次播放，保留播放进度和音量。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        public void Pause(AudioHandle handle)
        {
            if (TryGetSlot(handle, out int index))
            {
                PauseSlot(index);
            }
        }

        /// <summary>恢复一次播放，从暂停的位置继续。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        public void Resume(AudioHandle handle)
        {
            if (TryGetSlot(handle, out int index))
            {
                ResumeSlot(index);
            }
        }

        /// <summary>停止一次播放并归还音频资源引用。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public void Stop(AudioHandle handle, float fadeOutSeconds = 0f)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return;
            }

            if (fadeOutSeconds > 0f)
            {
                BeginStopFade(index, fadeOutSeconds);
            }
            else
            {
                StopSlotImmediate(index);
            }
        }

        /// <summary>直接设置一次播放的目标音量，会取消正在进行的淡入淡出。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="volume">音量，0 到 1。</param>
        public void SetVolume(AudioHandle handle, float volume)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return;
            }

            PlaybackSlot slot = _slots[index];
            slot.Volume = Clamp01(volume);
            slot.FadeDuration = 0f;
            slot.FadeElapsed = 0f;
            slot.StopOnFadeComplete = false;
            ApplySlotVolume(slot);
        }

        /// <summary>从当前音量平滑过渡到目标音量。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="volume">目标音量，0 到 1。</param>
        /// <param name="durationSeconds">过渡时长，单位秒；小于等于 0 时等价于直接设置。</param>
        public void FadeTo(AudioHandle handle, float volume, float durationSeconds)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return;
            }

            if (!(durationSeconds > 0f) || float.IsInfinity(durationSeconds))
            {
                SetVolume(handle, volume);
                return;
            }

            PlaybackSlot slot = _slots[index];
            slot.FadeFrom = slot.Volume;
            slot.FadeTo = Clamp01(volume);
            slot.FadeDuration = durationSeconds;
            slot.FadeElapsed = 0f;
            slot.StopOnFadeComplete = false;
        }

        /// <summary>设置一次播放的音高，范围 -3 到 3。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="pitch">音高，越界值被截断。</param>
        public void SetPitch(AudioHandle handle, float pitch)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return;
            }

            if (float.IsNaN(pitch))
            {
                pitch = 1f;
            }

            PlaybackSlot slot = _slots[index];
            slot.Pitch = Mathf.Clamp(pitch, -3f, 3f);
            if (slot.Source != null)
            {
                slot.Source.pitch = slot.Pitch;
            }
        }

        /// <summary>更新 3D 声源的世界坐标，并取消跟随目标。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="position">新的世界坐标。</param>
        public void SetPosition(AudioHandle handle, Vector3 position)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return;
            }

            PlaybackSlot slot = _slots[index];
            if (!slot.Is3D || slot.Source == null)
            {
                return;
            }

            slot.FollowTarget = null;
            slot.Source.transform.position = position;
        }

        /// <summary>让 3D 声源每拍跟随一个 Transform，并取消固定坐标。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="target">跟随目标，可为 null。</param>
        public void SetFollowTarget(AudioHandle handle, Transform target)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return;
            }

            PlaybackSlot slot = _slots[index];
            if (!slot.Is3D)
            {
                return;
            }

            slot.FollowTarget = target;
        }

        /// <summary>开关一次 3D 播放的遮挡检测。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="enabled">是否参与障碍物遮挡检测。</param>
        public void SetOcclusion(AudioHandle handle, bool enabled)
        {
            if (!TryGetSlot(handle, out int index))
            {
                return;
            }

            PlaybackSlot slot = _slots[index];
            if (!slot.Is3D)
            {
                return;
            }

            slot.OcclusionEnabled = enabled;
            if (!enabled)
            {
                slot.OcclusionGain = 1f;
                slot.OcclusionBlocked = false;
                if (slot.LowPass != null)
                {
                    slot.LowPass.enabled = false;
                }

                ApplySlotVolume(slot);
            }
        }

        /// <summary>暂停某个声道的全部声源。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        public void PauseChannel(AudioChannel channel)
        {
            int channelIndex = (int)channel;
            if (channelIndex < 0 || channelIndex >= ChannelCount)
            {
                return;
            }

            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].InUse && slots[i].Channel == channelIndex)
                {
                    PauseSlot(i);
                }
            }
        }

        /// <summary>恢复某个声道的全部声源。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        public void ResumeChannel(AudioChannel channel)
        {
            int channelIndex = (int)channel;
            if (channelIndex < 0 || channelIndex >= ChannelCount)
            {
                return;
            }

            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].InUse && slots[i].Channel == channelIndex)
                {
                    ResumeSlot(i);
                }
            }
        }

        /// <summary>停止某个声道的全部声源并归还音频资源引用。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public void StopChannel(AudioChannel channel, float fadeOutSeconds = 0f)
        {
            int channelIndex = (int)channel;
            if (channelIndex < 0 || channelIndex >= ChannelCount)
            {
                return;
            }

            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].InUse || slots[i].Channel != channelIndex)
                {
                    continue;
                }

                if (fadeOutSeconds > 0f)
                {
                    BeginStopFade(i, fadeOutSeconds);
                }
                else
                {
                    StopSlotImmediate(i);
                }
            }
        }

        /// <summary>暂停全部声源。</summary>
        public void PauseAll()
        {
            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].InUse)
                {
                    PauseSlot(i);
                }
            }
        }

        /// <summary>恢复全部声源。</summary>
        public void ResumeAll()
        {
            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].InUse)
                {
                    ResumeSlot(i);
                }
            }
        }

        /// <summary>停止全部声源并归还音频资源引用。</summary>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public void StopAll(float fadeOutSeconds = 0f)
        {
            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].InUse)
                {
                    continue;
                }

                if (fadeOutSeconds > 0f)
                {
                    BeginStopFade(i, fadeOutSeconds);
                }
                else
                {
                    StopSlotImmediate(i);
                }
            }

            for (int i = 0; i < _musicGroups.Length; i++)
            {
                MusicGroupState state = _musicGroups[i];
                if (state != null)
                {
                    state.ActiveSlot = -1;
                }
            }
        }

        /// <summary>指定遮挡检测使用的监听者。</summary>
        /// <param name="listener">监听者 Transform，可为 null；null 表示回到自动查找。</param>
        public void SetListener(Transform listener)
        {
            _listener = listener;
            _listenerSearchCooldown = listener == null ? 0f : 1f;
            if (listener != null)
            {
                _listenerWarningIssued = false;
            }
        }

        /// <summary>
        /// 每拍推进：淡入淡出、跟随目标、遮挡检测、音量和自然结束回收。由 <c>UnityRuntimeBootstrap</c>
        /// 在组合根 Tick 之后调用，业务不调用。热路径，不分配。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量，单位秒；非有限值或负数按 0 处理。</param>
        public void Tick(float deltaSeconds)
        {
            if (_isShutdown)
            {
                return;
            }

            if (!(deltaSeconds > 0f) || float.IsInfinity(deltaSeconds))
            {
                deltaSeconds = 0f;
            }

            RefreshListener(deltaSeconds);

            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                PlaybackSlot slot = slots[i];
                if (!slot.InUse)
                {
                    continue;
                }

                if (slot.Source == null)
                {
                    StopSlotImmediate(i);
                    continue;
                }

                UpdateFade(slot, deltaSeconds);
                if (slot.StopOnFadeComplete && slot.FadeDuration <= 0f)
                {
                    StopSlotImmediate(i);
                    continue;
                }

                UpdateFollow(slot);
                if (slot.Is3D)
                {
                    UpdateOcclusion(slot, deltaSeconds);
                }

                ApplySlotVolume(slot);

                if (!slot.Pending && slot.Started && !slot.Paused && !slot.Source.isPlaying)
                {
                    StopSlotImmediate(i);
                }
            }
        }

        /// <summary>
        /// 关闭模块：停止全部声音、归还全部音频引用并销毁声源根节点。重复调用是空操作，
        /// 只由 <c>UnityRuntimeBootstrap</c> 调用。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].InUse)
                {
                    StopSlotImmediate(i);
                }
            }

            _musicGroupIndices.Clear();
            _musicGroupCount = 0;
            _listener = null;

            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }
        }

        /// <summary>创建某个声道第几个声源，并挂上遮挡用的低通滤波器。</summary>
        /// <param name="channel">声道下标，调用方已经校验。</param>
        /// <param name="slot">声道内槽位下标。</param>
        private void CreateChannelSource(int channel, int slot)
        {
            int index = channel * _sourcesPerChannel + slot;
            GameObject sourceObject = new GameObject("Channel" + channel + "." + slot);
            sourceObject.transform.SetParent(_root.transform, false);
            AudioSource source = sourceObject.AddComponent<AudioSource>();
            ConfigureSource(source);

            AudioLowPassFilter lowPass = sourceObject.AddComponent<AudioLowPassFilter>();
            lowPass.enabled = false;

            PlaybackSlot playbackSlot = _slots[index];
            playbackSlot.Source = source;
            playbackSlot.LowPass = lowPass;
            playbackSlot.Channel = channel;
        }

        /// <summary>确保某个背景音乐分组的某条声源已经创建。同一分组只创建一次。</summary>
        /// <param name="groupIndex">分组下标，调用方已经校验。</param>
        /// <param name="voice">分组内声源下标，0 或 1。</param>
        private void EnsureMusicSource(int groupIndex, int voice)
        {
            int index = _channelSlotCount + groupIndex * MusicVoicesPerGroup + voice;
            PlaybackSlot slot = _slots[index];
            if (slot.Source != null)
            {
                return;
            }

            GameObject sourceObject = new GameObject("Group" + groupIndex + ".Voice" + voice);
            sourceObject.transform.SetParent(_musicRoot.transform, false);
            AudioSource source = sourceObject.AddComponent<AudioSource>();
            ConfigureSource(source);
            slot.Source = source;
            slot.Channel = (int)AudioChannel.Music;
            slot.VoiceIndex = voice;
        }

        /// <summary>把声源设成不受宿主播放模式影响的默认状态。</summary>
        /// <param name="source">刚创建的声源，不得为 null。</param>
        private static void ConfigureSource(AudioSource source)
        {
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.volume = 1f;
        }

        /// <summary>校验一次 2D / 3D 音效播放请求，并写必要的日志。</summary>
        /// <param name="clipKey">资源键。</param>
        /// <param name="channelIndex">已经转成整数的声道。</param>
        /// <returns>参数合法时返回 true。</returns>
        private bool ValidateSfxRequest(string clipKey, int channelIndex)
        {
            if (_isShutdown)
            {
                Log.Warning("播放音频 {0} 失败：音频模块已关闭", clipKey);
                return false;
            }

            if (string.IsNullOrEmpty(clipKey))
            {
                Log.Warning("播放音频失败：资源键为空");
                return false;
            }

            if (channelIndex < 0 || channelIndex >= ChannelCount)
            {
                Log.Warning("播放音频 {0} 失败：声道 {1} 不存在", clipKey, channelIndex);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 占用一个槽位并发起异步加载。会先停止槽位上已有的播放并归还引用，然后递增代次号，
        /// 使旧凭证和迟到的加载回调失效。
        /// </summary>
        /// <param name="index">扁平槽位下标，调用方已经校验。</param>
        /// <param name="kind">槽位用途。</param>
        /// <param name="channel">声道下标。</param>
        /// <param name="groupIndex">背景音乐分组下标，音效传 -1。</param>
        /// <param name="voiceIndex">分组内声源下标，音效传 -1。</param>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="volume">单次播放音量。</param>
        /// <param name="loop">是否循环。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <param name="is3D">是否 3D 空间化。</param>
        /// <param name="position">初始世界坐标。</param>
        /// <param name="followTarget">跟随目标，可为 null。</param>
        /// <param name="spatial">3D 空间参数，2D 时忽略。</param>
        /// <returns>这次播放的凭证；声源缺失时返回无效凭证。</returns>
        private AudioHandle PrepareSlot(
            int index,
            PlaybackKind kind,
            int channel,
            int groupIndex,
            int voiceIndex,
            string clipKey,
            float volume,
            bool loop,
            float fadeInSeconds,
            bool is3D,
            Vector3 position,
            Transform followTarget,
            AudioSpatialSettings spatial)
        {
            PlaybackSlot slot = _slots[index];
            if (slot.Source == null)
            {
                Log.Error("播放音频 {0} 失败：声源槽位 {1} 没有声源", clipKey, index);
                return AudioHandle.Invalid;
            }

            if (slot.InUse)
            {
                StopSlotImmediate(index);
            }

            slot.Generation++;
            if (slot.Generation <= 0)
            {
                slot.Generation = 1;
            }

            slot.InUse = true;
            slot.Pending = true;
            slot.OwnsReference = false;
            slot.Started = false;
            slot.Paused = false;
            slot.Kind = kind;
            slot.Channel = channel;
            slot.GroupIndex = groupIndex;
            slot.VoiceIndex = voiceIndex;
            slot.Key = clipKey;
            slot.Loop = loop;
            slot.Volume = Clamp01(volume);
            slot.Pitch = 1f;
            slot.Is3D = is3D;
            slot.OcclusionEnabled = is3D && spatial.OcclusionEnabled;
            slot.OcclusionBlocked = false;
            slot.OcclusionGain = 1f;
            slot.OcclusionTimer = 0f;
            slot.FollowTarget = followTarget;
            slot.StopOnFadeComplete = false;

            if (fadeInSeconds > 0f && !float.IsInfinity(fadeInSeconds))
            {
                slot.FadeFrom = 0f;
                slot.FadeTo = slot.Volume;
                slot.FadeDuration = fadeInSeconds;
                slot.FadeElapsed = 0f;
                slot.Volume = 0f;
            }
            else
            {
                slot.FadeFrom = slot.Volume;
                slot.FadeTo = slot.Volume;
                slot.FadeDuration = 0f;
                slot.FadeElapsed = 0f;
            }

            AudioSource source = slot.Source;
            source.Stop();
            source.clip = null;
            source.loop = loop;
            source.pitch = 1f;
            source.spatialBlend = is3D ? 1f : 0f;
            source.rolloffMode = is3D ? ToUnityRolloff(spatial.Rolloff) : AudioRolloffMode.Logarithmic;
            source.minDistance = is3D ? spatial.MinDistance : 1f;
            source.maxDistance = is3D ? spatial.MaxDistance : 500f;
            source.transform.position = followTarget == null ? position : followTarget.position;

            AudioLowPassFilter lowPass = slot.LowPass;
            if (lowPass != null)
            {
                lowPass.enabled = false;
            }

            AudioHandle handle = new AudioHandle(index, slot.Generation);
            int generation = slot.Generation;
            _resources.LoadAsync<AudioClip>(
                clipKey,
                clip => OnClipLoaded(index, generation, clipKey, clip),
                error => OnClipFailed(index, generation, clipKey, error));
            return handle;
        }

        /// <summary>加载成功回调：只有槽位代次仍然匹配时才真正开始播放，否则只归还资源引用。</summary>
        /// <param name="index">扁平槽位下标。</param>
        /// <param name="generation">发起加载时的槽位代次。</param>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="clip">加载好的音频，不得为 null。</param>
        private void OnClipLoaded(int index, int generation, string clipKey, AudioClip clip)
        {
            PlaybackSlot slot = _slots[index];
            if (_isShutdown || !slot.InUse || slot.Generation != generation || slot.Source == null)
            {
                _resources.Release(clipKey);
                return;
            }

            slot.Pending = false;
            slot.OwnsReference = true;

            AudioSource source = slot.Source;
            source.clip = clip;
            source.loop = slot.Loop;
            source.pitch = slot.Pitch;
            ApplySlotVolume(slot);
            source.Play();
            slot.Started = true;

            if (slot.Paused)
            {
                source.Pause();
            }
        }

        /// <summary>加载失败回调：代次匹配时释放槽位并写 Warning，迟到的回调不碰已经复用的槽位。</summary>
        /// <param name="index">扁平槽位下标。</param>
        /// <param name="generation">发起加载时的槽位代次。</param>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="error">失败原因。</param>
        private void OnClipFailed(int index, int generation, string clipKey, string error)
        {
            PlaybackSlot slot = _slots[index];
            if (!_isShutdown && slot.InUse && slot.Generation == generation)
            {
                StopSlotImmediate(index);
            }

            Log.Warning("播放音频 {0} 失败：{1}", clipKey, error);
        }

        /// <summary>找一个空闲的声道槽位；都在忙时按轮转返回下一个要抢占的槽位。</summary>
        /// <param name="channel">声道下标，调用方已经校验。</param>
        /// <returns>扁平槽位下标。</returns>
        private int AllocateChannelSlot(int channel)
        {
            int start = channel * _sourcesPerChannel;
            for (int i = 0; i < _sourcesPerChannel; i++)
            {
                int index = start + i;
                if (!_slots[index].InUse)
                {
                    return index;
                }
            }

            int next = _nextIndex[channel];
            _nextIndex[channel] = (next + 1) % _sourcesPerChannel;
            return start + next;
        }

        /// <summary>找一个可以复用的背景音乐分组下标。还没有声源淡出的空分组才算空闲。</summary>
        /// <returns>分组下标；没有空位时返回 -1。</returns>
        private int FindFreeMusicGroupIndex()
        {
            for (int i = 0; i < _musicGroups.Length; i++)
            {
                MusicGroupState state = _musicGroups[i];
                if (state == null)
                {
                    return i;
                }

                if (state.Active)
                {
                    continue;
                }

                int voiceA = _channelSlotCount + i * MusicVoicesPerGroup;
                if (!_slots[voiceA].InUse && !_slots[voiceA + 1].InUse)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>按凭证找分组下标，同时校验分组是否仍然有效。</summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="index">找到时写入分组下标。</param>
        /// <returns>凭证有效时返回 true。</returns>
        private bool TryGetGroupIndex(AudioMusicGroup group, out int index)
        {
            index = group.GroupIndex;
            if (!group.IsValid || index < 0 || index >= _musicGroups.Length)
            {
                return false;
            }

            MusicGroupState state = _musicGroups[index];
            return state != null && state.Active && state.Generation == group.Generation;
        }

        /// <summary>按凭证找播放槽位，同时校验代次和槽位是否仍在使用。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="index">找到时写入扁平槽位下标。</param>
        /// <returns>凭证指向一次仍在使用中的播放时返回 true。</returns>
        private bool TryGetSlot(AudioHandle handle, out int index)
        {
            index = handle.SlotIndex;
            if (!handle.IsValid || index < 0 || index >= _slots.Length)
            {
                return false;
            }

            PlaybackSlot slot = _slots[index];
            return slot.InUse && slot.Generation == handle.Generation && slot.Source != null;
        }

        /// <summary>停止背景音乐分组的两条声源。</summary>
        /// <param name="groupIndex">分组下标，调用方已经校验。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        private void StopGroupVoices(int groupIndex, float fadeOutSeconds)
        {
            int voiceA = _channelSlotCount + groupIndex * MusicVoicesPerGroup;
            for (int voice = 0; voice < MusicVoicesPerGroup; voice++)
            {
                int index = voiceA + voice;
                if (!_slots[index].InUse)
                {
                    continue;
                }

                if (fadeOutSeconds > 0f)
                {
                    BeginStopFade(index, fadeOutSeconds);
                }
                else
                {
                    StopSlotImmediate(index);
                }
            }
        }

        /// <summary>暂停单个槽位，重复调用是空操作。</summary>
        /// <param name="index">扁平槽位下标。</param>
        private void PauseSlot(int index)
        {
            PlaybackSlot slot = _slots[index];
            if (!slot.InUse || slot.Paused || slot.Source == null)
            {
                return;
            }

            slot.Paused = true;
            slot.Source.Pause();
        }

        /// <summary>恢复单个槽位，重复调用是空操作。</summary>
        /// <param name="index">扁平槽位下标。</param>
        private void ResumeSlot(int index)
        {
            PlaybackSlot slot = _slots[index];
            if (!slot.InUse || !slot.Paused || slot.Source == null)
            {
                return;
            }

            slot.Paused = false;
            slot.Source.UnPause();
        }

        /// <summary>开始一段淡出，结束后自动停止并归还引用。</summary>
        /// <param name="index">扁平槽位下标。</param>
        /// <param name="durationSeconds">淡出时长，必须大于 0。</param>
        private void BeginStopFade(int index, float durationSeconds)
        {
            PlaybackSlot slot = _slots[index];
            if (!slot.InUse)
            {
                return;
            }

            if (!(durationSeconds > 0f) || float.IsInfinity(durationSeconds))
            {
                StopSlotImmediate(index);
                return;
            }

            slot.StopOnFadeComplete = true;
            slot.FadeFrom = slot.Volume;
            slot.FadeTo = 0f;
            slot.FadeDuration = durationSeconds;
            slot.FadeElapsed = 0f;
        }

        /// <summary>立即停止一个槽位，归还资源引用并让槽位代次失效。</summary>
        /// <param name="index">扁平槽位下标。</param>
        private void StopSlotImmediate(int index)
        {
            PlaybackSlot slot = _slots[index];
            if (!slot.InUse)
            {
                return;
            }

            bool wasMusic = slot.Kind == PlaybackKind.Music;
            int groupIndex = slot.GroupIndex;
            string key = slot.OwnsReference ? slot.Key : null;

            if (slot.Source != null)
            {
                slot.Source.Stop();
                slot.Source.clip = null;
            }

            slot.Reset();
            slot.Generation++;
            if (slot.Generation <= 0)
            {
                slot.Generation = 1;
            }

            if (!string.IsNullOrEmpty(key))
            {
                _resources.Release(key);
            }

            if (wasMusic && groupIndex >= 0 && groupIndex < _musicGroups.Length)
            {
                MusicGroupState state = _musicGroups[groupIndex];
                if (state != null && state.ActiveSlot == index)
                {
                    state.ActiveSlot = -1;
                }
            }
        }

        /// <summary>推进一段淡入或淡出。加载还没完成时暂不推进，避免音频真正开始时音量已经跑完。</summary>
        /// <param name="slot">正在播放的槽位。</param>
        /// <param name="deltaSeconds">本拍增量。</param>
        private static void UpdateFade(PlaybackSlot slot, float deltaSeconds)
        {
            if (slot.Pending || slot.FadeDuration <= 0f)
            {
                return;
            }

            slot.FadeElapsed += deltaSeconds;
            float progress = slot.FadeElapsed / slot.FadeDuration;
            if (progress >= 1f)
            {
                slot.Volume = slot.FadeTo;
                slot.FadeElapsed = 0f;
                slot.FadeDuration = 0f;
                return;
            }

            slot.Volume = slot.FadeFrom + (slot.FadeTo - slot.FadeFrom) * progress;
        }

        /// <summary>把 3D 声源位置同步到跟随目标；目标销毁后停在最后位置。</summary>
        /// <param name="slot">正在播放的槽位。</param>
        private static void UpdateFollow(PlaybackSlot slot)
        {
            Transform target = slot.FollowTarget;
            if (target == null)
            {
                slot.FollowTarget = null;
                return;
            }

            if (slot.Source != null)
            {
                slot.Source.transform.position = target.position;
            }
        }

        /// <summary>
        /// 按间隔从监听者到声源做一次遮挡检测，平滑被挡住时的音量系数，并开关低通滤波器。
        /// 只在主线程执行，射线检测不分配。
        /// </summary>
        /// <param name="slot">正在播放的 3D 槽位。</param>
        /// <param name="deltaSeconds">本拍增量。</param>
        private void UpdateOcclusion(PlaybackSlot slot, float deltaSeconds)
        {
            if (!_occlusion.Enabled || !slot.OcclusionEnabled || slot.LowPass == null || slot.Source == null)
            {
                slot.OcclusionGain = 1f;
                if (slot.LowPass != null && slot.LowPass.enabled)
                {
                    slot.LowPass.enabled = false;
                }

                return;
            }

            Transform listener = _listener;
            if (listener == null)
            {
                slot.OcclusionGain = 1f;
                if (slot.LowPass.enabled)
                {
                    slot.LowPass.enabled = false;
                }

                return;
            }

            slot.OcclusionTimer += deltaSeconds;
            float interval = _occlusion.CheckIntervalSeconds;
            if (slot.OcclusionTimer >= interval)
            {
                slot.OcclusionTimer -= interval;
                if (slot.OcclusionTimer < 0f)
                {
                    slot.OcclusionTimer = 0f;
                }

                Vector3 listenerPosition = listener.position;
                Vector3 sourcePosition = slot.Source.transform.position;
                float maxDistance = _occlusion.MaxDistance;
                bool blocked = false;
                if ((sourcePosition - listenerPosition).sqrMagnitude <= maxDistance * maxDistance)
                {
                    blocked = Physics.Linecast(
                        listenerPosition,
                        sourcePosition,
                        _occlusion.Mask,
                        QueryTriggerInteraction.Ignore);
                }

                slot.OcclusionBlocked = blocked;
            }

            float targetGain = slot.OcclusionBlocked ? _occlusion.VolumeFactor : 1f;
            slot.OcclusionGain = Mathf.MoveTowards(slot.OcclusionGain, targetGain, _occlusion.SmoothSpeed * deltaSeconds);

            bool applyFilter = slot.OcclusionBlocked || slot.OcclusionGain < 0.999f;
            if (slot.LowPass.enabled != applyFilter)
            {
                slot.LowPass.enabled = applyFilter;
            }

            if (applyFilter)
            {
                slot.LowPass.cutoffFrequency = _occlusion.LowPassCutoff;
            }
        }

        /// <summary>
        /// 监听者为空时按秒重试查找场景里的 <c>AudioListener</c>。有监听者时什么都不做。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量。</param>
        private void RefreshListener(float deltaSeconds)
        {
            if (_listener != null)
            {
                return;
            }

            _listenerSearchCooldown -= deltaSeconds;
            if (_listenerSearchCooldown > 0f)
            {
                return;
            }

            _listenerSearchCooldown = 1f;
            _listener = FindListenerTransform();
            if (_listener == null && !_listenerWarningIssued)
            {
                _listenerWarningIssued = true;
                Log.Warning("3D 音频遮挡检测找不到 AudioListener，遮挡暂时不生效；可以调用 AudioService.SetListener 指定监听者。");
            }
        }

        /// <summary>在场景里查找第一个 <c>AudioListener</c> 的 Transform。</summary>
        /// <returns>监听者 Transform；场景里没有时返回 null。</returns>
        private static Transform FindListenerTransform()
        {
            AudioListener listener = UnityEngine.Object.FindObjectOfType<AudioListener>();
            return listener == null ? null : listener.transform;
        }

        /// <summary>按总音量、声道音量、分组音量、单次音量、淡入淡出和遮挡系数计算并写入声源音量。</summary>
        /// <param name="slot">正在播放的槽位。</param>
        private void ApplySlotVolume(PlaybackSlot slot)
        {
            AudioSource source = slot.Source;
            if (source == null)
            {
                return;
            }

            float channelVolume = _channelVolumes[slot.Channel];
            float groupVolume = slot.Kind == PlaybackKind.Music && slot.GroupIndex >= 0
                ? _musicGroups[slot.GroupIndex].Volume
                : 1f;
            source.volume = Clamp01(_masterVolume * channelVolume * groupVolume * slot.Volume * slot.OcclusionGain);
        }

        /// <summary>重新计算全部正在播放声源的音量。音量设置和模块启动时调用，属于冷路径。</summary>
        private void ApplyAllVolumes()
        {
            PlaybackSlot[] slots = _slots;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].InUse)
                {
                    ApplySlotVolume(slots[i]);
                }
            }
        }

        /// <summary>把自定义衰减模式转成 Unity 的衰减模式。</summary>
        /// <param name="rolloff">自定义衰减模式。</param>
        /// <returns>对应的 Unity 衰减模式。</returns>
        private static AudioRolloffMode ToUnityRolloff(AudioRolloff rolloff)
        {
            return rolloff == AudioRolloff.Linear ? AudioRolloffMode.Linear : AudioRolloffMode.Logarithmic;
        }

        /// <summary>把音量截断到 0 到 1，NaN 按 0 处理。</summary>
        /// <param name="value">原始音量。</param>
        /// <returns>0 到 1 之间的音量。</returns>
        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value < 0f)
            {
                return 0f;
            }

            return value > 1f ? 1f : value;
        }

        /// <summary>槽位用途。音效槽位属于某个声道，背景音乐槽位属于某个分组。</summary>
        private enum PlaybackKind
        {
            /// <summary>空闲槽位。</summary>
            None = 0,

            /// <summary>2D 或 3D 音效。</summary>
            Sfx = 1,

            /// <summary>背景音乐分组里的曲目。</summary>
            Music = 2,
        }

        /// <summary>
        /// 一个播放槽位的全部运行期状态。引用类型，构造期按槽位数量一次分配，槽位复用时不重新分配。
        /// </summary>
        private sealed class PlaybackSlot
        {
            /// <summary>绑定的声源。声道声源构造时创建，背景音乐声源创建分组时创建，之后不更换。</summary>
            public AudioSource Source;

            /// <summary>3D 遮挡用的低通滤波器。背景音乐声源没有这个组件。</summary>
            public AudioLowPassFilter LowPass;

            /// <summary>槽位代次。每次占用和停止都自增，旧凭证和迟到的加载回调据此失效。</summary>
            public int Generation;

            /// <summary>槽位是否正在承载一次播放，包含等待加载和暂停中的播放。</summary>
            public bool InUse;

            /// <summary>是否还在等待异步加载完成。</summary>
            public bool Pending;

            /// <summary>是否已经持有一个音频资源引用。只有加载成功后才为 true。</summary>
            public bool OwnsReference;

            /// <summary>声源是否已经调用过 Play。</summary>
            public bool Started;

            /// <summary>是否暂停中。暂停时 Unity 的 isPlaying 为 false，不能用它判断自然结束。</summary>
            public bool Paused;

            /// <summary>是否 3D 空间化。</summary>
            public bool Is3D;

            /// <summary>是否循环播放。</summary>
            public bool Loop;

            /// <summary>本次播放是否参与遮挡检测。</summary>
            public bool OcclusionEnabled;

            /// <summary>最近一次射线检测是否被遮挡。</summary>
            public bool OcclusionBlocked;

            /// <summary>当前平滑后的遮挡音量系数，1 表示完全不被遮挡。</summary>
            public float OcclusionGain;

            /// <summary>距离下一次遮挡检测还剩多少秒。</summary>
            public float OcclusionTimer;

            /// <summary>当前单次播放音量，淡入淡出直接修改它。</summary>
            public float Volume;

            /// <summary>当前淡入淡出的起始音量。</summary>
            public float FadeFrom;

            /// <summary>当前淡入淡出的目标音量。</summary>
            public float FadeTo;

            /// <summary>当前淡入淡出总时长，0 表示没有进行中的过渡。</summary>
            public float FadeDuration;

            /// <summary>当前淡入淡出已经过的时间。</summary>
            public float FadeElapsed;

            /// <summary>淡出结束后是否自动停止并归还引用。</summary>
            public bool StopOnFadeComplete;

            /// <summary>当前音高。</summary>
            public float Pitch;

            /// <summary>3D 跟随目标，可为 null。</summary>
            public Transform FollowTarget;

            /// <summary>声源所属声道。</summary>
            public int Channel;

            /// <summary>背景音乐分组下标，音效为 -1。</summary>
            public int GroupIndex;

            /// <summary>分组内声源下标，音效为 -1。</summary>
            public int VoiceIndex;

            /// <summary>槽位用途。</summary>
            public PlaybackKind Kind;

            /// <summary>当前播放的音频资源键，没有播放时为 null。</summary>
            public string Key;

            /// <summary>把槽位恢复到空闲状态，保留声源、低通滤波器和代次号。</summary>
            public void Reset()
            {
                InUse = false;
                Pending = false;
                OwnsReference = false;
                Started = false;
                Paused = false;
                Is3D = false;
                Loop = false;
                OcclusionEnabled = false;
                OcclusionBlocked = false;
                OcclusionGain = 1f;
                OcclusionTimer = 0f;
                Volume = 0f;
                FadeFrom = 0f;
                FadeTo = 0f;
                FadeDuration = 0f;
                FadeElapsed = 0f;
                StopOnFadeComplete = false;
                Pitch = 1f;
                FollowTarget = null;
                GroupIndex = -1;
                VoiceIndex = -1;
                Kind = PlaybackKind.None;
                Key = null;
            }
        }

        /// <summary>
        /// 一个背景音乐分组的运行期状态。引用类型，第一次创建分组时分配；销毁后保留音量和代次，
        /// 供正在淡出的声源继续读取。
        /// </summary>
        private sealed class MusicGroupState
        {
            /// <summary>分组名。销毁后清空。</summary>
            public string Name;

            /// <summary>分组代次。重新创建分组时自增，旧凭证失效。</summary>
            public int Generation;

            /// <summary>分组是否有效。</summary>
            public bool Active;

            /// <summary>分组音量，0 到 1。</summary>
            public float Volume;

            /// <summary>当前曲目所在的槽位下标；没有曲目时为 -1。</summary>
            public int ActiveSlot;
        }
    }
}
