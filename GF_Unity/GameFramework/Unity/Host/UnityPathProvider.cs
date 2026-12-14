using GameFramework.Runtime.Host;
using UnityEngine;

namespace GameFramework.Unity.Host
{
    /// <summary>
    /// Unity 路径端口，位于 Unity 层。把 <c>Application</c> 的三个目录暴露给 Runtime，
    /// 后续文件、缓存和存档模块不需要直接引用 <c>UnityEngine</c>。
    /// <para>
    /// 层：Unity 宿主实现。路径字符串在构造时一次取出，之后只读。
    /// </para>
    /// <para>
    /// 寿命：由 <see cref="UnityRuntimeBootstrap"/> 在启动期创建，三个 <c>string</c> 属于启动期长生命分配；
    /// 目录由 Unity 保证，本类型不创建。
    /// </para>
    /// <para>
    /// 线程：只读属性，任意线程可调用，不分配。Unity 的路径 API 只在构造时读一次。
    /// </para>
    /// </summary>
    public sealed class UnityPathProvider : IPathProvider
    {
        /// <summary>可写且跨启动保留的目录，构造时取 <c>Application.persistentDataPath</c>。</summary>
        private readonly string _persistentDataPath;

        /// <summary>只读资源目录，构造时取 <c>Application.streamingAssetsPath</c>。</summary>
        private readonly string _streamingAssetsPath;

        /// <summary>临时目录，构造时取 <c>Application.temporaryCachePath</c>。</summary>
        private readonly string _temporaryCachePath;

        /// <summary>
        /// 读取三个目录。构造属于启动期分配，必须在 Unity 主线程调用。
        /// </summary>
        public UnityPathProvider()
        {
            _persistentDataPath = Application.persistentDataPath;
            _streamingAssetsPath = Application.streamingAssetsPath;
            _temporaryCachePath = Application.temporaryCachePath;
        }

        /// <summary>可写且跨启动保留的目录。</summary>
        public string PersistentDataPath
        {
            get { return _persistentDataPath; }
        }

        /// <summary>只读资源目录。</summary>
        public string StreamingAssetsPath
        {
            get { return _streamingAssetsPath; }
        }

        /// <summary>临时目录。</summary>
        public string TemporaryCachePath
        {
            get { return _temporaryCachePath; }
        }
    }
}
