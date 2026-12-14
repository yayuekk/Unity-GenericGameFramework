using System;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// Unity 资源模块的配置，位于 Unity 层。由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，
    /// <see cref="ResourceModule"/> 构造时复制其中的值，之后修改本对象不影响已经存在的模块。
    /// <para>
    /// 职责：描述预制体实例池的上限、缓存空闲清空时间、池整体回收时间和普通资源的延迟卸载窗口。
    /// 资源本身的加载由引用计数决定，这里只决定「引用归零后还保留多久」。
    /// </para>
    /// <para>
    /// 寿命与分配：一个引用对象，启动期分配一次，属于启动期长生命；模块只读其中的值。
    /// </para>
    /// <para>线程：构造完成后只读；只在 Unity 主线程使用。</para>
    /// </summary>
    public sealed class ResourceOptions
    {
        /// <summary>
        /// 默认配置：每个预制体最多缓存 64 个实例，实例空闲 60 秒清空缓存，缓存数组初始容量 0，
        /// 普通资源引用归零后保留 30 秒，预制体池整体空闲 120 秒后销毁。
        /// </summary>
        public static readonly ResourceOptions Default = new ResourceOptions();

        /// <summary>
        /// 创建资源模块配置。所有参数在构造期校验，非法值直接抛异常。
        /// </summary>
        /// <param name="maxInstancesPerPrefab">
        /// 单个预制体池的缓存上限。借出的实例不计入；-1 表示无限大。默认 64。
        /// 超出上限归还的实例会被对象池直接销毁。
        /// </param>
        /// <param name="instanceIdleClearSeconds">
        /// 池的引用计数从大于 0 减到 0 之后，等待多少秒自动清空实例缓存。默认 60 秒；
        /// -1 表示关闭空闲清空，0 表示下一次 Tick 就清空。
        /// </param>
        /// <param name="initialInstanceCapacity">实例池缓存数组的初始槽位数量，必须大于等于 0。默认 0。</param>
        /// <param name="unusedUnloadSeconds">
        /// 普通资源（材质、贴图、音频、文本等）引用计数归零后保留多少秒再卸载。默认 30 秒；
        /// -1 表示一直保留到 <see cref="IResourceService.TrimUnused"/> 或模块关闭，0 表示立刻卸载。
        /// 预制体有实例池时不受这个值影响，按 <paramref name="poolUnusedUnloadSeconds"/> 回收。
        /// </param>
        /// <param name="poolUnusedUnloadSeconds">
        /// 预制体实例池整体空闲多少秒后销毁。条件是池的引用计数为 0、没有借出的实例，并且距离最后一次
        /// 归还已经超过这个秒数。默认 120 秒；-1 表示不自动销毁池，0 表示引用归零后下一次 Tick 就销毁。
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="maxInstancesPerPrefab"/> 小于 -1，<paramref name="initialInstanceCapacity"/> 小于 0，
        /// 或任一秒数是 NaN、无穷大或小于 -1。
        /// </exception>
        public ResourceOptions(
            int maxInstancesPerPrefab = 64,
            double instanceIdleClearSeconds = 60d,
            int initialInstanceCapacity = 0,
            double unusedUnloadSeconds = 30d,
            double poolUnusedUnloadSeconds = 120d)
        {
            if (maxInstancesPerPrefab < -1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxInstancesPerPrefab),
                    "实例缓存上限必须是 -1 或大于等于 0。");
            }

            ValidateSeconds(instanceIdleClearSeconds, nameof(instanceIdleClearSeconds), "实例空闲清空秒数");
            ValidateSeconds(unusedUnloadSeconds, nameof(unusedUnloadSeconds), "资源延迟卸载秒数");
            ValidateSeconds(poolUnusedUnloadSeconds, nameof(poolUnusedUnloadSeconds), "实例池回收秒数");

            if (initialInstanceCapacity < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(initialInstanceCapacity),
                    "实例池初始容量必须大于等于 0。");
            }

            MaxInstancesPerPrefab = maxInstancesPerPrefab;
            InstanceIdleClearSeconds = instanceIdleClearSeconds;
            InitialInstanceCapacity = initialInstanceCapacity;
            UnusedUnloadSeconds = unusedUnloadSeconds;
            PoolUnusedUnloadSeconds = poolUnusedUnloadSeconds;
        }

        /// <summary>单个预制体池的缓存上限；-1 表示无限大。借出的实例不计入。</summary>
        public int MaxInstancesPerPrefab { get; }

        /// <summary>池的引用计数减到 0 后等待多少秒清空实例缓存；-1 表示关闭。</summary>
        public double InstanceIdleClearSeconds { get; }

        /// <summary>实例池缓存数组的初始槽位数量。</summary>
        public int InitialInstanceCapacity { get; }

        /// <summary>普通资源引用计数归零后保留多少秒再卸载；-1 表示不按时间自动卸载。</summary>
        public double UnusedUnloadSeconds { get; }

        /// <summary>预制体实例池整体空闲多少秒后销毁；-1 表示不自动销毁池。</summary>
        public double PoolUnusedUnloadSeconds { get; }

        /// <summary>
        /// 校验秒数配置：必须是 -1、0 或正数，不接受 NaN 和无穷大。
        /// </summary>
        /// <param name="value">待校验的秒数。</param>
        /// <param name="parameterName">参数名，非空时用来构造异常信息。</param>
        /// <param name="description">中文描述，用于异常信息。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> 不合法。</exception>
        private static void ValidateSeconds(double value, string parameterName, string description)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < -1d)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    description + "必须是 -1 或大于等于 0。");
            }
        }
    }
}
