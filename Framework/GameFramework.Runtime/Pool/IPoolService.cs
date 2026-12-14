using System;
using System.Collections.Generic;
using System.Text;
using GameFramework.Pool;

namespace GameFramework.Runtime.Pool
{
    /// <summary>
    /// 对上层暴露的对象池服务，位于 Runtime。Unity、XLua、Lua 和服务器通过静态类 <see cref="PoolService"/>
    /// 取到本接口，不直接创建 <see cref="PoolManager"/>，也不自己维护池表。
    /// <para>
    /// 实现由 Runtime 组合根在启动期创建并持有。自动建池、引用计数、空闲清空、上限截断、分帧预热和
    /// 信息查询都在 Core 的 <see cref="PoolManager"/> 里；本接口只负责转发，并让上层不接触 Core 原语。
    /// </para>
    /// <para>
    /// 线程：所有成员只在主拍调用，没有锁。取还对象属于热路径，正常路径零分配；注册、销毁和信息查询属于冷路径。
    /// </para>
    /// </summary>
    public interface IPoolService
    {
        /// <summary>当前存在的池数量，不含已经销毁的。</summary>
        int PoolCount { get; }

        /// <summary>管理器累计时钟秒数，由组合根每拍推进。</summary>
        double TotalSeconds { get; }

        /// <summary>最近一拍用于分帧预热的预算系数，0 到 1 之间。</summary>
        float BudgetFactor { get; }

        /// <summary>等待分帧预热的池数量。</summary>
        int PrewarmQueueCount { get; }

        /// <summary>最近一拍实际创建的分帧预热对象数量。</summary>
        int LastPrewarmCount { get; }

        /// <summary>累计创建的分帧预热对象数量。</summary>
        long TotalPrewarmCreated { get; }

        /// <summary>预算端口抛异常的累计次数。</summary>
        int BudgetFailureCount { get; }

        /// <summary>
        /// 注册一个对象池。键已存在、池数量达到上限或组合根已关闭时返回 false 并写 Warning。
        /// 属于冷路径，不分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">同一类型下的变体编号，默认池使用 0。</param>
        /// <param name="lifecycle">工厂和生命周期回调，工厂不得为 null。委托由调用方创建，本服务不释放委托目标。</param>
        /// <param name="options">池配置，可为 null；null 时使用组合根的管理器默认值。</param>
        /// <returns>注册成功返回 true。</returns>
        bool Register<T>(int variant, in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
            where T : class;

        /// <summary>用默认变体 0 注册对象池。语义与带变体的重载一致。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="lifecycle">工厂和生命周期回调，工厂不得为 null。</param>
        /// <param name="options">池配置，可为 null。</param>
        /// <returns>注册成功返回 true。</returns>
        bool Register<T>(in PoolItemLifecycle<T> lifecycle, PoolOptions? options = null)
            where T : class;

        /// <summary>
        /// 从指定池取一个对象，池不存在时自动创建。热路径，正常路径零分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>可用的对象，用完通过 <see cref="Return{T}(T,int)"/> 归还。</returns>
        T Rent<T>(int variant = 0)
            where T : class;

        /// <summary>
        /// 把对象归还到指定池，池不存在时自动创建。直接归还没有借出记录的对象也允许。
        /// 热路径，正常路径零分配。
        /// </summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="item">要归还的对象，不得为 null。归还后调用方不得再使用它。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        void Return<T>(T item, int variant = 0)
            where T : class;

        /// <summary>直接预热指定池到目标缓存数量，同步创建完成。属于冷路径，可能一次创建大量对象。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限按上限截断。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>本次实际创建的对象数量。</returns>
        int Prewarm<T>(int targetCount, int variant = 0)
            where T : class;

        /// <summary>安排分帧预热指定池到目标缓存数量。属于冷路径，不分配。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0；超过上限按上限截断。</param>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>已经排队或已经在队列里返回 true；目标已满足、队列满或已关闭返回 false。</returns>
        bool SchedulePrewarm<T>(int targetCount, int variant = 0)
            where T : class;

        /// <summary>按池键安排分帧预热；池不存在时返回 false。属于冷路径，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="targetCount">目标缓存数量，必须大于等于 0。</param>
        /// <returns>已经排队或已经在队列里返回 true。</returns>
        bool SchedulePrewarm(PoolKey key, int targetCount);

        /// <summary>清空指定池的缓存并销毁缓存对象，不移除池。属于冷路径，可能写日志。</summary>
        /// <param name="key">池标识。</param>
        /// <returns>实际销毁的缓存对象数量；池不存在时返回 0。</returns>
        int Clear(PoolKey key);

        /// <summary>清空指定类型默认变体池的缓存。语义与按键清空一致。</summary>
        /// <typeparam name="T">池中条目的引用类型。</typeparam>
        /// <param name="variant">变体编号，默认 0。</param>
        /// <returns>实际销毁的缓存对象数量；池不存在时返回 0。</returns>
        int Clear<T>(int variant = 0)
            where T : class;

        /// <summary>查询指定池的信息快照。主拍调用，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">找到时写入池快照；没找到时写入状态为 None 的空快照。</param>
        /// <returns>找到池时返回 true。</returns>
        bool TryGetInfo(PoolKey key, out PoolInfo info);

        /// <summary>取指定池的信息快照；池不存在时返回状态为 None 的空快照。主拍调用，不分配。</summary>
        /// <param name="key">池标识。</param>
        /// <returns>池快照或空快照。</returns>
        PoolInfo GetInfo(PoolKey key);

        /// <summary>按创建顺序拷贝所有池的快照到调用方缓冲区。主拍调用，不分配。</summary>
        /// <param name="destination">目标缓冲区，由调用方准备。</param>
        /// <returns>实际写入的快照数量。</returns>
        int CopyInfos(Span<PoolInfo> destination);

        /// <summary>
        /// 销毁指定池。池里还有借出对象时拒绝并返回 InUse；成功时清空缓存并从管理器移除。
        /// 属于冷路径，会调用销毁回调。
        /// </summary>
        /// <param name="key">池标识。</param>
        /// <param name="info">写出调用结束后的池快照；找不到时是空快照。</param>
        /// <returns>销毁结果。</returns>
        PoolDestroyResult DestroyPool(PoolKey key, out PoolInfo info);

        /// <summary>销毁所有没有借出对象的池。仍有借出对象的池保持不动。属于冷路径。</summary>
        /// <returns>实际销毁的池数量。</returns>
        int DestroyAll();

        /// <summary>调整指定池的缓存上限。调低会立即销毁多出的缓存对象。属于冷路径。</summary>
        /// <param name="key">池标识。</param>
        /// <param name="maxSize">新的上限；-1 表示无限大。</param>
        /// <returns>找到池并设置成功返回 true。</returns>
        bool SetMaxSize(PoolKey key, int maxSize);

        /// <summary>内置 List 池取一个空列表。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <returns>空列表，用完通过 <see cref="ReturnList{T}"/> 归还。</returns>
        List<T> RentList<T>();

        /// <summary>把列表归还到内置 List 池；归还前清空内容。</summary>
        /// <typeparam name="T">列表元素类型。</typeparam>
        /// <param name="list">要归还的列表，不得为 null。</param>
        void ReturnList<T>(List<T> list);

        /// <summary>内置 Dictionary 池取一个空字典。热路径，正常路径零分配。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <returns>空字典，用完通过 <see cref="ReturnDictionary{TKey,TValue}"/> 归还。</returns>
        Dictionary<TKey, TValue> RentDictionary<TKey, TValue>()
            where TKey : notnull;

        /// <summary>把字典归还到内置 Dictionary 池；归还前清空内容，保留容量和比较器。</summary>
        /// <typeparam name="TKey">键类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <param name="dictionary">要归还的字典，不得为 null。</param>
        void ReturnDictionary<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
            where TKey : notnull;

        /// <summary>内置 HashSet 池取一个空集合。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空集合，用完通过 <see cref="ReturnHashSet{T}"/> 归还。</returns>
        HashSet<T> RentHashSet<T>();

        /// <summary>把集合归还到内置 HashSet 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="set">要归还的集合，不得为 null。</param>
        void ReturnHashSet<T>(HashSet<T> set);

        /// <summary>内置 Queue 池取一个空队列。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空队列，用完通过 <see cref="ReturnQueue{T}"/> 归还。</returns>
        Queue<T> RentQueue<T>();

        /// <summary>把队列归还到内置 Queue 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="queue">要归还的队列，不得为 null。</param>
        void ReturnQueue<T>(Queue<T> queue);

        /// <summary>内置 Stack 池取一个空栈。热路径，正常路径零分配。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <returns>空栈，用完通过 <see cref="ReturnStack{T}"/> 归还。</returns>
        Stack<T> RentStack<T>();

        /// <summary>把栈归还到内置 Stack 池；归还前清空内容。</summary>
        /// <typeparam name="T">元素类型。</typeparam>
        /// <param name="stack">要归还的栈，不得为 null。</param>
        void ReturnStack<T>(Stack<T> stack);

        /// <summary>内置 StringBuilder 池取一个空构建器。热路径，正常路径零分配。</summary>
        /// <returns>长度为 0 的构建器，用完通过 <see cref="ReturnStringBuilder"/> 归还。</returns>
        StringBuilder RentStringBuilder();

        /// <summary>把构建器归还到内置 StringBuilder 池；归还前把长度置 0。</summary>
        /// <param name="builder">要归还的构建器，不得为 null。</param>
        void ReturnStringBuilder(StringBuilder builder);
    }
}
