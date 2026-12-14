using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using GameFramework.Logging;

namespace GameFramework.Pool
{
    /// <summary>
    /// 对象池管理器，位于 Core。按 <see cref="PoolKey"/> 注册和查找池，取对象时找不到池会自动创建，
    /// 归还对象时找不到池也会自动创建；每拍推进空闲自动清空和分帧预热。一个进程可以有多个实例，
    /// 由宿主或 Runtime 组合根持有，不做静态单例。
    /// <para>
    /// 自动化行为：
    /// 1. <see cref="Rent{T}(int)"/> / <see cref="Return{T}(T,int)"/> 遇到未注册的键时用默认生命周期自动建池；
    /// 2. 池的引用计数从大于 0 减到 0 后，经过池配置的秒数自动清空缓存，创建后从未使用不会清空；
    /// 3. 归还时缓存超过 <see cref="PoolOptions.MaxSize"/> 就销毁对象，-1 表示无限大；
    /// 4. <see cref="SchedulePrewarm{T}"/> 把预热目标排进队列，每拍按数量和毫秒预算推进，预算系数来自
    ///    <see cref="IPoolBudgetProvider"/>，压力越高每拍创建越少；<see cref="Prewarm{T}"/> 则同步直接预热。
    /// </para>
    /// <para>
    /// 分配：管理器构造时按 <see cref="PoolManagerOptions"/> 一次分配字典、列表、预热队列和 Tick 快照；
    /// 自动建池和首次使用内置集合池时各分配一次池对象和数组。正常的取、还、Tick、信息查询零分配；
    /// 只有工厂失败、回调异常和容量满才写日志。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。IO 线程要取还对象时先切回主拍。池的销毁回调里不得再
    /// 销毁其它池或修改池集合；回调里取还对象是允许的。
    /// </para>
    /// </summary>
    public sealed class PoolManager
    {
        /// <summary>Tick 快照数组为空时第一次分配的长度。只在注册池时使用。</summary>
        private const int FirstTickBufferCapacity = 8;

        /// <summary>管理器配置。构造时复制，之后只读。</summary>
        private readonly PoolManagerOptions _options;

        /// <summary>分帧预热的预算端口，可为 null；null 时每拍按无压力处理。</summary>
        private readonly IPoolBudgetProvider? _budgetProvider;

        /// <summary>自动创建的池共用的默认配置。构造时一次创建，之后只读，不随池数量增长。</summary>
        private readonly PoolOptions _defaultPoolOptions;

        /// <summary>键到池的查找表。自动创建、归还、清空和销毁都走这里。</summary>
        private readonly Dictionary<PoolKey, IPool> _pools;

        /// <summary>按创建顺序保存全部池，用于 Tick 和诊断拷贝。销毁时线性移除，属于冷路径。</summary>
        private readonly List<IPool> _poolList;

        /// <summary>等待分帧预热的池键队列。同一个键最多在队列里出现一次。</summary>
        private readonly Queue<PoolKey> _prewarmQueue;

        /// <summary>已经排进预热队列的键，用来去重。出队或取消时移除。</summary>
        private readonly HashSet<PoolKey> _queuedPrewarmKeys;

        /// <summary>批量销毁时收集键的复用缓冲。只在 <see cref="DestroyAll"/> 里使用。</summary>
        private readonly List<PoolKey> _destroyBuffer;

        /// <summary>Tick 时拷贝池列表的快照，避免回调修改池集合影响遍历。注册新池时扩容。</summary>
        private IPool[] _tickBuffer;

        /// <summary>管理器累计时钟秒数，只由 <see cref="Tick"/> 推进。</summary>
        private double _totalSeconds;

        /// <summary>最近一次 Tick 使用的预算系数，默认无压力。</summary>
        private float _lastBudgetFactor = 1f;

        /// <summary>最近一次 Tick 实际创建的预热对象数量。</summary>
        private int _lastPrewarmCount;

        /// <summary>累计创建的分帧预热对象数量。</summary>
        private long _totalPrewarmCreated;

        /// <summary>预算端口抛异常的累计次数。</summary>
        private int _budgetFailureCount;

        /// <summary>管理器是否已经关闭。</summary>
        private bool _isShutdown;

        /// <summary>
        /// 创建对象池管理器。构造属于启动期分配，之后 Tick 和取还不分配。
        /// </summary>
        /// <param name="options">管理器配置，可为 null；null 时使用默认配置。</param>
        /// <param name="budgetProvider">
        /// 分帧预热预算端口，可为 null；null 时每拍按 1 处理。Runtime 组合根注入性能模块适配器，
        /// 服务器和自检可以注入固定值。本管理器不释放端口实例。
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> 里的值不合法。</exception>
        public PoolManager(PoolManagerOptions? options = null, IPoolBudgetProvider? budgetProvider = null)
        {
            _options = options ?? new PoolManagerOptions();
            _budgetProvider = budgetProvider;
            _defaultPoolOptions = new PoolOptions(
                _options.DefaultMaxSize,
                _options.DefaultIdleClearSeconds,
                _options.DefaultInitialCapacity);

            int initialCapacity = _options.InitialPoolCapacity;
            _pools = new Dictionary<PoolKey, IPool>(initialCapacity);
            _poolList = new List<IPool>(initialCapacity);
            _prewarmQueue = new Queue<PoolKey>(_options.PrewarmQueueCapacity);
            _queuedPrewarmKeys = new HashSet<PoolKey>(_options.PrewarmQueueCapacity);
            _destroyBuffer = new List<PoolKey>(initialCapacity);
            _tickBuffer = new IPool[Math.Max(FirstTickBufferCapacity, initialCapacity)];
        }

        /// <summary>管理器配置。构造时复制，之后只读。</summary>
        public PoolManagerOptions Options
        {
            get { return _options; }
        }

        /// <summary>当前存在的池数量，不含已经销毁的。</summary>
        public int PoolCount
        {
            get { return _pools.Count; }
        }

        /// <summary>管理器累计时钟秒数，由 <see cref="Tick"/> 累加有效增量。</summary>
        public double TotalSeconds
        {
            get { return _totalSeconds; }
        }

        /// <summary>最近一次 Tick 使用的预算系数，0 到 1 之间；端口异常时按 1 处理。</summary>
        public float BudgetFactor
        {
            get { return _lastBudgetFactor; }
        }

        /// <summary>等待分帧预热的池数量。</summary>
        public int PrewarmQueueCount
        {
            get { return _prewarmQueue.Count; }
        }

        /// <summary>最近一次 Tick 实际创建的分帧预热对象数量。</summary>
        public int LastPrewarmCount
        {
            get { return _lastPrewarmCount; }
        }

        /// <summary>累计创建的分帧预热对象数量。</summary>
        public long TotalPrewarmCreated
        {
            get { return _totalPrewarmCreated; }
        }

        /// <summary>预算端口抛异常的累计次数；非 0 说明预热预算可能不可信。</summary>
        public int BudgetFailureCount
        {
            get { return _budgetFailureCount; }
        }

        /// <summary>管理器是否已经关闭。关闭后 Tick 是空操作，取对象抛异常，归还只写警告。</summary>
        public bool IsShutdown
        {
            get { return _isShutdown; }
        }

        /// <summary>
        /// 注册一个对象池。属于冷路径，不分配；键已存在、池数量达到上限或管理器已关闭时返回 false 并写 Warning。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">同一类型下的变体编号，默认池使用 0。</param>
        /// <param name="lifecycle">工厂和生命周期回调，工厂不得为 null。委托由调用方创建，本管理器不释放委托目标。</param>
        /// <param name="options">池配置，可为 null；null 时使用管理器的默认值。</param>
        /// <returns>注册成功返回 true；已存在同键池、达到池数量上限或已关闭返回 false。</returns>
        /// <exception cref="ArgumentException"><paramref name="lifecycle"/> 没有工厂。</exception>
        public bool Register<T>(int variant, in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
            where T : class
        {
            if (_isShutdown)
            {
                this.Warning("对象池管理器已关闭，新的注册被忽略。");
                return false;
            }

            if (lifecycle.Create == null)
            {
                throw new ArgumentException("对象池生命周期必须提供创建工厂。", nameof(lifecycle));
            }

            PoolKey key = PoolKey.For<T>(variant);
            if (_pools.ContainsKey(key))
            {
                this.Warning("对象池已经注册，重复注册被忽略：{0}", key);
                return false;
            }

            if (ReachedPoolLimit())
            {
                this.Warning("对象池数量已达到上限，新的注册被忽略：{0}", key);
                return false;
            }

            CreatePool(key, in lifecycle, options);
            return true;
        }

        /// <summary>
        /// 用默认变体 0 注册一个对象池。属于冷路径，不分配；语义与带变体的重载一致。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="lifecycle">工厂和生命周期回调，工厂不得为 null。</param>
        /// <param name="options">池配置，可为 null。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="ArgumentException"><paramref name="lifecycle"/> 没有工厂。</exception>
        public bool Register<T>(in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
            where T : class
        {
            return Register(0, in lifecycle, options);
        }

        /// <summary>
        /// 取指定类型的池，没有时按默认生命周期自动创建并注册。属于冷路径；之后可以反复使用返回的池。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>已存在的池，或新创建的池。实例由本管理器持有，调用方不释放。</returns>
        /// <exception cref="InvalidOperationException">
        /// 管理器已关闭、自动创建被关闭、池数量达到上限，或类型没有无参构造且没有注册工厂。
        /// </exception>
        public ObjectPool<T> GetOrCreatePool<T>(int variant = 0)
            where T : class
        {
            ThrowIfShutdown();

            PoolKey key = PoolKey.For<T>(variant);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                return (ObjectPool<T>)existing;
            }

            if (!_options.AutoCreatePools)
            {
                throw new InvalidOperationException(
                    "对象池未注册且自动创建已关闭：" + key + "；先调用 PoolManager.Register。");
            }

            PoolItemLifecycle<T> lifecycle = PoolItemLifecycle<T>.Default;
            return (ObjectPool<T>)CreatePool(key, in lifecycle, null);
        }

        /// <summary>
        /// 从指定池取一个对象，池不存在时自动创建。热路径，正常路径零分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>可用的对象，用完通过 <see cref="Return{T}(T,int)"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">自动创建被关闭、池数量达到上限或类型没有工厂。</exception>
        public T Rent<T>(int variant = 0)
            where T : class
        {
            return GetOrCreatePool<T>(variant).Rent();
        }

        /// <summary>
        /// 把对象归还到指定池，池不存在时自动创建。直接归还没有借出记录的对象也允许，会作为缓存保留。
        /// 热路径，正常路径零分配。容器已关闭或自动创建被关闭时只写 Warning，对象不再被池保留。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="item">要归还的对象，不得为 null。归还后调用方不得再使用它。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 null。</exception>
        public void Return<T>(T item, int variant = 0)
            where T : class
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (_isShutdown)
            {
                this.Warning("对象池管理器已关闭，归还的对象被丢弃。");
                return;
            }

            PoolKey key = PoolKey.For<T>(variant);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                ((ObjectPool<T>)existing).Return(item);
                return;
            }

            if (!_options.AutoCreatePools)
            {
                this.Warning("对象池未注册且自动创建已关闭，归还的对象被丢弃：{0}", key);
                return;
            }

            PoolItemLifecycle<T> lifecycle = PoolItemLifecycle<T>.Default;
            ObjectPool<T> pool = (ObjectPool<T>)CreatePool(key, in lifecycle, null);
            pool.Return(item);
        }

        /// <summary>
        /// 直接预热指定池到目标缓存数量，同步创建完成。属于冷路径，可能一次创建大量对象。
        /// 池不存在时自动创建；池数量达到上限或自动创建被关闭时抛异常。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限按上限截断。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>本次实际创建的对象数量。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetCount"/> 小于 0。</exception>
        public int Prewarm<T>(int targetCount, int variant = 0)
            where T : class
        {
            return GetOrCreatePool<T>(variant).Prewarm(targetCount);
        }

        /// <summary>
        /// 安排分帧预热指定池到目标缓存数量。池不存在时自动创建；同一个池最多在队列里出现一次。
        /// 属于冷路径，不分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限按上限截断。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>已经排进队列或已经在队列里返回 true；目标已满足、队列满或已关闭返回 false。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetCount"/> 小于 0。</exception>
        public bool SchedulePrewarm<T>(int targetCount, int variant = 0)
            where T : class
        {
            ObjectPool<T> pool = GetOrCreatePool<T>(variant);
            return SchedulePrewarmCore(pool, targetCount);
        }

        /// <summary>
        /// 按池键安排分帧预热。池不存在时返回 false；语义与泛型重载一致。属于冷路径，不分配。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限按上限截断。</param>
        /// <returns>已经排进队列或已经在队列里返回 true。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetCount"/> 小于 0。</exception>
        public bool SchedulePrewarm(PoolKey key, int targetCount)
        {
            if (targetCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetCount), "预热目标必须大于等于 0。");
            }

            if (!key.IsValid || !_pools.TryGetValue(key, out IPool? pool))
            {
                return false;
            }

            return SchedulePrewarmCore(pool, targetCount);
        }

        /// <summary>
        /// 清空指定池的缓存并销毁缓存对象，不移除池；同时取消尚未完成的预热。属于冷路径，可能写日志。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <returns>实际销毁的缓存对象数量；池不存在时返回 0。</returns>
        public int Clear(PoolKey key)
        {
            if (!key.IsValid || !_pools.TryGetValue(key, out IPool? pool))
            {
                return 0;
            }

            return pool.ClearCached();
        }

        /// <summary>清空指定类型默认变体池的缓存。语义与按键清空一致。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>实际销毁的缓存对象数量；池不存在时返回 0。</returns>
        public int Clear<T>(int variant = 0)
            where T : class
        {
            return Clear(PoolKey.For<T>(variant));
        }

        /// <summary>查询指定池的信息快照。主拍调用，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">找到时写入池快照；没找到时写入状态为 None 的空快照。</param>
        /// <returns>找到池时返回 true。</returns>
        public bool TryGetInfo(PoolKey key, out PoolInfo info)
        {
            if (key.IsValid && _pools.TryGetValue(key, out IPool? pool))
            {
                info = pool.GetInfo();
                return true;
            }

            info = CreateMissingInfo(key);
            return false;
        }

        /// <summary>
        /// 取指定池的信息快照；池不存在时返回状态为 <see cref="PoolState.None"/> 的空快照。
        /// 主拍调用，不分配。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <returns>池快照或空快照。</returns>
        public PoolInfo GetInfo(PoolKey key)
        {
            if (key.IsValid && _pools.TryGetValue(key, out IPool? pool))
            {
                return pool.GetInfo();
            }

            return CreateMissingInfo(key);
        }

        /// <summary>
        /// 按创建顺序把所有池的快照拷贝到调用方缓冲区。主拍调用，不分配；目标长度决定最多拷贝多少个。
        /// </summary>
        /// <param name="destination">目标缓冲区，由调用方准备。只写入前 N 个槽位，N 是返回值。</param>
        /// <returns>实际写入的快照数量。</returns>
        public int CopyInfos(Span<PoolInfo> destination)
        {
            int count = Math.Min(destination.Length, _poolList.Count);
            for (int i = 0; i < count; i++)
            {
                destination[i] = _poolList[i].GetInfo();
            }

            return count;
        }

        /// <summary>
        /// 销毁指定池。池里还有借出对象时拒绝销毁并返回 <see cref="PoolDestroyResult.InUse"/>；
        /// 可以先用 <see cref="TryGetInfo"/> 或 <see cref="PoolInfo.CanDestroy"/> 判断。
        /// 成功时清空缓存、调用销毁回调并从管理器移除；属于冷路径。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">写出调用结束后的池快照：拒绝时是当前快照，成功时是销毁后的快照，找不到时是空快照。</param>
        /// <returns>销毁结果。</returns>
        public PoolDestroyResult DestroyPool(PoolKey key, out PoolInfo info)
        {
            if (!key.IsValid || !_pools.TryGetValue(key, out IPool? pool))
            {
                info = CreateMissingInfo(key);
                return PoolDestroyResult.NotFound;
            }

            if (pool.RentedCount > 0)
            {
                info = pool.GetInfo();
                return PoolDestroyResult.InUse;
            }

            _pools.Remove(key);
            _queuedPrewarmKeys.Remove(key);
            for (int i = 0; i < _poolList.Count; i++)
            {
                if (ReferenceEquals(_poolList[i], pool))
                {
                    _poolList.RemoveAt(i);
                    break;
                }
            }

            pool.MarkDestroyed();
            info = pool.GetInfo();
            return PoolDestroyResult.Destroyed;
        }

        /// <summary>
        /// 销毁所有没有借出对象的池。仍有借出对象的池保持不动，等归还后再单独销毁。
        /// 属于冷路径，会调用销毁回调。
        /// </summary>
        /// <returns>实际销毁的池数量。</returns>
        public int DestroyAll()
        {
            _destroyBuffer.Clear();
            for (int i = 0; i < _poolList.Count; i++)
            {
                if (_poolList[i].RentedCount == 0)
                {
                    _destroyBuffer.Add(_poolList[i].Key);
                }
            }

            int destroyed = 0;
            for (int i = 0; i < _destroyBuffer.Count; i++)
            {
                if (DestroyPool(_destroyBuffer[i], out _) == PoolDestroyResult.Destroyed)
                {
                    destroyed++;
                }
            }

            _destroyBuffer.Clear();
            return destroyed;
        }

        /// <summary>
        /// 调整指定池的缓存上限。调低会立即销毁多出的缓存对象，借出的对象不受影响。
        /// 属于冷路径，可能写日志。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <param name="maxSize">新的上限；-1 表示无限大，必须大于等于 -1。</param>
        /// <returns>找到池并设置成功返回 true；池不存在返回 false。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxSize"/> 小于 -1。</exception>
        public bool SetMaxSize(PoolKey key, int maxSize)
        {
            if (!key.IsValid || !_pools.TryGetValue(key, out IPool? pool))
            {
                return false;
            }

            pool.MaxSize = maxSize;
            return true;
        }

        /// <summary>
        /// 推进一拍：先推进所有池的空闲计时和自动清空，再按预算处理分帧预热。
        /// 热路径，正常路径零分配；预算端口异常、工厂失败和回调异常才写日志。
        /// 关闭后是空操作。
        /// </summary>
        /// <param name="deltaSeconds">距离上一拍的秒数；负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            if (_isShutdown)
            {
                return;
            }

            if (!(deltaSeconds > 0d) || double.IsInfinity(deltaSeconds))
            {
                deltaSeconds = 0d;
            }

            _totalSeconds += deltaSeconds;
            _lastBudgetFactor = ReadBudgetFactor();
            TickPools(deltaSeconds);
            ProcessPrewarm(_lastBudgetFactor);
        }

        /// <summary>
        /// 关闭管理器：停止预热、清空所有池的缓存并断开引用，之后的 Tick 是空操作。
        /// 仍被借出的对象不再回到池里，由调用方在关闭前归还。属于冷路径。
        /// </summary>
        public void Shutdown()
        {
            if (_isShutdown)
            {
                return;
            }

            _isShutdown = true;
            _prewarmQueue.Clear();
            _queuedPrewarmKeys.Clear();
            for (int i = 0; i < _poolList.Count; i++)
            {
                _poolList[i].MarkDestroyed();
            }

            _pools.Clear();
            _poolList.Clear();
            _destroyBuffer.Clear();
            _lastPrewarmCount = 0;
        }

        /// <summary>
        /// 内置 List 池取一个空列表。列表已经清空，可直接追加；容量至少是管理器的集合默认容量。
        /// 热路径，正常路径零分配。
        /// </summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <returns>空列表，用完通过 <see cref="ReturnList{T}"/> 归还。</returns>
        public List<T> RentList<T>()
        {
            return GetOrCreateListPool<T>().Rent();
        }

        /// <summary>把列表归还到内置 List 池；归还前清空内容，不改变容量。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <param name="list">要归还的列表，不得为 null。归还后调用方不得再使用它。</param>
        /// <exception cref="ArgumentNullException"><paramref name="list"/> 为 null。</exception>
        public void ReturnList<T>(List<T> list)
        {
            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            GetOrCreateListPool<T>().Return(list);
        }

        /// <summary>内置 Dictionary 池取一个空字典。键和值类型由调用方指定。热路径，正常路径零分配。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <returns>空字典，用完通过 <see cref="ReturnDictionary{TKey,TValue}"/> 归还。</returns>
        public Dictionary<TKey, TValue> RentDictionary<TKey, TValue>()
            where TKey : notnull
        {
            return GetOrCreateDictionaryPool<TKey, TValue>().Rent();
        }

        /// <summary>把字典归还到内置 Dictionary 池；归还前清空内容，保留容量和比较器。热路径，正常路径零分配。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <param name="dictionary">要归还的字典，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="dictionary"/> 为 null。</exception>
        public void ReturnDictionary<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
            where TKey : notnull
        {
            if (dictionary == null)
            {
                throw new ArgumentNullException(nameof(dictionary));
            }

            GetOrCreateDictionaryPool<TKey, TValue>().Return(dictionary);
        }

        /// <summary>内置 HashSet 池取一个空集合。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空集合，用完通过 <see cref="ReturnHashSet{T}"/> 归还。</returns>
        public HashSet<T> RentHashSet<T>()
        {
            return GetOrCreateHashSetPool<T>().Rent();
        }

        /// <summary>把集合归还到内置 HashSet 池；归还前清空内容。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="set">要归还的集合，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="set"/> 为 null。</exception>
        public void ReturnHashSet<T>(HashSet<T> set)
        {
            if (set == null)
            {
                throw new ArgumentNullException(nameof(set));
            }

            GetOrCreateHashSetPool<T>().Return(set);
        }

        /// <summary>内置 Queue 池取一个空队列。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空队列，用完通过 <see cref="ReturnQueue{T}"/> 归还。</returns>
        public Queue<T> RentQueue<T>()
        {
            return GetOrCreateQueuePool<T>().Rent();
        }

        /// <summary>把队列归还到内置 Queue 池；归还前清空内容。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="queue">要归还的队列，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="queue"/> 为 null。</exception>
        public void ReturnQueue<T>(Queue<T> queue)
        {
            if (queue == null)
            {
                throw new ArgumentNullException(nameof(queue));
            }

            GetOrCreateQueuePool<T>().Return(queue);
        }

        /// <summary>内置 Stack 池取一个空栈。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空栈，用完通过 <see cref="ReturnStack{T}"/> 归还。</returns>
        public Stack<T> RentStack<T>()
        {
            return GetOrCreateStackPool<T>().Rent();
        }

        /// <summary>把栈归还到内置 Stack 池；归还前清空内容。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="stack">要归还的栈，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="stack"/> 为 null。</exception>
        public void ReturnStack<T>(Stack<T> stack)
        {
            if (stack == null)
            {
                throw new ArgumentNullException(nameof(stack));
            }

            GetOrCreateStackPool<T>().Return(stack);
        }

        /// <summary>内置 StringBuilder 池取一个空构建器。热路径，正常路径零分配。</summary>
        /// <returns>长度为 0 的构建器，用完通过 <see cref="ReturnStringBuilder"/> 归还。</returns>
        public StringBuilder RentStringBuilder()
        {
            return GetOrCreateStringBuilderPool().Rent();
        }

        /// <summary>把构建器归还到内置 StringBuilder 池；归还前把长度置 0。热路径，正常路径零分配。</summary>
        /// <param name="builder">要归还的构建器，不得为 null。</param>
        /// <exception cref="ArgumentNullException"><paramref name="builder"/> 为 null。</exception>
        public void ReturnStringBuilder(StringBuilder builder)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            GetOrCreateStringBuilderPool().Return(builder);
        }

        /// <summary>
        /// 创建池并加入管理结构。调用方已经检查过重复键和池数量上限；构造失败时不留下半个池。
        /// 属于冷路径，分配一个池对象、缓存数组和必要时的 Tick 快照扩容。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="key">池标识，类型必须与 <typeparamref name="T"/> 一致。</param>
        /// <param name="lifecycle">工厂和生命周期回调。</param>
        /// <param name="options">池配置，可为 null；null 时使用管理器默认值。</param>
        /// <returns>新创建并已注册的池。</returns>
        private IPool CreatePool<T>(PoolKey key, in PoolItemLifecycle<T> lifecycle, PoolOptions? options)
            where T : class
        {
            if (ReachedPoolLimit())
            {
                throw new InvalidOperationException(
                    "对象池数量已达到上限 " + _options.MaxPoolCount + "，不能再创建：" + key + "。");
            }

            ObjectPool<T> pool = new ObjectPool<T>(key, in lifecycle, options ?? CreateDefaultOptions());
            _pools.Add(key, pool);
            _poolList.Add(pool);
            EnsureTickBufferCapacity(_poolList.Count);
            return pool;
        }

        /// <summary>取自动创建池共用的默认配置。构造时已经创建，这里只返回引用，不再分配。</summary>
        /// <returns>默认配置，管理器持有，池只复制其中的值。</returns>
        private PoolOptions CreateDefaultOptions()
        {
            return _defaultPoolOptions;
        }

        /// <summary>池数量是否已经达到配置上限。-1 表示无限大，永远返回 false。</summary>
        /// <returns>达到上限时返回 true。</returns>
        private bool ReachedPoolLimit()
        {
            return _options.MaxPoolCount >= 0 && _pools.Count >= _options.MaxPoolCount;
        }

        /// <summary>管理器关闭后取对象直接抛异常，避免自动创建出无人释放的池。</summary>
        /// <exception cref="InvalidOperationException">管理器已经关闭。</exception>
        private void ThrowIfShutdown()
        {
            if (_isShutdown)
            {
                throw new InvalidOperationException("对象池管理器已经关闭，不能再取对象。");
            }
        }

        /// <summary>
        /// 把预热目标排进队列。同一个池最多出现一次；队列满时写 Warning 并返回 false。
        /// 属于冷路径，不分配。
        /// </summary>
        /// <param name="pool">目标池，不得为 null。</param>
        /// <param name="targetCount">目标缓存数量，调用方已经排除负数。</param>
        /// <returns>已经排队或已经在队列里返回 true。</returns>
        private bool SchedulePrewarmCore(IPool pool, int targetCount)
        {
            if (_isShutdown)
            {
                return false;
            }

            if (_queuedPrewarmKeys.Contains(pool.Key))
            {
                pool.SchedulePrewarm(targetCount);
                return pool.PendingPrewarm > 0;
            }

            if (_prewarmQueue.Count >= _options.PrewarmQueueCapacity)
            {
                this.Warning("对象池预热队列已满，新的预热请求被忽略：{0}", pool.Key);
                return false;
            }

            pool.SchedulePrewarm(targetCount);
            if (pool.PendingPrewarm <= 0)
            {
                return false;
            }

            _queuedPrewarmKeys.Add(pool.Key);
            _prewarmQueue.Enqueue(pool.Key);
            return true;
        }

        /// <summary>
        /// 拷贝池列表到快照数组并按拍推进。回调里新增的池从下一拍开始，销毁的池在数组里仍会被访问，
        /// 但 <see cref="IPool.Tick"/> 会直接返回，不会破坏遍历。
        /// </summary>
        /// <param name="deltaSeconds">本拍已经夹紧的增量秒数。</param>
        private void TickPools(double deltaSeconds)
        {
            int count = _poolList.Count;
            if (count == 0)
            {
                return;
            }

            EnsureTickBufferCapacity(count);
            IPool[] buffer = _tickBuffer;
            _poolList.CopyTo(buffer, 0);
            for (int i = 0; i < count; i++)
            {
                IPool pool = buffer[i];
                pool.Tick(deltaSeconds);
                buffer[i] = null!;
            }
        }

        /// <summary>
        /// 按预算推进分帧预热。每拍数量上限是 <see cref="PoolManagerOptions.PrewarmItemsPerTick"/> 乘以压力系数，
        /// 至少为 1；压力系数为 0 时暂停。设置了毫秒预算时每个对象之后检查一次耗时，超时立刻留到下一拍。
        /// 热路径，不分配；停表和预算端口都不创建对象。
        /// </summary>
        /// <param name="budgetFactor">本拍已经夹紧到 0 到 1 的压力系数。</param>
        private void ProcessPrewarm(float budgetFactor)
        {
            _lastPrewarmCount = 0;
            if (_prewarmQueue.Count == 0)
            {
                return;
            }

            if (!(budgetFactor > 0f))
            {
                return;
            }

            int itemBudget = (int)(_options.PrewarmItemsPerTick * budgetFactor + 0.999f);
            if (itemBudget < 1)
            {
                itemBudget = 1;
            }

            long deadline = 0L;
            double milliseconds = _options.PrewarmMillisecondsPerTick;
            if (milliseconds > 0d)
            {
                long budgetTicks = (long)(milliseconds * Stopwatch.Frequency / 1000d);
                if (budgetTicks < 1L)
                {
                    budgetTicks = 1L;
                }

                deadline = Stopwatch.GetTimestamp() + budgetTicks;
            }

            int processed = 0;
            while (_prewarmQueue.Count > 0 && processed < itemBudget)
            {
                PoolKey key = _prewarmQueue.Peek();
                if (!_pools.TryGetValue(key, out IPool? pool))
                {
                    _prewarmQueue.Dequeue();
                    _queuedPrewarmKeys.Remove(key);
                    continue;
                }

                int created = pool.PrewarmStep(1);
                if (created > 0)
                {
                    processed += created;
                    _totalPrewarmCreated += created;
                }

                if (pool.PendingPrewarm <= 0 || created == 0)
                {
                    _prewarmQueue.Dequeue();
                    _queuedPrewarmKeys.Remove(key);
                }

                if (deadline != 0L && Stopwatch.GetTimestamp() >= deadline)
                {
                    break;
                }
            }

            _lastPrewarmCount = processed;
        }

        /// <summary>
        /// 读取预算端口的系数并夹紧到 0 到 1。端口为 null、返回非有限值或抛异常时按 1 处理；
        /// 抛异常会累计失败次数并写 Error 日志。主拍每拍一次，不分配。
        /// </summary>
        /// <returns>本拍可用的预算系数。</returns>
        private float ReadBudgetFactor()
        {
            IPoolBudgetProvider? provider = _budgetProvider;
            if (provider == null)
            {
                return 1f;
            }

            try
            {
                float factor = provider.GetBudgetFactor();
                if (float.IsNaN(factor) || float.IsInfinity(factor))
                {
                    return 1f;
                }

                if (factor < 0f)
                {
                    return 0f;
                }

                return factor > 1f ? 1f : factor;
            }
            catch (Exception exception)
            {
                _budgetFailureCount++;
                this.Error(exception);
                return 1f;
            }
        }

        /// <summary>
        /// 确保 Tick 快照数组至少能装下给定数量。只在注册新池时扩容，属于冷路径，一次分配。
        /// </summary>
        /// <param name="required">需要的最小长度。</param>
        private void EnsureTickBufferCapacity(int required)
        {
            if (_tickBuffer.Length >= required)
            {
                return;
            }

            int size = _tickBuffer.Length <= 0 ? FirstTickBufferCapacity : _tickBuffer.Length * 2;
            if (size < required)
            {
                size = required;
            }

            IPool[] next = new IPool[size];
            if (_tickBuffer.Length > 0)
            {
                Array.Copy(_tickBuffer, next, _tickBuffer.Length);
            }

            _tickBuffer = next;
        }

        /// <summary>为找不到的池生成空快照，状态为 <see cref="PoolState.None"/>。</summary>
        /// <param name="key">调用方传入的键，原样带回。</param>
        /// <returns>空快照，从未借出标记为 -1。</returns>
        private static PoolInfo CreateMissingInfo(PoolKey key)
        {
            return new PoolInfo(
                key,
                null,
                PoolState.None,
                0,
                0,
                0,
                0,
                0,
                0L,
                0L,
                0L,
                0L,
                0,
                0,
                0d,
                0d,
                -1d,
                -1d);
        }

        /// <summary>内置 List 池的创建或查找。键使用保留的负变体，避免和业务自己注册的 List 池冲突。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <returns>已经存在的池或新创建的池。</returns>
        private ObjectPool<List<T>> GetOrCreateListPool<T>()
        {
            PoolKey key = PoolKey.For<List<T>>(PoolVariants.List);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                return (ObjectPool<List<T>>)existing;
            }

            int capacity = _options.DefaultCollectionCapacity;
            PoolItemLifecycle<List<T>> lifecycle = new PoolItemLifecycle<List<T>>(
                () => new List<T>(capacity),
                null,
                list => list.Clear(),
                null);
            return (ObjectPool<List<T>>)CreatePool(key, in lifecycle, null);
        }

        /// <summary>内置 Dictionary 池的创建或查找。键使用保留的负变体。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <returns>已经存在的池或新创建的池。</returns>
        private ObjectPool<Dictionary<TKey, TValue>> GetOrCreateDictionaryPool<TKey, TValue>()
            where TKey : notnull
        {
            PoolKey key = PoolKey.For<Dictionary<TKey, TValue>>(PoolVariants.Dictionary);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                return (ObjectPool<Dictionary<TKey, TValue>>)existing;
            }

            int capacity = _options.DefaultCollectionCapacity;
            PoolItemLifecycle<Dictionary<TKey, TValue>> lifecycle =
                new PoolItemLifecycle<Dictionary<TKey, TValue>>(
                    () => new Dictionary<TKey, TValue>(capacity),
                    null,
                    dictionary => dictionary.Clear(),
                    null);
            return (ObjectPool<Dictionary<TKey, TValue>>)CreatePool(key, in lifecycle, null);
        }

        /// <summary>内置 HashSet 池的创建或查找。键使用保留的负变体。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>已经存在的池或新创建的池。</returns>
        private ObjectPool<HashSet<T>> GetOrCreateHashSetPool<T>()
        {
            PoolKey key = PoolKey.For<HashSet<T>>(PoolVariants.HashSet);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                return (ObjectPool<HashSet<T>>)existing;
            }

            int capacity = _options.DefaultCollectionCapacity;
            PoolItemLifecycle<HashSet<T>> lifecycle = new PoolItemLifecycle<HashSet<T>>(
                () => new HashSet<T>(capacity),
                null,
                set => set.Clear(),
                null);
            return (ObjectPool<HashSet<T>>)CreatePool(key, in lifecycle, null);
        }

        /// <summary>内置 Queue 池的创建或查找。键使用保留的负变体。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>已经存在的池或新创建的池。</returns>
        private ObjectPool<Queue<T>> GetOrCreateQueuePool<T>()
        {
            PoolKey key = PoolKey.For<Queue<T>>(PoolVariants.Queue);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                return (ObjectPool<Queue<T>>)existing;
            }

            int capacity = _options.DefaultCollectionCapacity;
            PoolItemLifecycle<Queue<T>> lifecycle = new PoolItemLifecycle<Queue<T>>(
                () => new Queue<T>(capacity),
                null,
                queue => queue.Clear(),
                null);
            return (ObjectPool<Queue<T>>)CreatePool(key, in lifecycle, null);
        }

        /// <summary>内置 Stack 池的创建或查找。键使用保留的负变体。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>已经存在的池或新创建的池。</returns>
        private ObjectPool<Stack<T>> GetOrCreateStackPool<T>()
        {
            PoolKey key = PoolKey.For<Stack<T>>(PoolVariants.Stack);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                return (ObjectPool<Stack<T>>)existing;
            }

            int capacity = _options.DefaultCollectionCapacity;
            PoolItemLifecycle<Stack<T>> lifecycle = new PoolItemLifecycle<Stack<T>>(
                () => new Stack<T>(capacity),
                null,
                stack => stack.Clear(),
                null);
            return (ObjectPool<Stack<T>>)CreatePool(key, in lifecycle, null);
        }

        /// <summary>内置 StringBuilder 池的创建或查找。键使用保留的负变体。</summary>
        /// <returns>已经存在的池或新创建的池。</returns>
        private ObjectPool<StringBuilder> GetOrCreateStringBuilderPool()
        {
            PoolKey key = PoolKey.For<StringBuilder>(PoolVariants.StringBuilder);
            if (_pools.TryGetValue(key, out IPool? existing))
            {
                return (ObjectPool<StringBuilder>)existing;
            }

            int capacity = _options.DefaultCollectionCapacity;
            PoolItemLifecycle<StringBuilder> lifecycle = new PoolItemLifecycle<StringBuilder>(
                () => new StringBuilder(capacity),
                null,
                builder => builder.Clear(),
                null);
            return (ObjectPool<StringBuilder>)CreatePool(key, in lifecycle, null);
        }
    }

    /// <summary>
    /// 框架内置集合池的保留变体，位于 Core。使用负数避免和业务自己注册的默认变体 0 以及自定义正整数变体冲突。
    /// 业务不要直接用这些数字注册同类型池，否则会接管内置集合池的键。
    /// </summary>
    internal static class PoolVariants
    {
        /// <summary>业务默认变体，也是泛型取还的默认变体。</summary>
        public const int Default = 0;

        /// <summary>内置 List 池变体。</summary>
        public const int List = -1001;

        /// <summary>内置 Dictionary 池变体。</summary>
        public const int Dictionary = -1002;

        /// <summary>内置 HashSet 池变体。</summary>
        public const int HashSet = -1003;

        /// <summary>内置 Queue 池变体。</summary>
        public const int Queue = -1004;

        /// <summary>内置 Stack 池变体。</summary>
        public const int Stack = -1005;

        /// <summary>内置 StringBuilder 池变体。</summary>
        public const int StringBuilder = -1006;
    }
}
