using System;

namespace GameFramework.Pool
{
    /// <summary>
    /// 单个对象池的配置，位于 Core。由调用方在注册池时创建一次，<see cref="PoolManager"/> 在创建池时复制其中的值，
    /// 之后修改本对象不会影响已经存在的池；运行期调整上限用 <see cref="ObjectPool{T}.MaxSize"/> 或
    /// <see cref="PoolManager.SetMaxSize"/>。
    /// <para>
    /// 分配：本身是一个引用对象，只在注册池或自动创建池的冷路径分配一次，之后一直由创建它的池复制使用。
    /// </para>
    /// <para>线程：构造完成后只读；只在主拍传给池管理器。</para>
    /// </summary>
    public sealed class PoolOptions
    {
        /// <summary>
        /// 创建对象池配置。所有参数在构造期校验，非法值直接抛异常，避免运行到热路径才失败。
        /// </summary>
        /// <param name="maxSize">
        /// 缓存对象上限。大于等于 0 时，缓存达到上限后归还的对象会被销毁；-1 表示无限大。
        /// 默认 -1。借出的对象不计入这个上限。
        /// </param>
        /// <param name="idleClearSeconds">
        /// 引用计数从大于 0 减到 0 之后，等待多少秒自动清空缓存。-1 表示关闭空闲自动清空；0 表示下一次 Tick
        /// 就清空。默认 30 秒。池创建后从未被借出过时，即使计数一直是 0 也不会自动清空。
        /// </param>
        /// <param name="initialCapacity">缓存数组的初始槽位数量，必须大于等于 0。默认 0，第一次归还或预热时再分配。</param>
        /// <param name="name">诊断用名称，可为 null。存在 <see cref="PoolInfo.Name"/> 里，方便 Unity 资源池区分不同资源。</param>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="maxSize"/> 小于 -1，<paramref name="initialCapacity"/> 小于 0，或
        /// <paramref name="idleClearSeconds"/> 是 NaN、无穷大或小于 -1。
        /// </exception>
        public PoolOptions(
            int maxSize = -1,
            double idleClearSeconds = 30d,
            int initialCapacity = 0,
            string? name = null)
        {
            if (maxSize < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxSize), "对象池上限必须是 -1 或大于等于 0。");
            }

            if (double.IsNaN(idleClearSeconds) || double.IsInfinity(idleClearSeconds) || idleClearSeconds < -1d)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(idleClearSeconds),
                    "空闲清空秒数必须是 -1 或大于等于 0。");
            }

            if (initialCapacity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(initialCapacity), "初始容量必须大于等于 0。");
            }

            MaxSize = maxSize;
            IdleClearSeconds = idleClearSeconds;
            InitialCapacity = initialCapacity;
            Name = name;
        }

        /// <summary>缓存对象上限；-1 表示无限大。借出的对象不计入这个上限。</summary>
        public int MaxSize { get; }

        /// <summary>引用计数减到 0 后等待多少秒自动清空缓存；-1 表示关闭。</summary>
        public double IdleClearSeconds { get; }

        /// <summary>缓存数组的初始槽位数量。第一次归还或预热超出时按倍数增长。</summary>
        public int InitialCapacity { get; }

        /// <summary>诊断用名称，可为 null。只用于信息快照，不参与键的比较。</summary>
        public string? Name { get; }
    }
}
