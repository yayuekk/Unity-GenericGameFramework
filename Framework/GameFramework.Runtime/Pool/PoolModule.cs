using System;
using System.Collections.Generic;
using System.Text;
using GameFramework.Pool;
using GameFramework.Runtime.Diagnostics;
using GameFramework.Runtime.Tick;

namespace GameFramework.Runtime.Pool
{
    /// <summary>
    /// 对象池模块门面实现，位于 Runtime。持有一个 Core 的 <see cref="PoolManager"/>，把自动建池、引用计数、
    /// 空闲清空、上限截断、分帧预热和信息查询接到统一 tick 上，对上层只暴露 <see cref="IPoolService"/>。
    /// <para>
    /// 层：Runtime 只做组装和转发，不复制 Core 的池算法。分帧预热的预算来自 <see cref="IDiagnosticsService"/>，
    /// 通过内部的 <see cref="DiagnosticsPoolBudget"/> 适配；核心不知道性能模块。
    /// </para>
    /// <para>
    /// 寿命：由 Runtime 组合根 <see cref="GameRuntime"/> 在启动期创建并持有。管理器的字典、预热队列和快照数组
    /// 都在构造时一次分配，属于启动期长生命；之后取、还、Tick 正常路径零分配。
    /// </para>
    /// <para>
    /// 线程：只允许主拍调用，没有锁。实现 <see cref="ITickable"/>，由组合根注册到
    /// <see cref="TickDriver"/>，因此不需要宿主单独驱动空闲清空和预热。
    /// </para>
    /// </summary>
    public sealed class PoolModule : IPoolService, ITickable
    {
        /// <summary>底层对象池管理器。由本模块创建或接收并持有，不对外暴露。</summary>
        private readonly PoolManager _manager;

        /// <summary>
        /// 用已经创建好的管理器构造模块。给自检和需要自己配置预算端口的宿主使用。
        /// </summary>
        /// <param name="manager">对象池管理器，不得为 null。调用方保留所有权到模块关闭之后，本模块不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="manager"/> 为 null。</exception>
        public PoolModule(PoolManager manager)
        {
            if (manager == null)
            {
                throw new ArgumentNullException(nameof(manager));
            }

            _manager = manager;
        }

        /// <summary>
        /// 用管理器配置和性能服务构造模块。组合根使用这个重载：内部创建管理器，并把性能服务的预算系数
        /// 接到分帧预热上。构造属于启动期分配。
        /// </summary>
        /// <param name="diagnostics">性能服务，可为 null；null 时预热按无压力处理。本模块不释放它。</param>
        /// <param name="options">对象池管理器配置，可为 null；null 时使用默认配置。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> 里的值不合法。</exception>
        public PoolModule(IDiagnosticsService? diagnostics, PoolManagerOptions? options = null)
        {
            IPoolBudgetProvider? budget = diagnostics == null ? null : new DiagnosticsPoolBudget(diagnostics);
            _manager = new PoolManager(options, budget);
        }

        /// <summary>当前存在的池数量，不含已经销毁的。</summary>
        public int PoolCount
        {
            get { return _manager.PoolCount; }
        }

        /// <summary>管理器累计时钟秒数，由本模块每拍推进。</summary>
        public double TotalSeconds
        {
            get { return _manager.TotalSeconds; }
        }

        /// <summary>最近一拍用于分帧预热的预算系数，0 到 1 之间。</summary>
        public float BudgetFactor
        {
            get { return _manager.BudgetFactor; }
        }

        /// <summary>等待分帧预热的池数量。</summary>
        public int PrewarmQueueCount
        {
            get { return _manager.PrewarmQueueCount; }
        }

        /// <summary>最近一拍实际创建的分帧预热对象数量。</summary>
        public int LastPrewarmCount
        {
            get { return _manager.LastPrewarmCount; }
        }

        /// <summary>累计创建的分帧预热对象数量。</summary>
        public long TotalPrewarmCreated
        {
            get { return _manager.TotalPrewarmCreated; }
        }

        /// <summary>预算端口抛异常的累计次数。</summary>
        public int BudgetFailureCount
        {
            get { return _manager.BudgetFailureCount; }
        }

        /// <summary>
        /// 注册一个对象池。属于冷路径，不分配；语义见 <see cref="IPoolService.Register{T}(int,in PoolItemLifecycle{T},PoolOptions?)"/>。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">同一类型下的变体编号。</param>
        /// <param name="lifecycle">工厂和生命周期回调。</param>
        /// <param name="options">池配置，可为 null。</param>
        /// <returns>注册成功返回 true。</returns>
        public bool Register<T>(int variant, in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
            where T : class
        {
            return _manager.Register(variant, in lifecycle, options);
        }

        /// <summary>用默认变体 0 注册对象池。属于冷路径，不分配。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="lifecycle">工厂和生命周期回调。</param>
        /// <param name="options">池配置，可为 null。</param>
        /// <returns>注册成功返回 true。</returns>
        public bool Register<T>(in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
            where T : class
        {
            return _manager.Register(0, in lifecycle, options);
        }

        /// <summary>从指定池取一个对象，池不存在时自动创建。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>可用的对象，用完归还。</returns>
        public T Rent<T>(int variant = 0)
            where T : class
        {
            return _manager.Rent<T>(variant);
        }

        /// <summary>把对象归还到指定池，池不存在时自动创建。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="item">要归还的对象，不得为 null。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        public void Return<T>(T item, int variant = 0)
            where T : class
        {
            _manager.Return(item, variant);
        }

        /// <summary>直接预热指定池到目标缓存数量，同步完成。属于冷路径。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>本次实际创建的对象数量。</returns>
        public int Prewarm<T>(int targetCount, int variant = 0)
            where T : class
        {
            return _manager.Prewarm<T>(targetCount, variant);
        }

        /// <summary>安排分帧预热指定池到目标缓存数量。属于冷路径，不分配。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>已经排队或已经在队列里返回 true。</returns>
        public bool SchedulePrewarm<T>(int targetCount, int variant = 0)
            where T : class
        {
            return _manager.SchedulePrewarm<T>(targetCount, variant);
        }

        /// <summary>按池键安排分帧预热；池不存在时返回 false。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <returns>已经排队或已经在队列里返回 true。</returns>
        public bool SchedulePrewarm(PoolKey key, int targetCount)
        {
            return _manager.SchedulePrewarm(key, targetCount);
        }

        /// <summary>清空指定池的缓存并销毁缓存对象，不移除池。属于冷路径。</summary>
        /// <param name="key">池标识。</param>
        /// <returns>实际销毁的缓存对象数量。</returns>
        public int Clear(PoolKey key)
        {
            return _manager.Clear(key);
        }

        /// <summary>清空指定类型默认变体池的缓存。属于冷路径。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>实际销毁的缓存对象数量。</returns>
        public int Clear<T>(int variant = 0)
            where T : class
        {
            return _manager.Clear<T>(variant);
        }

        /// <summary>查询指定池的信息快照。主拍调用，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">找到时写入池快照；没找到时写入空快照。</param>
        /// <returns>找到池时返回 true。</returns>
        public bool TryGetInfo(PoolKey key, out PoolInfo info)
        {
            return _manager.TryGetInfo(key, out info);
        }

        /// <summary>取指定池的信息快照；池不存在时返回空快照。主拍调用，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <returns>池快照或空快照。</returns>
        public PoolInfo GetInfo(PoolKey key)
        {
            return _manager.GetInfo(key);
        }

        /// <summary>按创建顺序拷贝所有池的快照到调用方缓冲区。主拍调用，不分配。</summary>
        /// <param name="destination">目标缓冲区，由调用方准备。</param>
        /// <returns>实际写入的快照数量。</returns>
        public int CopyInfos(Span<PoolInfo> destination)
        {
            return _manager.CopyInfos(destination);
        }

        /// <summary>销毁指定池。有借出对象时拒绝并返回 InUse。属于冷路径。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">写出调用结束后的池快照。</param>
        /// <returns>销毁结果。</returns>
        public PoolDestroyResult DestroyPool(PoolKey key, out PoolInfo info)
        {
            return _manager.DestroyPool(key, out info);
        }

        /// <summary>销毁所有没有借出对象的池。属于冷路径。</summary>
        /// <returns>实际销毁的池数量。</returns>
        public int DestroyAll()
        {
            return _manager.DestroyAll();
        }

        /// <summary>调整指定池的缓存上限。调低会立即销毁多出的缓存对象。属于冷路径。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="maxSize">新的上限；-1 表示无限大。</param>
        /// <returns>找到池并设置成功返回 true。</returns>
        public bool SetMaxSize(PoolKey key, int maxSize)
        {
            return _manager.SetMaxSize(key, maxSize);
        }

        /// <summary>内置 List 池取一个空列表。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <returns>空列表，用完通过 <see cref="ReturnList{T}"/> 归还。</returns>
        public List<T> RentList<T>()
        {
            return _manager.RentList<T>();
        }

        /// <summary>把列表归还到内置 List 池；归还前清空内容。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <param name="list">要归还的列表，不得为 null。</param>
        public void ReturnList<T>(List<T> list)
        {
            _manager.ReturnList(list);
        }

        /// <summary>内置 Dictionary 池取一个空字典。热路径，正常路径零分配。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <returns>空字典，用完通过 <see cref="ReturnDictionary{TKey,TValue}"/> 归还。</returns>
        public Dictionary<TKey, TValue> RentDictionary<TKey, TValue>()
            where TKey : notnull
        {
            return _manager.RentDictionary<TKey, TValue>();
        }

        /// <summary>把字典归还到内置 Dictionary 池；归还前清空内容。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <param name="dictionary">要归还的字典，不得为 null。</param>
        public void ReturnDictionary<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
            where TKey : notnull
        {
            _manager.ReturnDictionary(dictionary);
        }

        /// <summary>内置 HashSet 池取一个空集合。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空集合，用完通过 <see cref="ReturnHashSet{T}"/> 归还。</returns>
        public HashSet<T> RentHashSet<T>()
        {
            return _manager.RentHashSet<T>();
        }

        /// <summary>把集合归还到内置 HashSet 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="set">要归还的集合，不得为 null。</param>
        public void ReturnHashSet<T>(HashSet<T> set)
        {
            _manager.ReturnHashSet(set);
        }

        /// <summary>内置 Queue 池取一个空队列。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空队列，用完通过 <see cref="ReturnQueue{T}"/> 归还。</returns>
        public Queue<T> RentQueue<T>()
        {
            return _manager.RentQueue<T>();
        }

        /// <summary>把队列归还到内置 Queue 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="queue">要归还的队列，不得为 null。</param>
        public void ReturnQueue<T>(Queue<T> queue)
        {
            _manager.ReturnQueue(queue);
        }

        /// <summary>内置 Stack 池取一个空栈。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空栈，用完通过 <see cref="ReturnStack{T}"/> 归还。</returns>
        public Stack<T> RentStack<T>()
        {
            return _manager.RentStack<T>();
        }

        /// <summary>把栈归还到内置 Stack 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="stack">要归还的栈，不得为 null。</param>
        public void ReturnStack<T>(Stack<T> stack)
        {
            _manager.ReturnStack(stack);
        }

        /// <summary>内置 StringBuilder 池取一个空构建器。热路径，正常路径零分配。</summary>
        /// <returns>长度为 0 的构建器，用完通过 <see cref="ReturnStringBuilder"/> 归还。</returns>
        public StringBuilder RentStringBuilder()
        {
            return _manager.RentStringBuilder();
        }

        /// <summary>把构建器归还到内置 StringBuilder 池；归还前把长度置 0。</summary>
        /// <param name="builder">要归还的构建器，不得为 null。</param>
        public void ReturnStringBuilder(StringBuilder builder)
        {
            _manager.ReturnStringBuilder(builder);
        }

        /// <summary>
        /// 每拍推进空闲自动清空和分帧预热。由组合根注册到 <see cref="TickDriver"/>，业务不调用。
        /// 热路径，正常路径零分配；预算端口异常、工厂失败和回调异常才写日志。
        /// </summary>
        /// <param name="deltaSeconds">本拍增量秒数，由驱动器传入已经夹紧的值。</param>
        public void OnTick(double deltaSeconds)
        {
            _manager.Tick(deltaSeconds);
        }

        /// <summary>
        /// 关闭模块：停止预热并清空所有池的缓存。只由组合根在停止 Tick 之后调用；重复调用是空操作。
        /// 借出未归还的对象不会自动销毁，调用方应在关闭前归还。
        /// </summary>
        public void Shutdown()
        {
            _manager.Shutdown();
        }
    }
}
