using System;
using System.Collections.Generic;
using System.Text;
using GameFramework.Pool;

namespace GameFramework.Runtime.Pool
{
    /// <summary>
    /// 对象池模块的静态访问类，位于 Runtime。Unity、XLua、Lua 和服务器都通过本类型取还对象、注册池、
    /// 预热、查询信息和销毁池，不持有 <see cref="PoolModule"/>，也不自己创建 <see cref="PoolManager"/>。
    /// <para>
    /// 驱动：模块实例由 Runtime 组合根创建，构造组合根时调用一次 <see cref="Initialize"/> 装入；空闲自动清空
    /// 和分帧预热跟随组合根的 Tick 推进，本类型不驱动，也不暴露 <c>Tick</c>。
    /// </para>
    /// <para>
    /// 寿命与分配：静态字段一次赋值，<see cref="Shutdown"/> 时清空；本类型不持有模块所有权，不释放模块。
    /// 所有成员只做一次转发，取还对象和 Tick 属于热路径，正常路径零分配。
    /// </para>
    /// <para>线程：只允许主线程初始化和访问，没有锁。</para>
    /// </summary>
    public static class PoolService
    {
        /// <summary>已装入的对象池服务。为 null 表示组合根还没初始化。</summary>
        private static IPoolService? _service;

        /// <summary>是否已装入对象池服务。供启动流程和自检探测，业务热路径不用它分支。</summary>
        public static bool IsInitialized
        {
            get { return _service != null; }
        }

        /// <summary>当前存在的池数量，不含已经销毁的。</summary>
        public static int PoolCount
        {
            get { return CurrentOrThrow.PoolCount; }
        }

        /// <summary>管理器累计时钟秒数，由组合根每拍推进。</summary>
        public static double TotalSeconds
        {
            get { return CurrentOrThrow.TotalSeconds; }
        }

        /// <summary>最近一拍用于分帧预热的预算系数，0 到 1 之间。</summary>
        public static float BudgetFactor
        {
            get { return CurrentOrThrow.BudgetFactor; }
        }

        /// <summary>等待分帧预热的池数量。</summary>
        public static int PrewarmQueueCount
        {
            get { return CurrentOrThrow.PrewarmQueueCount; }
        }

        /// <summary>最近一拍实际创建的分帧预热对象数量。</summary>
        public static int LastPrewarmCount
        {
            get { return CurrentOrThrow.LastPrewarmCount; }
        }

        /// <summary>累计创建的分帧预热对象数量。</summary>
        public static long TotalPrewarmCreated
        {
            get { return CurrentOrThrow.TotalPrewarmCreated; }
        }

        /// <summary>预算端口抛异常的累计次数。</summary>
        public static int BudgetFailureCount
        {
            get { return CurrentOrThrow.BudgetFailureCount; }
        }

        /// <summary>
        /// 注册一个对象池。属于冷路径，不分配；键已存在、池数量达到上限或组合根已关闭时返回 false。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">同一类型下的变体编号，默认池使用 0。</param>
        /// <param name="lifecycle">工厂和生命周期回调，工厂不得为 null。</param>
        /// <param name="options">池配置，可为 null。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Register<T>(
            int variant,
            in PoolItemLifecycle<T> lifecycle,
            PoolOptions? options = null)
            where T : class
        {
            return CurrentOrThrow.Register(variant, in lifecycle, options);
        }

        /// <summary>用默认变体 0 注册对象池。语义与带变体的重载一致。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="lifecycle">工厂和生命周期回调，工厂不得为 null。</param>
        /// <param name="options">池配置，可为 null。</param>
        /// <returns>注册成功返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool Register<T>(in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
            where T : class
        {
            return CurrentOrThrow.Register(0, in lifecycle, options);
        }

        /// <summary>
        /// 从指定池取一个对象，池不存在时自动创建。热路径，正常路径零分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>可用的对象，用完通过 <see cref="Return{T}(T,int)"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>，或自动创建被关闭。</exception>
        public static T Rent<T>(int variant = 0)
            where T : class
        {
            return CurrentOrThrow.Rent<T>(variant);
        }

        /// <summary>
        /// 把对象归还到指定池，池不存在时自动创建。直接归还没有借出记录的对象也允许。
        /// 热路径，正常路径零分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="item">要归还的对象，不得为 null。归还后调用方不得再使用它。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void Return<T>(T item, int variant = 0)
            where T : class
        {
            CurrentOrThrow.Return(item, variant);
        }

        /// <summary>
        /// 直接预热指定池到目标缓存数量，同步创建完成。属于冷路径，可能一次创建大量对象。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>本次实际创建的对象数量。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int Prewarm<T>(int targetCount, int variant = 0)
            where T : class
        {
            return CurrentOrThrow.Prewarm<T>(targetCount, variant);
        }

        /// <summary>
        /// 安排分帧预热指定池到目标缓存数量。分帧数量按当前性能压力缩放。属于冷路径，不分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>已经排队或已经在队列里返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool SchedulePrewarm<T>(int targetCount, int variant = 0)
            where T : class
        {
            return CurrentOrThrow.SchedulePrewarm<T>(targetCount, variant);
        }

        /// <summary>
        /// 按池键安排分帧预热；池不存在时返回 false。属于冷路径，不分配。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <returns>已经排队或已经在队列里返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool SchedulePrewarm(PoolKey key, int targetCount)
        {
            return CurrentOrThrow.SchedulePrewarm(key, targetCount);
        }

        /// <summary>清空指定池的缓存并销毁缓存对象，不移除池。属于冷路径。</summary>
        /// <param name="key">池标识。</param>
        /// <returns>实际销毁的缓存对象数量。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int Clear(PoolKey key)
        {
            return CurrentOrThrow.Clear(key);
        }

        /// <summary>清空指定类型默认变体池的缓存。属于冷路径。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>实际销毁的缓存对象数量。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int Clear<T>(int variant = 0)
            where T : class
        {
            return CurrentOrThrow.Clear<T>(variant);
        }

        /// <summary>查询指定池的信息快照。主拍调用，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">找到时写入池快照；没找到时写入空快照。</param>
        /// <returns>找到池时返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool TryGetInfo(PoolKey key, out PoolInfo info)
        {
            return CurrentOrThrow.TryGetInfo(key, out info);
        }

        /// <summary>取指定池的信息快照；池不存在时返回空快照。主拍调用，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <returns>池快照或空快照。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static PoolInfo GetInfo(PoolKey key)
        {
            return CurrentOrThrow.GetInfo(key);
        }

        /// <summary>按创建顺序拷贝所有池的快照到调用方缓冲区。主拍调用，不分配。</summary>
        /// <param name="destination">目标缓冲区，由调用方准备。</param>
        /// <returns>实际写入的快照数量。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int CopyInfos(Span<PoolInfo> destination)
        {
            return CurrentOrThrow.CopyInfos(destination);
        }

        /// <summary>
        /// 销毁指定池。池里还有借出对象时拒绝并返回 InUse；可以先用信息快照的 CanDestroy 判断。
        /// 属于冷路径，会调用销毁回调。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">写出调用结束后的池快照。</param>
        /// <returns>销毁结果。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static PoolDestroyResult DestroyPool(PoolKey key, out PoolInfo info)
        {
            return CurrentOrThrow.DestroyPool(key, out info);
        }

        /// <summary>销毁所有没有借出对象的池。仍有借出对象的池保持不动。属于冷路径。</summary>
        /// <returns>实际销毁的池数量。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static int DestroyAll()
        {
            return CurrentOrThrow.DestroyAll();
        }

        /// <summary>调整指定池的缓存上限。调低会立即销毁多出的缓存对象。属于冷路径。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="maxSize">新的上限；-1 表示无限大。</param>
        /// <returns>找到池并设置成功返回 true。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static bool SetMaxSize(PoolKey key, int maxSize)
        {
            return CurrentOrThrow.SetMaxSize(key, maxSize);
        }

        /// <summary>内置 List 池取一个空列表。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <returns>空列表，用完通过 <see cref="ReturnList{T}"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static List<T> RentList<T>()
        {
            return CurrentOrThrow.RentList<T>();
        }

        /// <summary>把列表归还到内置 List 池；归还前清空内容。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <param name="list">要归还的列表，不得为 null。</param>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void ReturnList<T>(List<T> list)
        {
            CurrentOrThrow.ReturnList(list);
        }

        /// <summary>内置 Dictionary 池取一个空字典。热路径，正常路径零分配。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <returns>空字典，用完通过 <see cref="ReturnDictionary{TKey,TValue}"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static Dictionary<TKey, TValue> RentDictionary<TKey, TValue>()
            where TKey : notnull
        {
            return CurrentOrThrow.RentDictionary<TKey, TValue>();
        }

        /// <summary>把字典归还到内置 Dictionary 池；归还前清空内容。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <param name="dictionary">要归还的字典，不得为 null。</param>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void ReturnDictionary<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
            where TKey : notnull
        {
            CurrentOrThrow.ReturnDictionary(dictionary);
        }

        /// <summary>内置 HashSet 池取一个空集合。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空集合，用完通过 <see cref="ReturnHashSet{T}"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static HashSet<T> RentHashSet<T>()
        {
            return CurrentOrThrow.RentHashSet<T>();
        }

        /// <summary>把集合归还到内置 HashSet 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="set">要归还的集合，不得为 null。</param>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void ReturnHashSet<T>(HashSet<T> set)
        {
            CurrentOrThrow.ReturnHashSet(set);
        }

        /// <summary>内置 Queue 池取一个空队列。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空队列，用完通过 <see cref="ReturnQueue{T}"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static Queue<T> RentQueue<T>()
        {
            return CurrentOrThrow.RentQueue<T>();
        }

        /// <summary>把队列归还到内置 Queue 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="queue">要归还的队列，不得为 null。</param>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void ReturnQueue<T>(Queue<T> queue)
        {
            CurrentOrThrow.ReturnQueue(queue);
        }

        /// <summary>内置 Stack 池取一个空栈。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空栈，用完通过 <see cref="ReturnStack{T}"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static Stack<T> RentStack<T>()
        {
            return CurrentOrThrow.RentStack<T>();
        }

        /// <summary>把栈归还到内置 Stack 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="stack">要归还的栈，不得为 null。</param>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void ReturnStack<T>(Stack<T> stack)
        {
            CurrentOrThrow.ReturnStack(stack);
        }

        /// <summary>内置 StringBuilder 池取一个空构建器。热路径，正常路径零分配。</summary>
        /// <returns>长度为 0 的构建器，用完通过 <see cref="ReturnStringBuilder"/> 归还。</returns>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static StringBuilder RentStringBuilder()
        {
            return CurrentOrThrow.RentStringBuilder();
        }

        /// <summary>把构建器归还到内置 StringBuilder 池；归还前把长度置 0。</summary>
        /// <param name="builder">要归还的构建器，不得为 null。</param>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        public static void ReturnStringBuilder(StringBuilder builder)
        {
            CurrentOrThrow.ReturnStringBuilder(builder);
        }

        /// <summary>
        /// 装入对象池服务。只由 Runtime 组合根在构造期调用一次，业务代码不调用。
        /// 同一实例重复调用是空操作。
        /// </summary>
        /// <param name="service">对象池服务，不得为 null。调用方保留所有权，本类型不释放。</param>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> 为 null。</exception>
        /// <exception cref="InvalidOperationException">已经装入了另一个实例。</exception>
        public static void Initialize(IPoolService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (_service != null && !ReferenceEquals(_service, service))
            {
                throw new InvalidOperationException("对象池服务已初始化，先关闭已安装的组合根。");
            }

            _service = service;
        }

        /// <summary>
        /// 卸下对象池服务。只由组合根在停止 Tick、关闭池模块之后调用；只清引用，不释放实例。
        /// 未初始化时是空操作。
        /// </summary>
        public static void Shutdown()
        {
            _service = null;
        }

        /// <summary>
        /// 检查能否装入给定服务：未初始化或就是同一实例。供组合根在成组装入前预检，
        /// 避免一个模块装上、另一个模块冲突时留下半装状态。
        /// </summary>
        /// <param name="service">待装入的服务，可为 null；null 视为不能装入。</param>
        /// <returns>可以安全调用 <see cref="Initialize"/> 时返回 true。</returns>
        internal static bool IsCompatible(IPoolService? service)
        {
            return service != null && (_service == null || ReferenceEquals(_service, service));
        }

        /// <summary>取已装入的服务。未初始化时抛异常，避免调用方静默拿到空服务。</summary>
        /// <exception cref="InvalidOperationException">组合根还没调用 <see cref="Initialize"/>。</exception>
        private static IPoolService CurrentOrThrow
        {
            get
            {
                IPoolService? service = _service;
                if (service == null)
                {
                    throw new InvalidOperationException(
                        "对象池服务未初始化：Runtime 组合根先调用 PoolService.Initialize(service)。");
                }

                return service;
            }
        }
    }
}
