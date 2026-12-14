using System;
using UnityEngine;

namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// Unity 音频模块的静态访问类，位于 Unity 层。业务和 Lua 通过本类型播放、暂停、恢复和停止背景音乐与音效，
    /// 设置 2D / 3D 空间位置、淡入淡出和分组音量，不持有 <see cref="AudioModule"/>，也不直接创建 <c>AudioSource</c>。
    /// <para>
    /// 驱动：模块实例由 <c>UnityRuntimeBootstrap</c> 在启动期创建并调用一次 <see cref="Initialize"/> 装入；
    /// 每拍推进由启动入口调用模块的 <c>Tick</c>，本类型不驱动。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不拥有模块，不释放它。
    /// 每个成员只做一次转发：读取、暂停、停止和音量调整不分配，播放和分组创建属于冷路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class AudioService
    {
        /// <summary>已装入的音频服务。为 null 表示 Unity 运行时还没安装。</summary>
        private static IAudioService _service;

        /// <summary>是否已装入音频服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>总音量，0 到 1。修改后立即作用到所有正在播放的声源。</summary>
        public static float MasterVolume
        {
            get { return CurrentOrThrow.MasterVolume; }
            set { CurrentOrThrow.MasterVolume = value; }
        }

        /// <summary>当前正在播放的声源数量，不包含已暂停的声源。诊断用。</summary>
        public static int PlayingCount
        {
            get { return CurrentOrThrow.PlayingCount; }
        }

        /// <summary>当前有效的背景音乐分组数量。诊断用。</summary>
        public static int MusicGroupCount
        {
            get { return CurrentOrThrow.MusicGroupCount; }
        }

        /// <summary>读取某个声道的音量，0 到 1。热路径，不分配。</summary>
        /// <param name="channel">声道。</param>
        /// <returns>声道音量。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static float GetChannelVolume(AudioChannel channel)
        {
            return CurrentOrThrow.GetChannelVolume(channel);
        }

        /// <summary>设置某个声道的音量，0 到 1，越界值被截断。</summary>
        /// <param name="channel">声道。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetChannelVolume(AudioChannel channel, float volume)
        {
            CurrentOrThrow.SetChannelVolume(channel, volume);
        }

        /// <summary>创建或读取一个背景音乐分组。同名分组已存在时直接返回现有凭证。</summary>
        /// <param name="name">分组名，不得为 null 或空字符串。</param>
        /// <param name="volume">分组音量，0 到 1；已存在时忽略。</param>
        /// <returns>分组凭证；容量满时返回无效凭证。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static AudioMusicGroup CreateMusicGroup(string name, float volume = 1f)
        {
            return CurrentOrThrow.CreateMusicGroup(name, volume);
        }

        /// <summary>销毁背景音乐分组，停止它的全部声源并归还资源引用。</summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <returns>分组存在并被销毁时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool DestroyMusicGroup(AudioMusicGroup group, float fadeOutSeconds = 0f)
        {
            return CurrentOrThrow.DestroyMusicGroup(group, fadeOutSeconds);
        }

        /// <summary>按名字查找背景音乐分组。</summary>
        /// <param name="name">分组名，可为 null。</param>
        /// <param name="group">找到时写入分组凭证，否则写入无效凭证。</param>
        /// <returns>分组成立时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool TryGetMusicGroup(string name, out AudioMusicGroup group)
        {
            return CurrentOrThrow.TryGetMusicGroup(name, out group);
        }

        /// <summary>读取背景音乐分组音量，0 到 1。</summary>
        /// <param name="group">分组凭证。</param>
        /// <returns>分组音量；凭证无效时返回 0。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static float GetMusicGroupVolume(AudioMusicGroup group)
        {
            return CurrentOrThrow.GetMusicGroupVolume(group);
        }

        /// <summary>设置背景音乐分组音量，0 到 1，越界值被截断。</summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetMusicGroupVolume(AudioMusicGroup group, float volume)
        {
            CurrentOrThrow.SetMusicGroupVolume(group, volume);
        }

        /// <summary>在背景音乐分组里播放一段音乐。新曲目淡入，旧曲目按同一时长淡出。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="group">分组凭证。</param>
        /// <param name="volume">曲目音量，0 到 1。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="fadeInSeconds">淡入和旧曲目淡出秒数。</param>
        /// <returns>这次播放的凭证；参数非法或分组无效时返回无效凭证。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static AudioHandle PlayMusic(string clipKey, AudioMusicGroup group, float volume = 1f, bool loop = true, float fadeInSeconds = 0f)
        {
            return CurrentOrThrow.PlayMusic(clipKey, group, volume, loop, fadeInSeconds);
        }

        /// <summary>按分组名播放背景音乐，分组不存在时先创建。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="groupName">分组名，不得为 null 或空字符串。</param>
        /// <param name="volume">曲目音量，0 到 1。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="fadeInSeconds">淡入和旧曲目淡出秒数。</param>
        /// <returns>这次播放的凭证。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static AudioHandle PlayMusic(string clipKey, string groupName, float volume = 1f, bool loop = true, float fadeInSeconds = 0f)
        {
            return CurrentOrThrow.PlayMusic(clipKey, groupName, volume, loop, fadeInSeconds);
        }

        /// <summary>停止背景音乐分组的全部声源并归还资源引用。</summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void StopMusic(AudioMusicGroup group, float fadeOutSeconds = 0f)
        {
            CurrentOrThrow.StopMusic(group, fadeOutSeconds);
        }

        /// <summary>按分组名停止背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void StopMusic(string groupName, float fadeOutSeconds = 0f)
        {
            CurrentOrThrow.StopMusic(groupName, fadeOutSeconds);
        }

        /// <summary>暂停背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void PauseMusic(AudioMusicGroup group)
        {
            CurrentOrThrow.PauseMusic(group);
        }

        /// <summary>按分组名暂停背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void PauseMusic(string groupName)
        {
            CurrentOrThrow.PauseMusic(groupName);
        }

        /// <summary>恢复背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void ResumeMusic(AudioMusicGroup group)
        {
            CurrentOrThrow.ResumeMusic(group);
        }

        /// <summary>按分组名恢复背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void ResumeMusic(string groupName)
        {
            CurrentOrThrow.ResumeMusic(groupName);
        }

        /// <summary>异步加载音频并以 2D 方式在指定声道播放。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="channel">播放声道。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static AudioHandle Play(string clipKey, AudioChannel channel, float volume = 1f, bool loop = false, float fadeInSeconds = 0f)
        {
            return CurrentOrThrow.Play(clipKey, channel, volume, loop, fadeInSeconds);
        }

        /// <summary>在指定世界坐标以 3D 方式播放。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="position">世界坐标。</param>
        /// <param name="channel">播放声道。</param>
        /// <param name="spatial">3D 空间参数。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <returns>这次播放的凭证。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static AudioHandle PlayAt(string clipKey, Vector3 position, AudioChannel channel, AudioSpatialSettings spatial, float volume = 1f, float fadeInSeconds = 0f)
        {
            return CurrentOrThrow.PlayAt(clipKey, position, channel, spatial, volume, fadeInSeconds);
        }

        /// <summary>在 3D 方式下播放并跟随一个 Transform。</summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="target">跟随目标，不得为 null。</param>
        /// <param name="channel">播放声道。</param>
        /// <param name="spatial">3D 空间参数。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数。</param>
        /// <returns>这次播放的凭证。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static AudioHandle PlayFollow(string clipKey, Transform target, AudioChannel channel, AudioSpatialSettings spatial, float volume = 1f, float fadeInSeconds = 0f)
        {
            return CurrentOrThrow.PlayFollow(clipKey, target, channel, spatial, volume, fadeInSeconds);
        }

        /// <summary>这次播放当前是否在出声。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>正在播放时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool IsPlaying(AudioHandle handle)
        {
            return CurrentOrThrow.IsPlaying(handle);
        }

        /// <summary>这次播放是否处于暂停状态。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>已暂停时返回 true。</returns>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static bool IsPaused(AudioHandle handle)
        {
            return CurrentOrThrow.IsPaused(handle);
        }

        /// <summary>暂停一次播放。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void Pause(AudioHandle handle)
        {
            CurrentOrThrow.Pause(handle);
        }

        /// <summary>恢复一次播放。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void Resume(AudioHandle handle)
        {
            CurrentOrThrow.Resume(handle);
        }

        /// <summary>停止一次播放并归还资源引用。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void Stop(AudioHandle handle, float fadeOutSeconds = 0f)
        {
            CurrentOrThrow.Stop(handle, fadeOutSeconds);
        }

        /// <summary>直接设置一次播放的目标音量，会取消正在进行的淡入淡出。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="volume">音量，0 到 1。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetVolume(AudioHandle handle, float volume)
        {
            CurrentOrThrow.SetVolume(handle, volume);
        }

        /// <summary>从当前音量平滑过渡到目标音量。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="volume">目标音量，0 到 1。</param>
        /// <param name="durationSeconds">过渡时长，单位秒。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void FadeTo(AudioHandle handle, float volume, float durationSeconds)
        {
            CurrentOrThrow.FadeTo(handle, volume, durationSeconds);
        }

        /// <summary>设置一次播放的音高，范围 -3 到 3。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="pitch">音高。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetPitch(AudioHandle handle, float pitch)
        {
            CurrentOrThrow.SetPitch(handle, pitch);
        }

        /// <summary>更新 3D 声源的世界坐标。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="position">新的世界坐标。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetPosition(AudioHandle handle, Vector3 position)
        {
            CurrentOrThrow.SetPosition(handle, position);
        }

        /// <summary>让 3D 声源每拍跟随一个 Transform。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="target">跟随目标，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetFollowTarget(AudioHandle handle, Transform target)
        {
            CurrentOrThrow.SetFollowTarget(handle, target);
        }

        /// <summary>开关一次 3D 播放的遮挡检测。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <param name="enabled">是否参与遮挡检测。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetOcclusion(AudioHandle handle, bool enabled)
        {
            CurrentOrThrow.SetOcclusion(handle, enabled);
        }

        /// <summary>暂停某个声道的全部声源。</summary>
        /// <param name="channel">声道。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void PauseChannel(AudioChannel channel)
        {
            CurrentOrThrow.PauseChannel(channel);
        }

        /// <summary>恢复某个声道的全部声源。</summary>
        /// <param name="channel">声道。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void ResumeChannel(AudioChannel channel)
        {
            CurrentOrThrow.ResumeChannel(channel);
        }

        /// <summary>停止某个声道的全部声源并归还资源引用。</summary>
        /// <param name="channel">声道。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void StopChannel(AudioChannel channel, float fadeOutSeconds = 0f)
        {
            CurrentOrThrow.StopChannel(channel, fadeOutSeconds);
        }

        /// <summary>暂停全部声源。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void PauseAll()
        {
            CurrentOrThrow.PauseAll();
        }

        /// <summary>恢复全部声源。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void ResumeAll()
        {
            CurrentOrThrow.ResumeAll();
        }

        /// <summary>停止全部声源并归还资源引用。</summary>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void StopAll(float fadeOutSeconds = 0f)
        {
            CurrentOrThrow.StopAll(fadeOutSeconds);
        }

        /// <summary>指定遮挡检测使用的监听者。</summary>
        /// <param name="listener">监听者 Transform，可为 null。</param>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        public static void SetListener(Transform listener)
        {
            CurrentOrThrow.SetListener(listener);
        }

        /// <summary>
        /// 装入音频服务。只由 <c>UnityRuntimeBootstrap</c> 在安装 Unity 运行时期间调用一次，
        /// 业务代码不调用。同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">音频服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IAudioService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("音频服务已初始化，先关闭已安装的 Unity 运行时。");
            }

            _service = service;
        }

        /// <summary>卸下音频服务。只清引用，不释放实例；未初始化时是空操作。</summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">Unity 运行时还没安装。</exception>
        private static IAudioService CurrentOrThrow
        {
            get
            {
                IAudioService service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "音频服务未初始化：先让 UnityRuntimeBootstrap 安装 Unity 运行时。");
                }

                return service;
            }
        }
    }
}
