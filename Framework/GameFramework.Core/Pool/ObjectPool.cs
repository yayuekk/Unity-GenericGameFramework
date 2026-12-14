using System;
using GameFramework.Logging;

namespace GameFramework.Pool
{
    /// <summary>
    /// 单个引用类型对象池，位于 Core。缓存一个后进先出的空闲对象数组，取出时弹出、归还时压入；
    /// 缓存为空时调用 <see cref="PoolItemLifecycle{T}.Create"/> 创建新对象。上限、空闲自动清空、
    /// 分帧预热和引用计数都由本类型维护，<see cref="PoolManager"/> 负责自动创建、调度和诊断汇总。
    /// <para>
    /// 引用计数：等于借出未归还的对象数。计数从大于 0 减到 0 时开始空闲计时，到达
    /// <see cref="PoolOptions.IdleClearSeconds"/> 后清空缓存；池创建后从未借出过时，计数一直是 0，
    /// 不会因为「一开始就是 0」而自动清空，给预热和晚一点开始的业务留出时间。
    /// </para>
    /// <para>
    /// 上限：<see cref="MaxSize"/> 只限制缓存数量，借出的对象不计入。归还时缓存已满就调用销毁回调并丢弃对象；
    /// -1 表示无限大。直接归还一个没有借出记录的对象也会被缓存，方便把外部创建的对象放进池里复用。
    /// </para>
    /// <para>
    /// 分配：对象数组在构造时按 <see cref="PoolOptions.InitialCapacity"/> 分配，扩容只发生在归还或预热把
    /// 数组撑大时；每次扩容一次分配并计入 <see cref="PoolInfo.GrowthCount"/>。正常取出和归还只做数组下标读写，
    /// 热路径零分配；回调抛异常和工厂失败才写日志。
    /// </para>
    /// <para>线程：所有成员只在主拍调用，没有锁。IO 线程要取还对象时先切回主拍。</para>
    /// </summary>
    /// <typeparam name="T">池中条目的引用类型。值类型不进对象池。</typeparam>
    public sealed class ObjectPool<T> : IPool
        where T : class
    {
        /// <summary>缓存数组为空时第一次扩容的长度。只在归还或预热时使用。</summary>
        private const int FirstCapacity = 4;

        /// <summary>池标识。由管理器创建时传入，之后不变。</summary>
        private readonly PoolKey _key;

        /// <summary>创建新条目的工厂。由生命周期提供，本池只保存委托引用。</summary>
        private readonly Func<T> _create;

        /// <summary>取出时回调，可为 null。由生命周期提供，本池不拥有委托目标。</summary>
        private readonly Action<T>? _onRent;

        /// <summary>归还前回调，可为 null。由生命周期提供，本池不拥有委托目标。</summary>
        private readonly Action<T>? _onReturn;

        /// <summary>对象不再被池保留时回调，可为 null。由生命周期提供，本池不拥有委托目标。</summary>
        private readonly Action<T>? _onDestroy;

        /// <summary>诊断名称，可为 null。只出现在信息快照里。</summary>
        private readonly string? _name;

        /// <summary>空闲自动清空秒数；-1 表示关闭。</summary>
        private readonly double _idleClearSeconds;

        /// <summary>缓存数组。按栈使用，0 到 <see cref="_cachedCount"/>-1 是有效缓存槽位。</summary>
        private T[] _items;

        /// <summary>缓存对象数量，也是下一个可用槽位下标。</summary>
        private int _cachedCount;

        /// <summary>借出未归还的对象数量，也就是引用计数。</summary>
        private int _rentedCount;

        /// <summary>缓存对象上限；-1 表示无限大。运行期可调。</summary>
        private int _maxSize;

        /// <summary>池自己的累计时钟秒数，只由 <see cref="Tick"/> 推进。</summary>
        private double _nowSeconds;

        /// <summary>空闲计时起点，引用计数减到 0 时写入。</summary>
        private double _idleStartSeconds;

        /// <summary>最近一次借出时的累计时钟秒数。</summary>
        private double _lastRentSeconds;

        /// <summary>是否正在等待空闲自动清空。</summary>
        private bool _idlePending;

        /// <summary>上一次借出之后是否还没有把引用计数归零处理过，用来识别「减到 0」而不是「一开始就是 0」。</summary>
        private bool _wasReferenced;

        /// <summary>是否已经被标记销毁。</summary>
        private bool _destroyed;

        /// <summary>分帧预热的目标缓存数量；0 表示没有等待中的预热。</summary>
        private int _prewarmTarget;

        /// <summary>历史最高的缓存对象数量。</summary>
        private int _peakCached;

        /// <summary>缓存数组扩容次数。</summary>
        private int _growthCount;

        /// <summary>因为空闲而自动清空的次数。</summary>
        private int _idleClearCount;

        /// <summary>累计创建对象数，包含预热和回收后重新创建。</summary>
        private long _totalCreated;

        /// <summary>累计借出次数。</summary>
        private long _totalRented;

        /// <summary>累计归还次数，包含没有借出记录的直接归还。</summary>
        private long _totalReturned;

        /// <summary>累计销毁对象数。</summary>
        private long _totalDestroyed;

        /// <summary>
        /// 创建单个对象池。通常由 <see cref="PoolManager"/> 在注册或自动创建时调用；也可以单独创建给
        /// 不需要管理器的宿主使用，此时需要自己调用 <see cref="Tick"/> 推进空闲计时。
        /// 构造属于启动期或冷路径分配。
        /// </summary>
        /// <param name="key">池标识，类型必须与 <typeparamref name="T"/> 一致，且不得是未初始化的默认键。</param>
        /// <param name="lifecycle">工厂和生命周期回调；<see cref="PoolItemLifecycle{T}.Create"/> 不得为 null。</param>
        /// <param name="options">池配置，可为 null；null 时使用默认配置（无限缓存、30 秒空闲清空）。</param>
        /// <exception cref="ArgumentException">键的类型与 <typeparamref name="T"/> 不一致，或生命周期没有工厂。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="key"/> 没有初始化。</exception>
        public ObjectPool(PoolKey key, in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
        {
            if (!key.IsValid)
            {
                throw new ArgumentNullException(nameof(key), "对象池标识必须先绑定条目类型。");
            }

            if (key.ItemType != typeof(T))
            {
                throw new ArgumentException("对象池标识的条目类型与泛型参数不一致。", nameof(key));
            }

            if (lifecycle.Create == null)
            {
                throw new ArgumentException("对象池生命周期必须提供创建工厂。", nameof(lifecycle));
            }

            PoolOptions effectiveOptions = options ?? new PoolOptions();
            int initialCapacity = effectiveOptions.InitialCapacity;
            if (effectiveOptions.MaxSize >= 0 && initialCapacity > effectiveOptions.MaxSize)
            {
                initialCapacity = effectiveOptions.MaxSize;
            }

            _key = key;
            _create = lifecycle.Create;
            _onRent = lifecycle.OnRent;
            _onReturn = lifecycle.OnReturn;
            _onDestroy = lifecycle.OnDestroy;
            _name = effectiveOptions.Name;
            _idleClearSeconds = effectiveOptions.IdleClearSeconds;
            _maxSize = effectiveOptions.MaxSize;
            _items = initialCapacity > 0 ? new T[initialCapacity] : Array.Empty<T>();
        }

        /// <summary>池标识，构造后不变。</summary>
        public PoolKey Key
        {
            get { return _key; }
        }

        /// <summary>
        /// 缓存对象上限；-1 表示无限大。调低时立即销毁多出的缓存对象，并同步截断尚未完成的预热目标。
        /// 借出的对象不受影响，之后归还会按新上限处理。
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">值小于 -1。</exception>
        public int MaxSize
        {
            get { return _maxSize; }
            set
            {
                if (value < -1)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "对象池上限必须是 -1 或大于等于 0。");
                }

                _maxSize = value;
                if (value >= 0 && _prewarmTarget > value)
                {
                    _prewarmTarget = value;
                }

                while (value >= 0 && _cachedCount > value)
                {
                    T item = _items[--_cachedCount];
                    _items[_cachedCount] = null!;
                    DestroyItem(item);
                }
            }
        }

        /// <summary>当前缓存对象数。</summary>
        public int CachedCount
        {
            get { return _cachedCount; }
        }

        /// <summary>当前借出未归还的对象数，也就是引用计数。</summary>
        public int RentedCount
        {
            get { return _rentedCount; }
        }

        /// <summary>缓存与借出的对象总数。</summary>
        public int TotalCount
        {
            get { return _cachedCount + _rentedCount; }
        }

        /// <summary>分帧预热还差多少个对象；没有等待中的预热时为 0。</summary>
        public int PendingPrewarm
        {
            get { return _prewarmTarget > _cachedCount ? _prewarmTarget - _cachedCount : 0; }
        }

        /// <summary>池是否已经被标记销毁。</summary>
        public bool IsDestroyed
        {
            get { return _destroyed; }
        }

        /// <summary>引用计数已经从大于 0 减到 0，并且正在等待空闲自动清空。</summary>
        public bool IsIdle
        {
            get { return _idlePending; }
        }

        /// <summary>
        /// 从池中取出一个对象。优先弹出缓存；缓存为空时调用工厂创建并计入累计创建数。
        /// 取出后引用计数加一，取消空闲计时。热路径，正常路径零分配。
        /// </summary>
        /// <returns>可用的对象。由调用方使用，用完通过 <see cref="Return"/> 归还。</returns>
        /// <exception cref="ObjectDisposedException">池已经被销毁。</exception>
        public T Rent()
        {
            ThrowIfDestroyed();

            T item;
            if (_cachedCount > 0)
            {
                item = _items[--_cachedCount];
                _items[_cachedCount] = null!;
            }
            else
            {
                item = _create();
                _totalCreated++;
            }

            _rentedCount++;
            _totalRented++;
            _lastRentSeconds = _nowSeconds;
            _idlePending = false;
            _wasReferenced = true;

            Action<T>? onRent = _onRent;
            if (onRent != null)
            {
                try
                {
                    onRent(item);
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                    _rentedCount--;
                    _wasReferenced = _rentedCount > 0;
                    DestroyItem(item);
                    throw;
                }
            }

            return item;
        }

        /// <summary>
        /// 把对象归还到池里。引用计数大于 0 时减一；缓存已满或回调失败时调用销毁回调丢弃对象，不进入缓存。
        /// 直接归还没有借出记录的对象也允许，会作为缓存对象保留。热路径，正常路径零分配。
        /// </summary>
        /// <param name="item">要归还的对象，不得为 null。归还后调用方不得再使用它，除非再次取出。</param>
        /// <exception cref="ArgumentNullException"><paramref name="item"/> 为 null。</exception>
        public void Return(T item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (_destroyed)
            {
                DestroyItem(item);
                return;
            }

            if (_rentedCount > 0)
            {
                _rentedCount--;
            }

            _totalReturned++;

            bool reusable = true;
            Action<T>? onReturn = _onReturn;
            if (onReturn != null)
            {
                try
                {
                    onReturn(item);
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                    reusable = false;
                }
            }

            if (!reusable || _maxSize == 0 || (_maxSize > 0 && _cachedCount >= _maxSize))
            {
                DestroyItem(item);
            }
            else
            {
                Push(item);
            }

            UpdateIdleState();
        }

        /// <summary>
        /// 直接预热到目标缓存数量，在调用线程同步完成。已经达到目标时是空操作；超过上限按上限截断。
        /// 属于冷路径，可能一次创建大量对象；工厂抛异常时写 Error 日志并停止，已经创建的对象保留。
        /// </summary>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <returns>本次实际创建的对象数量。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetCount"/> 小于 0。</exception>
        public int Prewarm(int targetCount)
        {
            if (targetCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetCount), "预热目标必须大于等于 0。");
            }

            if (_destroyed)
            {
                return 0;
            }

            int target = ClampTarget(targetCount);
            int created = 0;
            while (_cachedCount < target)
            {
                T item;
                try
                {
                    item = _create();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                    break;
                }

                _totalCreated++;
                Push(item);
                created++;
            }

            _prewarmTarget = 0;
            return created;
        }

        /// <summary>
        /// 设置分帧预热目标，由管理器每拍调用 <see cref="PrewarmStep"/> 推进。目标只增不减，
        /// 已经达到或池已销毁时是空操作。属于冷路径，不分配。
        /// </summary>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限按上限截断。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetCount"/> 小于 0。</exception>
        public void SchedulePrewarm(int targetCount)
        {
            if (targetCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetCount), "预热目标必须大于等于 0。");
            }

            if (_destroyed)
            {
                return;
            }

            int target = ClampTarget(targetCount);
            if (target > _prewarmTarget)
            {
                _prewarmTarget = target;
            }
        }

        /// <summary>
        /// 按预算推进一次分帧预热，最多创建给定数量。工厂抛异常时写 Error 日志、取消本次预热目标并返回
        /// 已经创建的数量。正常路径零分配。
        /// </summary>
        /// <param name="maxCount">本次最多创建多少个，小于等于 0 时直接返回 0。</param>
        /// <returns>本次实际创建的对象数量。</returns>
        public int PrewarmStep(int maxCount)
        {
            if (maxCount <= 0 || _destroyed)
            {
                return 0;
            }

            int target = _prewarmTarget;
            if (target <= _cachedCount)
            {
                _prewarmTarget = 0;
                return 0;
            }

            int created = 0;
            while (created < maxCount && _cachedCount < target)
            {
                T item;
                try
                {
                    item = _create();
                }
                catch (Exception exception)
                {
                    this.Error(exception);
                    _prewarmTarget = 0;
                    break;
                }

                _totalCreated++;
                Push(item);
                created++;
            }

            if (_cachedCount >= target)
            {
                _prewarmTarget = 0;
            }

            return created;
        }

        /// <summary>
        /// 清空缓存并销毁缓存里的对象，不改变借出计数，也不移除池；同时取消尚未完成的分帧预热。
        /// 属于冷路径，会调用销毁回调。
        /// </summary>
        /// <returns>实际销毁的缓存对象数量。</returns>
        public int ClearCached()
        {
            if (_destroyed)
            {
                return 0;
            }

            _idlePending = false;
            return ClearCachedCore();
        }

        /// <summary>
        /// 推进池自己的时钟并检查空闲自动清空。只有引用计数曾经大于 0、随后减到 0 的池才会进入等待；
        /// 池创建后从未借出时，即使计数一直是 0 也不会清空。由管理器每拍调用，热路径，零分配。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量秒数；负数、NaN 和无穷大按 0 处理。</param>
        public void Tick(double deltaSeconds)
        {
            if (_destroyed)
            {
                return;
            }

            if (deltaSeconds > 0d && !double.IsInfinity(deltaSeconds))
            {
                _nowSeconds += deltaSeconds;
            }

            if (!_idlePending)
            {
                return;
            }

            if (_idleClearSeconds < 0d)
            {
                _idlePending = false;
                return;
            }

            if (_nowSeconds - _idleStartSeconds < _idleClearSeconds)
            {
                return;
            }

            _idlePending = false;
            int cleared = ClearCachedCore();
            if (cleared > 0)
            {
                _idleClearCount++;
            }
        }

        /// <summary>
        /// 标记销毁并清空缓存。只由管理器在确认没有借出对象后调用；重复调用是空操作。
        /// 销毁后缓存的引用全部断开，累计计数保留在最后一份信息快照里。
        /// </summary>
        public void MarkDestroyed()
        {
            if (_destroyed)
            {
                return;
            }

            _destroyed = true;
            _idlePending = false;
            _prewarmTarget = 0;
            ClearCachedCore();
            _items = Array.Empty<T>();
        }

        /// <summary>
        /// 生成当前信息快照。主拍调用，不分配；字符串只沿用池配置里的引用。
        /// </summary>
        /// <returns>池的只读快照。</returns>
        public PoolInfo GetInfo()
        {
            PoolState state;
            if (_destroyed)
            {
                state = PoolState.Destroyed;
            }
            else if (PendingPrewarm > 0)
            {
                state = PoolState.WarmingUp;
            }
            else if (_rentedCount > 0)
            {
                state = PoolState.Active;
            }
            else if (_cachedCount > 0)
            {
                state = PoolState.Idle;
            }
            else
            {
                state = PoolState.Empty;
            }

            double idleSeconds = _idlePending && _nowSeconds > _idleStartSeconds
                ? _nowSeconds - _idleStartSeconds
                : 0d;
            double lastRentSecondsAgo = _totalRented > 0 ? _nowSeconds - _lastRentSeconds : -1d;

            return new PoolInfo(
                _key,
                _name,
                state,
                _cachedCount,
                _rentedCount,
                _maxSize,
                PendingPrewarm,
                _peakCached,
                _totalCreated,
                _totalRented,
                _totalReturned,
                _totalDestroyed,
                _idleClearCount,
                _growthCount,
                idleSeconds,
                _nowSeconds,
                lastRentSecondsAgo,
                _idleClearSeconds);
        }

        /// <summary>
        /// 把对象压入缓存，必要时扩容。只在归还和预热时调用；扩容一次分配，并计入
        /// <see cref="PoolInfo.GrowthCount"/>。调用方已经检查过上限。
        /// </summary>
        /// <param name="item">要缓存的对象，不得为 null。</param>
        private void Push(T item)
        {
            if (_cachedCount == _items.Length)
            {
                Grow();
            }

            _items[_cachedCount++] = item;
            if (_cachedCount > _peakCached)
            {
                _peakCached = _cachedCount;
            }
        }

        /// <summary>
        /// 扩大缓存数组。上限为 -1 时翻倍；有上限时取翻倍和上限中的较小值。
        /// 只在缓存已满时调用，正常路径不会分配。
        /// </summary>
        private void Grow()
        {
            int current = _items.Length;
            int target;
            if (_maxSize >= 0)
            {
                if (current >= _maxSize)
                {
                    return;
                }

                target = current == 0 ? FirstCapacity : current * 2;
                if (target > _maxSize)
                {
                    target = _maxSize;
                }
            }
            else
            {
                target = current == 0 ? FirstCapacity : current * 2;
            }

            if (target <= current)
            {
                return;
            }

            T[] next = new T[target];
            if (_cachedCount > 0)
            {
                Array.Copy(_items, next, _cachedCount);
            }

            _items = next;
            _growthCount++;
        }

        /// <summary>
        /// 销毁一个不再保留的对象：累计销毁数加一，并调用销毁回调。回调异常被捕获并写 Error 日志，
        /// 销毁流程继续。热路径只在超上限或空闲清空时调用。
        /// </summary>
        /// <param name="item">要销毁的对象，不得为 null。</param>
        private void DestroyItem(T item)
        {
            _totalDestroyed++;
            Action<T>? onDestroy = _onDestroy;
            if (onDestroy == null)
            {
                return;
            }

            try
            {
                onDestroy(item);
            }
            catch (Exception exception)
            {
                this.Error(exception);
            }
        }

        /// <summary>
        /// 清空缓存的共用实现：逐个弹出并销毁，最后取消分帧预热目标。不在回调里执行用户代码之外的结构修改。
        /// </summary>
        /// <returns>实际销毁的缓存对象数量。</returns>
        private int ClearCachedCore()
        {
            int cleared = _cachedCount;
            while (_cachedCount > 0)
            {
                T item = _items[--_cachedCount];
                _items[_cachedCount] = null!;
                DestroyItem(item);
            }

            _prewarmTarget = 0;
            return cleared;
        }

        /// <summary>
        /// 在引用计数归零时开始空闲计时。只有成功借出过、并且这次归还把计数减到 0 时才生效；
        /// 直接归还外部对象或创建后从未使用不会触发。
        /// </summary>
        private void UpdateIdleState()
        {
            if (_destroyed)
            {
                return;
            }

            if (_rentedCount > 0)
            {
                _idlePending = false;
                return;
            }

            if (!_wasReferenced)
            {
                return;
            }

            _wasReferenced = false;
            if (_idleClearSeconds >= 0d)
            {
                _idlePending = true;
                _idleStartSeconds = _nowSeconds;
            }
        }

        /// <summary>把预热目标按上限截断。上限为 -1 时原样返回。</summary>
        /// <param name="targetCount">调用方给出的目标数量，必须大于等于 0。</param>
        /// <returns>实际可用的目标数量。</returns>
        private int ClampTarget(int targetCount)
        {
            if (_maxSize >= 0 && targetCount > _maxSize)
            {
                return _maxSize;
            }

            return targetCount;
        }

        /// <summary>池已销毁时抛出异常，避免调用方拿到一个不会再归还的池。</summary>
        /// <exception cref="ObjectDisposedException">池已经被标记销毁。</exception>
        private void ThrowIfDestroyed()
        {
            if (_destroyed)
            {
                throw new ObjectDisposedException(nameof(ObjectPool<T>), "对象池已经销毁，不能再取对象。");
            }
        }
    }
}
