using System;
using UnityEngine;

namespace GameFramework.Unity.Audio
{
    /// <summary>
    /// Unity 音频服务接口，位于 Unity 层。业务和 Lua 通过静态类 <see cref="AudioService"/> 播放、暂停、恢复和
    /// 停止背景音乐与音效，设置 2D / 3D 空间位置、淡入淡出和分组音量，不直接创建 <c>AudioSource</c>，
    /// 也不自己加载音频资源。
    /// <para>
    /// 职责：按资源键异步加载 <c>AudioClip</c>，在声道声源槽位或背景音乐分组的声源上播放；同一音效可以
    /// 同时播放多份，槽位用完后按轮转策略抢占。3D 声源支持距离衰减和障碍物遮挡（遮挡时降低音量并加低通）。
    /// 音频资源的引用计数沿用 <see cref="Resource.IResourceService"/>，播放结束或停止时自动归还。
    /// </para>
    /// <para>
    /// 凭证：<see cref="AudioHandle"/> 指向一次具体播放，用来暂停、恢复、停止、淡入淡出和改位置；
    /// <see cref="AudioMusicGroup"/> 指向一个背景音乐分组。凭证都是值类型，槽位复用后自动失效。
    /// </para>
    /// <para>
    /// 线程：所有成员只在 Unity 主线程调用。<see cref="Play"/>、<see cref="PlayAt"/>、<see cref="PlayMusic"/>
    /// 会发起异步加载，属于冷路径；音量调整、暂停、停止、位置更新和每拍推进不分配。
    /// </para>
    /// </summary>
    public interface IAudioService
    {
        /// <summary>总音量，0 到 1。修改后立即作用到所有正在播放的声源，越界值被截断。</summary>
        float MasterVolume { get; set; }

        /// <summary>当前正在播放的声源数量。诊断用，遍历计数，不包含已暂停的声源。</summary>
        int PlayingCount { get; }

        /// <summary>当前有效的背景音乐分组数量。诊断用，遍历计数。</summary>
        int MusicGroupCount { get; }

        /// <summary>读取某个声道的音量，0 到 1。热路径，不分配。</summary>
        /// <param name="channel">声道。</param>
        /// <returns>声道音量；声道越界时返回 0。</returns>
        float GetChannelVolume(AudioChannel channel);

        /// <summary>设置某个声道的音量，0 到 1，越界值被截断，立即作用到该声道正在播放的声源。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        /// <param name="volume">音量，0 到 1；越界值被截断。</param>
        void SetChannelVolume(AudioChannel channel, float volume);

        /// <summary>
        /// 创建或读取一个背景音乐分组。同名分组已存在时直接返回现有凭证，不改变它的音量；
        /// 分组达到容量上限时返回 <see cref="AudioMusicGroup.Invalid"/> 并写 Warning。属于冷路径。
        /// </summary>
        /// <param name="name">分组名，不得为 null 或空字符串；按区分大小写比较。</param>
        /// <param name="volume">分组音量，0 到 1，越界值被截断；已存在时忽略。</param>
        /// <returns>分组凭证；创建失败时返回无效凭证。</returns>
        AudioMusicGroup CreateMusicGroup(string name, float volume = 1f);

        /// <summary>
        /// 销毁背景音乐分组，停止它的全部声源并归还资源引用。分组名会立即从查找表移除，
        /// 传入的凭证立即失效；还有声源在淡出时，该分组下标要等淡出结束才能被新分组复用。
        /// </summary>
        /// <param name="group">分组凭证。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        /// <returns>分组存在并被销毁时返回 true；凭证无效时返回 false。</returns>
        bool DestroyMusicGroup(AudioMusicGroup group, float fadeOutSeconds = 0f);

        /// <summary>按名字查找背景音乐分组。属于冷路径。</summary>
        /// <param name="name">分组名，可为 null。</param>
        /// <param name="group">找到时写入分组凭证，否则写入无效凭证。</param>
        /// <returns>分组成立时返回 true。</returns>
        bool TryGetMusicGroup(string name, out AudioMusicGroup group);

        /// <summary>读取背景音乐分组音量，0 到 1。热路径，不分配。</summary>
        /// <param name="group">分组凭证。</param>
        /// <returns>分组音量；凭证无效时返回 0。</returns>
        float GetMusicGroupVolume(AudioMusicGroup group);

        /// <summary>设置背景音乐分组音量，0 到 1，越界值被截断，立即作用到该分组正在播放的声源。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        /// <param name="volume">音量，0 到 1。</param>
        void SetMusicGroupVolume(AudioMusicGroup group, float volume);

        /// <summary>
        /// 在背景音乐分组里播放一段音乐。分组同一时刻只有一个「当前曲目」，新曲目会淡入，
        /// 旧曲目按同样的淡入时长淡出，实现交叉淡化；循环由参数决定。资源已加载时同拍播放。
        /// </summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="group">分组凭证，无效时只写 Warning 并返回无效凭证。</param>
        /// <param name="volume">曲目音量，0 到 1，越界值被截断；默认 1。</param>
        /// <param name="loop">是否循环播放；默认 true。</param>
        /// <param name="fadeInSeconds">淡入秒数，同时作为旧曲目的淡出秒数；0 表示立即切换。</param>
        /// <returns>这次播放的凭证；参数非法或分组无效时返回无效凭证。</returns>
        AudioHandle PlayMusic(string clipKey, AudioMusicGroup group, float volume = 1f, bool loop = true, float fadeInSeconds = 0f);

        /// <summary>
        /// 按分组名在背景音乐分组里播放，分组不存在时先创建（容量足够时）。语义与
        /// <see cref="PlayMusic(string, AudioMusicGroup, float, bool, float)"/> 相同。
        /// </summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="groupName">分组名，不得为 null 或空字符串。</param>
        /// <param name="volume">曲目音量，0 到 1。</param>
        /// <param name="loop">是否循环播放。</param>
        /// <param name="fadeInSeconds">淡入和旧曲目淡出秒数。</param>
        /// <returns>这次播放的凭证；创建分组或参数失败时返回无效凭证。</returns>
        AudioHandle PlayMusic(string clipKey, string groupName, float volume = 1f, bool loop = true, float fadeInSeconds = 0f);

        /// <summary>停止背景音乐分组的全部声源并归还资源引用。分组本身保留，可以继续播放下一首。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        void StopMusic(AudioMusicGroup group, float fadeOutSeconds = 0f);

        /// <summary>按分组名停止背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        void StopMusic(string groupName, float fadeOutSeconds = 0f);

        /// <summary>暂停背景音乐分组的全部声源，保留播放进度和音量。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        void PauseMusic(AudioMusicGroup group);

        /// <summary>按分组名暂停背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        void PauseMusic(string groupName);

        /// <summary>恢复背景音乐分组的全部声源。</summary>
        /// <param name="group">分组凭证，无效时是空操作。</param>
        void ResumeMusic(AudioMusicGroup group);

        /// <summary>按分组名恢复背景音乐。</summary>
        /// <param name="groupName">分组名，可为 null。</param>
        void ResumeMusic(string groupName);

        /// <summary>
        /// 异步加载音频并以 2D 方式在指定声道播放。资源已经加载时同拍播放；声道声源都在忙时抢占最早
        /// 使用的那个。加载失败只写日志，不抛异常。
        /// </summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="channel">播放声道，越界时只写 Warning。</param>
        /// <param name="volume">单次播放音量，0 到 1，越界值被截断；默认 1。</param>
        /// <param name="loop">是否循环播放；循环音频用 <see cref="Stop"/> 停止。</param>
        /// <param name="fadeInSeconds">淡入秒数，0 表示立即达到目标音量。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        AudioHandle Play(string clipKey, AudioChannel channel, float volume = 1f, bool loop = false, float fadeInSeconds = 0f);

        /// <summary>
        /// 在指定世界坐标以 3D 方式播放。声源从这里开始，可以用 <see cref="SetPosition"/> 或
        /// <see cref="SetFollowTarget"/> 继续移动；距离衰减和遮挡由 <paramref name="spatial"/> 决定。
        /// </summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="position">世界坐标，单位米。</param>
        /// <param name="channel">播放声道，越界时只写 Warning。</param>
        /// <param name="spatial">3D 空间参数，由调用方构造并校验。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数，0 表示立即达到目标音量。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        AudioHandle PlayAt(string clipKey, Vector3 position, AudioChannel channel, AudioSpatialSettings spatial, float volume = 1f, float fadeInSeconds = 0f);

        /// <summary>
        /// 在 3D 方式下播放并跟随一个 Transform。声源位置每拍同步到目标位置；目标销毁后停在最后位置。
        /// </summary>
        /// <param name="clipKey">音频资源键，不得为 null 或空字符串。</param>
        /// <param name="target">跟随目标，不得为 null；调用方保留所有权，音频模块只读它的位置。</param>
        /// <param name="channel">播放声道，越界时只写 Warning。</param>
        /// <param name="spatial">3D 空间参数，由调用方构造并校验。</param>
        /// <param name="volume">单次播放音量，0 到 1。</param>
        /// <param name="fadeInSeconds">淡入秒数，0 表示立即达到目标音量。</param>
        /// <returns>这次播放的凭证；参数非法时返回无效凭证。</returns>
        AudioHandle PlayFollow(string clipKey, Transform target, AudioChannel channel, AudioSpatialSettings spatial, float volume = 1f, float fadeInSeconds = 0f);

        /// <summary>这次播放当前是否在出声。已暂停、已经结束或凭证失效时返回 false。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>正在播放时返回 true。</returns>
        bool IsPlaying(AudioHandle handle);

        /// <summary>这次播放是否处于暂停状态。凭证失效时返回 false。</summary>
        /// <param name="handle">播放凭证。</param>
        /// <returns>已暂停时返回 true。</returns>
        bool IsPaused(AudioHandle handle);

        /// <summary>暂停一次播放，保留播放进度和音量。重复暂停是空操作。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        void Pause(AudioHandle handle);

        /// <summary>恢复一次播放，从暂停的位置继续。重复恢复是空操作。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        void Resume(AudioHandle handle);

        /// <summary>停止一次播放并归还音频资源引用。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止；淡出期间凭证仍然有效，可以再调 <see cref="Stop"/> 加速。</param>
        void Stop(AudioHandle handle, float fadeOutSeconds = 0f);

        /// <summary>直接设置一次播放的目标音量，会取消正在进行的淡入淡出。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="volume">音量，0 到 1，越界值被截断。</param>
        void SetVolume(AudioHandle handle, float volume);

        /// <summary>
        /// 从当前音量平滑过渡到目标音量，会取消正在进行的淡入淡出；时长小于等于 0 时等价于
        /// <see cref="SetVolume"/>。
        /// </summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="volume">目标音量，0 到 1，越界值被截断。</param>
        /// <param name="durationSeconds">过渡时长，单位秒。</param>
        void FadeTo(AudioHandle handle, float volume, float durationSeconds);

        /// <summary>设置一次播放的音高，负数可以产生反向音高效果，范围 -3 到 3。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="pitch">音高，越界值被截断。</param>
        void SetPitch(AudioHandle handle, float pitch);

        /// <summary>更新 3D 声源的世界坐标，并取消跟随目标；2D 声源调用是空操作。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="position">新的世界坐标。</param>
        void SetPosition(AudioHandle handle, Vector3 position);

        /// <summary>让 3D 声源每拍跟随一个 Transform，并取消固定坐标；2D 声源调用是空操作。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="target">跟随目标，可为 null；null 表示停在当前位置。</param>
        void SetFollowTarget(AudioHandle handle, Transform target);

        /// <summary>开关一次 3D 播放的遮挡检测。关闭时立即恢复满音量和关闭低通；2D 声源调用是空操作。</summary>
        /// <param name="handle">播放凭证，失效时是空操作。</param>
        /// <param name="enabled">是否参与障碍物遮挡检测。</param>
        void SetOcclusion(AudioHandle handle, bool enabled);

        /// <summary>暂停某个声道的全部声源，包含该声道上的背景音乐分组声源。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        void PauseChannel(AudioChannel channel);

        /// <summary>恢复某个声道的全部声源。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        void ResumeChannel(AudioChannel channel);

        /// <summary>停止某个声道的全部声源并归还音频资源引用，包含该声道上的背景音乐分组声源。</summary>
        /// <param name="channel">声道，越界时是空操作。</param>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        void StopChannel(AudioChannel channel, float fadeOutSeconds = 0f);

        /// <summary>暂停全部声源。</summary>
        void PauseAll();

        /// <summary>恢复全部声源。</summary>
        void ResumeAll();

        /// <summary>停止全部声源并归还音频资源引用。</summary>
        /// <param name="fadeOutSeconds">淡出秒数，0 表示立即停止。</param>
        void StopAll(float fadeOutSeconds = 0f);

        /// <summary>
        /// 指定遮挡检测使用的监听者。默认在构造时查找场景里的 <c>AudioListener</c>；找不到时每拍再尝试一次。
        /// </summary>
        /// <param name="listener">监听者 Transform，可为 null；null 表示回到自动查找。</param>
        void SetListener(Transform listener);
    }
}
