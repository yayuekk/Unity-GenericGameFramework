using System;

namespace GameFramework.Pool
{
    /// <summary>
    /// 一个对象池的条目生命周期定义，位于 Core。把工厂和三个回调打包成值类型，注册池时按值传给
    /// <see cref="ObjectPool{T}"/>；池只保存其中的委托引用，不保存本结构。没有注册自定义生命周期时，
    /// <see cref="Default"/> 用无参构造工厂，并在条目实现 <see cref="IPoolable"/> 时自动接上三个回调。
    /// <para>
    /// 分配：结构体本身不分配；传入的委托由调用方创建，反复注册请缓存到字段。默认生命周期里的委托是
    /// 每个类型一份的静态缓存，只在首次使用时建一次。
    /// </para>
    /// <para>线程：只在主拍使用；回调由对象池在主拍调用。</para>
    /// </summary>
    /// <typeparam name="T">池中条目的引用类型。</typeparam>
    public readonly struct PoolItemLifecycle<T>
        where T : class
    {
        /// <summary>默认生命周期：无参构造加 <see cref="IPoolable"/> 回调。每个类型只构建一次。</summary>
        private static readonly PoolItemLifecycle<T> DefaultValue = BuildDefault();

        /// <summary>
        /// 创建条目生命周期。工厂必须是池在缓存为空时创建新对象的唯一入口。
        /// </summary>
        /// <param name="create">创建新条目的工厂，不得为 null。由池调用，返回的对象交给池持有。</param>
        /// <param name="onRent">取出时回调，可为 null。对象池只保存引用，不拥有委托目标。</param>
        /// <param name="onReturn">归还前回调，可为 null。对象池只保存引用，不拥有委托目标。</param>
        /// <param name="onDestroy">对象不再被池保留时回调，可为 null。对象池只保存引用，不拥有委托目标。</param>
        /// <exception cref="ArgumentNullException"><paramref name="create"/> 为 null。</exception>
        public PoolItemLifecycle(
            Func<T> create,
            Action<T>? onRent = null,
            Action<T>? onReturn = null,
            Action<T>? onDestroy = null)
        {
            if (create == null)
            {
                throw new ArgumentNullException(nameof(create));
            }

            Create = create;
            OnRent = onRent;
            OnReturn = onReturn;
            OnDestroy = onDestroy;
        }

        /// <summary>默认生命周期：无参构造工厂；条目实现 <see cref="IPoolable"/> 时自动带上三个回调。</summary>
        public static PoolItemLifecycle<T> Default
        {
            get { return DefaultValue; }
        }

        /// <summary>创建新条目的工厂。默认结构体里为 null，注册前由对象池校验。</summary>
        public Func<T> Create { get; }

        /// <summary>取出时回调，可为 null。</summary>
        public Action<T>? OnRent { get; }

        /// <summary>归还前回调，可为 null。</summary>
        public Action<T>? OnReturn { get; }

        /// <summary>对象不再被池保留时回调，可为 null。</summary>
        public Action<T>? OnDestroy { get; }

        /// <summary>
        /// 构建默认生命周期。没有无参构造函数的类型会得到一个只抛出明确说明的工厂，
        /// 这样「归还已有对象」仍然可用，只有真正需要新建时才会失败并提示先注册工厂。
        /// </summary>
        /// <returns>该类型的默认生命周期。</returns>
        private static PoolItemLifecycle<T> BuildDefault()
        {
            Func<T> create = PoolFactoryCache<T>.Create;
            if (typeof(IPoolable).IsAssignableFrom(typeof(T)))
            {
                return new PoolItemLifecycle<T>(
                    create,
                    item => ((IPoolable)item).OnRent(),
                    item => ((IPoolable)item).OnReturn(),
                    item => ((IPoolable)item).OnDestroy());
            }

            return new PoolItemLifecycle<T>(create);
        }

        /// <summary>
        /// 每个条目类型一份的默认工厂缓存，位于 Core。第一次使用时检查无参构造函数并建一个静态委托，
        /// 之后取默认生命周期不再分配，也不重复反射。
        /// </summary>
        /// <typeparam name="TItem">池中条目的引用类型。</typeparam>
        private static class PoolFactoryCache<TItem>
            where TItem : class
        {
            /// <summary>默认工厂。无参构造可用时调用 <see cref="Activator.CreateInstance{T}"/>，否则抛出说明。</summary>
            public static readonly Func<TItem> Create = Build();

            /// <summary>构建默认工厂。只在静态初始化时执行一次，属于冷路径。</summary>
            /// <returns>可用的工厂，或一个抛出明确说明的工厂。</returns>
            private static Func<TItem> Build()
            {
                Type type = typeof(TItem);
                if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) == null)
                {
                    return ThrowMissingFactory;
                }

                return CreateInstance;
            }

            /// <summary>调用无参构造创建条目。由池在缓存为空时调用。</summary>
            /// <returns>新的条目实例。</returns>
            private static TItem CreateInstance()
            {
                return Activator.CreateInstance<TItem>();
            }

            /// <summary>类型没有无参构造时使用的工厂：抛出可操作的异常，提示先注册自定义工厂。</summary>
            /// <returns>不会返回，总是抛异常。</returns>
            /// <exception cref="InvalidOperationException">类型没有可用的无参构造函数。</exception>
            private static TItem ThrowMissingFactory()
            {
                throw new InvalidOperationException(
                    "类型 " + typeof(TItem).FullName + " 没有无参构造函数，不能自动创建；" +
                    "先调用 PoolManager.Register 或 PoolService.Register 注册带工厂的生命周期。");
            }
        }
    }
}
