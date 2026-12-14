using GameFramework.Logging;
using GameFramework.Unity.Audio;
using UnityEngine;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的音频入口，位于 XLua 层。所有成员都是同步转发，2D / 3D 音效、背景音乐分组、暂停恢复、
    /// 淡入淡出和遮挡开关都交给 <see cref="AudioService"/>。
    /// <para>
    /// 职责：把 Lua 的标量参数（坐标、距离、衰减模式整数）收成 C# 的 <c>Vector3</c>、
    /// <see cref="AudioSpatialSettings"/> 和凭证类型，不创建音频模块，也不持有 <c>AudioSource</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：一次静态转发，读取和停止不分配；播放、分组创建和坐标结构体构造属于冷路径。
    /// 线程：只允许 Unity 主线程调用。
    /// </para>
    /// </summary>
    public static class LuaAudio
    {
        /// <summary>主音量，0 到 1。</summary>
        public static float MasterVolume
        {
            get { return AudioService.MasterVolume; }
            set { AudioService.MasterVolume = value; }
        }

        /// <summary>当前正在播放的音频数量，不包含已暂停的。</summary>
        public static int PlayingCount
        {
            get { return AudioService.PlayingCount; }
        }

        /// <summary>当前有效的背景音乐分组数量。</summary>
        public static int MusicGroupCount
        {
            get { return AudioService.MusicGroupCount; }
        }

        /// <summary>读取某个声道的音量。</summary>
        /// <param name="channel">音频声道。</param>
        /// <returns>声道音量，0 到 1。</returns>
        public static float GetChannelVolume(AudioChannel channel)
        {
            return AudioService.GetChannelVolume(channel);
        }

        /// <summary>设置某个声道的音量，超出范围会被钳到 0 到 1。</summary>
        /// <param name="channel">音频声道。</param>
        /// <param name="volume">目标音量。</param>
        public static void SetChannelVolume(AudioChannel channel, float volume)
        {
            AudioService.SetChannelVolume(channel, volume);
        }

        /// <summary>创建或读取一个背景音乐分组。同名分组已存在时直接返回现有凭证。</summary>
        /// <param name="name">分组名，不得为空。</param>
        /// <param name="volume">分组音量，0 到 1；已存在时忽略。</param>
        /// <returns>分组凭证；容量满时返回无效凭证。</returns>
        public static AudioMusicGroup CreateMusicGroup(string name, float volume = 1f)
        {
            return AudioService.CreateMusicGroup(name, volume);
        }

        /// <summary>按名字查找背景音乐分组。</summary>
        /// <param name="name">分组名。</param>
        /// <returns>分组成立时返回凭证，否则返回无效凭证；用 <c>IsValid</c> 判断。</returns>
        public static AudioMusicGroup GetMusicGroup(string name)
        {
            AudioMusicGroup group;
            AudioService.TryGetMusicGroup(name, out group);
            return group;
        }

        /// <summary>按名字判断背景音乐分组是否存在。</summary>
        /// <param name="name">分组名。</param>
        /// <returns>存在时返回 true。</returns>
        public static bool HasMusicGroup(string name)
        {
            AudioMusicGroup group;
            return AudioService.TryGetMusicGroup(name, out group);
        }

        /// <summary>销毁背景音乐分组，停止它的全部声源。</summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <returns>分组存在并被销毁时返回 true。</returns>
        public static bool DestroyMusicGroup(AudioMusicGroup group, float fadeOutSeconds = 0f)
        {
            return AudioService.DestroyMusicGroup(group, fadeOutSeconds);
        }

        /// <summary>读取背景音乐分组音量。</summary>
        /// <param name="group">分组凭证。</param>
        /// <returns>分组音量，0 到 1；凭证无效时返回 0。</returns>
        public static float GetMusicGroupVolume(AudioMusicGroup group)
        {
            return AudioService.GetMusicGroupVolume(group);
        }

        /// <summary>设置背景音乐分组音量，超出范围会被钳到 0 到 1。</summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="volume">目标音量。</param>
        public static void SetMusicGroupVolume(AudioMusicGroup group, float volume)
        {
            AudioService.SetMusicGroupVolume(group, volume);
        }

        /// <summary>在背景音乐分组里播放一段音乐，新曲目淡入、旧曲目淡出。</summary>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="group">分组凭证。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <param name="loop">是否循环，默认 true。</param>
        /// <param name="fadeInSeconds">淡入和旧曲目淡出秒数。</param>
        /// <returns>这次播放的凭证；分组无效时返回无效凭证。</returns>
        public static AudioHandle PlayMusic(string clipKey, AudioMusicGroup group, float volume = 1f, bool loop = true, float fadeInSeconds = 0f)
        {
            return AudioService.PlayMusic(clipKey, group, volume, loop, fadeInSeconds);
        }

        /// <summary>按分组名播放背景音乐，分组不存在时先创建。</summary>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="groupName">分组名。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <param name="loop">是否循环。</param>
        /// <param name="fadeInSeconds">淡入和旧曲目淡出秒数。</param>
        /// <returns>这次播放的凭证。</returns>
        public static AudioHandle PlayMusicByGroupName(string clipKey, string groupName, float volume = 1f, bool loop = true, float fadeInSeconds = 0f)
        {
            return AudioService.PlayMusic(clipKey, groupName, volume, loop, fadeInSeconds);
        }

        /// <summary>停止背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public static void StopMusic(AudioMusicGroup group, float fadeOutSeconds = 0f)
        {
            AudioService.StopMusic(group, fadeOutSeconds);
        }

        /// <summary>按分组名停止背景音乐。</summary>
        /// <param name="groupName">分组名。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public static void StopMusicByGroupName(string groupName, float fadeOutSeconds = 0f)
        {
            AudioService.StopMusic(groupName, fadeOutSeconds);
        }

        /// <summary>暂停背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证。</param>
        public static void PauseMusic(AudioMusicGroup group)
        {
            AudioService.PauseMusic(group);
        }

        /// <summary>按分组名暂停背景音乐。</summary>
        /// <param name="groupName">分组名。</param>
        public static void PauseMusicByGroupName(string groupName)
        {
            AudioService.PauseMusic(groupName);
        }

        /// <summary>恢复背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证。</param>
        public static void ResumeMusic(AudioMusicGroup group)
        {
            AudioService.ResumeMusic(group);
        }

        /// <summary>按分组名恢复背景音乐。</summary>
        /// <param name="groupName">分组名。</param>
        public static void ResumeMusicByGroupName(string groupName)
        {
            AudioService.ResumeMusic(groupName);
        }

        /// <summary>播放一段 2D 音频，资源没有加载时音频模块按需加载。</summary>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="channel">音频声道。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <param name="loop">是否循环。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        public static AudioHandle Play(string clipKey, AudioChannel channel, float volume = 1f, bool loop = false, float fadeInSeconds = 0f)
        {
            return AudioService.Play(clipKey, channel, volume, loop, fadeInSeconds);
        }

        /// <summary>在世界坐标播放 3D 音频。</summary>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="x">世界坐标 X。</param>
        /// <param name="y">世界坐标 Y。</param>
        /// <param name="z">世界坐标 Z。</param>
        /// <param name="channel">音频声道。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <param name="minDistance">最小距离，必须大于 0。</param>
        /// <param name="maxDistance">最大距离，必须大于最小距离。</param>
        /// <param name="rolloff">衰减模式，0 对数、1 线性。</param>
        /// <param name="occlusion">是否参与障碍物遮挡检测。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        public static AudioHandle PlayAt(
            string clipKey,
            float x,
            float y,
            float z,
            AudioChannel channel,
            float volume = 1f,
            float fadeInSeconds = 0f,
            float minDistance = 1f,
            float maxDistance = 30f,
            int rolloff = 0,
            bool occlusion = true)
        {
            AudioSpatialSettings spatial;
            if (!TryCreateSpatial(minDistance, maxDistance, rolloff, occlusion, out spatial))
            {
                return AudioHandle.Invalid;
            }

            return AudioService.PlayAt(clipKey, new Vector3(x, y, z), channel, spatial, volume, fadeInSeconds);
        }

        /// <summary>在 3D 方式下播放并跟随一个 Transform。</summary>
        /// <param name="clipKey">音频资源键。</param>
        /// <param name="target">跟随目标，不得为 null。</param>
        /// <param name="channel">音频声道。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <param name="minDistance">最小距离，必须大于 0。</param>
        /// <param name="maxDistance">最大距离，必须大于最小距离。</param>
        /// <param name="rolloff">衰减模式，0 对数、1 线性。</param>
        /// <param name="occlusion">是否参与障碍物遮挡检测。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        public static AudioHandle PlayFollow(
            string clipKey,
            Transform target,
            AudioChannel channel,
            float volume = 1f,
            float fadeInSeconds = 0f,
            float minDistance = 1f,
            float maxDistance = 30f,
            int rolloff = 0,
            bool occlusion = true)
        {
            AudioSpatialSettings spatial;
            if (!TryCreateSpatial(minDistance, maxDistance, rolloff, occlusion, out spatial))
            {
                return AudioHandle.Invalid;
            }

            return AudioService.PlayFollow(clipKey, target, channel, spatial, volume, fadeInSeconds);
        }

        /// <summary>这次播放当前是否在出声。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>正在播放时返回 true。</returns>
        public static bool IsPlaying(AudioHandle handle)
        {
            return AudioService.IsPlaying(handle);
        }

        /// <summary>这次播放是否处于暂停状态。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>已暂停时返回 true。</returns>
        public static bool IsPaused(AudioHandle handle)
        {
            return AudioService.IsPaused(handle);
        }

        /// <summary>暂停一次播放。</summary>
        /// <param name="handle">播放凭证。</param>
        public static void Pause(AudioHandle handle)
        {
            AudioService.Pause(handle);
        }

        /// <summary>恢复一次播放。</summary>
        /// <param name="handle">播放凭证。</param>
        public static void Resume(AudioHandle handle)
        {
            AudioService.Resume(handle);
        }

        /// <summary>停止一次播放。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public static void Stop(AudioHandle handle, float fadeOutSeconds = 0f)
        {
            AudioService.Stop(handle, fadeOutSeconds);
        }

        /// <summary>直接设置一次播放的音量。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="volume">音量，0 到 1。</param>
        public static void SetVolume(AudioHandle handle, float volume)
        {
            AudioService.SetVolume(handle, volume);
        }

        /// <summary>从当前音量平滑过渡到目标音量。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="volume">目标音量，0 到 1。</param>
        /// <param name="durationSeconds">过渡时长，单位秒。</param>
        public static void FadeTo(AudioHandle handle, float volume, float durationSeconds)
        {
            AudioService.FadeTo(handle, volume, durationSeconds);
        }

        /// <summary>设置一次播放的音高。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="pitch">音高，-3 到 3。</param>
        public static void SetPitch(AudioHandle handle, float pitch)
        {
            AudioService.SetPitch(handle, pitch);
        }

        /// <summary>更新 3D 声源的世界坐标。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="x">世界坐标 X。</param>
        /// <param name="y">世界坐标 Y。</param>
        /// <param name="z">世界坐标 Z。</param>
        public static void SetPosition(AudioHandle handle, float x, float y, float z)
        {
            AudioService.SetPosition(handle, new Vector3(x, y, z));
        }

        /// <summary>让 3D 声源每拍跟随一个 Transform。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="target">跟随目标，可为 null。</param>
        public static void SetFollow(AudioHandle handle, Transform target)
        {
            AudioService.SetFollowTarget(handle, target);
        }

        /// <summary>开关一次 3D 播放的遮挡检测。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="enabled">是否参与遮挡检测。</param>
        public static void SetOcclusion(AudioHandle handle, bool enabled)
        {
            AudioService.SetOcclusion(handle, enabled);
        }

        /// <summary>暂停某个通道上的全部音频。</summary>
        /// <param name="channel">音频声道。</param>
        public static void PauseChannel(AudioChannel channel)
        {
            AudioService.PauseChannel(channel);
        }

        /// <summary>恢复某个通道上的全部音频。</summary>
        /// <param name="channel">音频声道。</param>
        public static void ResumeChannel(AudioChannel channel)
        {
            AudioService.ResumeChannel(channel);
        }

        /// <summary>停止某个通道上的全部音频。</summary>
        /// <param name="channel">音频声道。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public static void StopChannel(AudioChannel channel, float fadeOutSeconds = 0f)
        {
            AudioService.StopChannel(channel, fadeOutSeconds);
        }

        /// <summary>暂停全部音频。</summary>
        public static void PauseAll()
        {
            AudioService.PauseAll();
        }

        /// <summary>恢复全部音频。</summary>
        public static void ResumeAll()
        {
            AudioService.ResumeAll();
        }

        /// <summary>停止全部音频。</summary>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        public static void StopAll(float fadeOutSeconds = 0f)
        {
            AudioService.StopAll(fadeOutSeconds);
        }

        /// <summary>指定遮挡检测使用的监听者。</summary>
        /// <param name="listener">监听者 Transform，可为 null。</param>
        public static void SetListener(Transform listener)
        {
            AudioService.SetListener(listener);
        }

        /// <summary>
        /// 把 Lua 传来的距离和衰减模式整理成 <see cref="AudioSpatialSettings"/>。非法值不抛异常，
        /// 只写 Warning 并返回 false，让 Lua 调用方拿到无效凭证而不是被异常打断。属于冷路径。
        /// </summary>
        /// <param name="minDistance">最小距离，必须大于 0 且有限。</param>
        /// <param name="maxDistance">最大距离，必须大于最小距离且有限。</param>
        /// <param name="rolloff">衰减模式，1 表示线性，其余按对数处理。</param>
        /// <param name="occlusion">是否参与遮挡检测。</param>
        /// <param name="spatial">合法时写入空间参数，否则写入默认值。</param>
        /// <returns>参数合法时返回 true。</returns>
        private static bool TryCreateSpatial(
            float minDistance,
            float maxDistance,
            int rolloff,
            bool occlusion,
            out AudioSpatialSettings spatial)
        {
            if (!(minDistance > 0f) || float.IsInfinity(minDistance)
                || !(maxDistance > minDistance) || float.IsInfinity(maxDistance))
            {
                Log.Warning("播放 3D 音频失败：距离非法（最小 {0}，最大 {1}）", minDistance, maxDistance);
                spatial = default(AudioSpatialSettings);
                return false;
            }

            spatial = new AudioSpatialSettings(
                minDistance,
                maxDistance,
                rolloff == 1 ? AudioRolloff.Linear : AudioRolloff.Logarithmic,
                occlusion);
            return true;
        }
    }
}
