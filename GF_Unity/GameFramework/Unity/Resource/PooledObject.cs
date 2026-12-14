using UnityEngine;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// 池化实例的标记组件，位于 Unity 层。挂在每个由 <see cref="ResourceModule"/> 创建的预制体实例上，
    /// 记录它来自哪个资源键、哪个对象池名称和哪个对象池变体，归还时用来找对池和池根节点。
    /// <para>
    /// 职责：只保存 <see cref="Key"/>、<see cref="PoolName"/> 和 <see cref="Variant"/> 三个值，
    /// 不参与生命周期，不驱动任何逻辑。由资源模块在创建实例时添加，业务可以直接读取，
    /// 用来判断实例来源、做分组统计或调试层级。
    /// </para>
    /// <para>
    /// 寿命与分配：随实例创建一次，随实例销毁而消失；组件本身属于实例的一部分，不单独归还。
    /// 三个字段都是字符串或整数引用，绑定一次后不再分配。
    /// </para>
    /// <para>线程：只在 Unity 主线程读取和绑定。</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PooledObject : MonoBehaviour
    {
        /// <summary>创建这个实例的资源键。由资源模块在创建实例时写入，之后只读。</summary>
        [SerializeField]
        private string _key;

        /// <summary>实例所在对象池的名称，对应 <c>PoolSystem</c> 下的根节点。由资源模块写入，之后只读。</summary>
        [SerializeField]
        private string _poolName;

        /// <summary>实例所在的 GameObject 池变体编号。由资源模块写入，之后只读。</summary>
        [SerializeField]
        private int _variant;

        /// <summary>创建这个实例的资源键；手工挂上的组件在没有绑定前为 null。</summary>
        public string Key
        {
            get { return _key; }
        }

        /// <summary>实例所在对象池的名称；没有绑定时为 null。</summary>
        public string PoolName
        {
            get { return _poolName; }
        }

        /// <summary>实例所在的 GameObject 池变体编号；没有绑定时为 0。</summary>
        public int Variant
        {
            get { return _variant; }
        }

        /// <summary>
        /// 写入来源键、池名称和池变体。只由 <see cref="ResourceModule"/> 在创建实例时调用一次，
        /// 业务代码不调用；重复调用会覆盖旧值。
        /// </summary>
        /// <param name="key">资源键，不得为 null。本组件只保存引用。</param>
        /// <param name="poolName">对象池名称，不得为 null。本组件只保存引用。</param>
        /// <param name="variant">对象池变体编号。</param>
        internal void Bind(string key, string poolName, int variant)
        {
            _key = key;
            _poolName = poolName;
            _variant = variant;
        }
    }
}
