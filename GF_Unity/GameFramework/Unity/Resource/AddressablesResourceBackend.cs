using System;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// Addressables 资源后端，位于 Unity 层。把 Addressables 的加载句柄包装成 <see cref="IResourceLease"/>，
    /// 让资源模块按引用计数管理资源的加载与释放；本类型不认识场景、实例和界面。
    /// <para>
    /// 职责：只做「按地址加载一个资源」这一件事，同步和异步两个入口。引用计数、实例池和失败重试都在
    /// <see cref="ResourceModule"/>，本类型不缓存、不重试、不去重。
    /// </para>
    /// <para>
    /// 寿命与分配：由 <c>UnityRuntimeBootstrap</c> 在启动期创建一个实例，和资源模块同寿命；
    /// 每次加载分配一个 <see cref="AddressablesLease{T}"/>，属于冷路径。
    /// </para>
    /// <para>
    /// 线程：只在 Unity 主线程调用。同步加载会阻塞到完成，只能用在启动期或过场；异步加载的回调
    /// 由 Addressables 在 LateUpdate 阶段回到主线程。
    /// </para>
    /// </summary>
    public sealed class AddressablesResourceBackend : IResourceBackend
    {
        /// <summary>
        /// 同步加载一个 Addressables 资源。阻塞主线程直到句柄结束，失败时返回带
        /// <see cref="IResourceLease.Error"/> 的租约而不是抛异常。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">Addressables 地址，不得为 null 或空字符串。</param>
        /// <returns>已结束的租约，由调用方负责释放。</returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> 为 null 或空字符串。</exception>
        public IResourceLease Load<T>(string key)
            where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("资源键不能为空。", nameof(key));
            }

            AsyncOperationHandle<T> handle = Addressables.LoadAssetAsync<T>(key);
            T asset = handle.WaitForCompletion();
            AddressablesLease<T> lease = new AddressablesLease<T>(handle, null, null);
            if (asset == null && lease.Error == null)
            {
                lease.SetError("Addressables 同步加载失败：" + key);
            }

            return lease;
        }

        /// <summary>
        /// 异步加载一个 Addressables 资源。成功和失败各回调一次，回调在 Unity 主线程执行；
        /// 返回的租约从调用开始就有效，可以在完成前 <see cref="IResourceLease.Release"/> 取消。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">Addressables 地址，不得为 null 或空字符串。</param>
        /// <param name="onLoaded">成功回调，不得为 null。资源由租约持有，调用方不得销毁。</param>
        /// <param name="onFailed">失败回调，可为 null。参数是失败原因，调用方不得长期持有。</param>
        /// <returns>加载租约，由调用方负责释放。</returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> 为 null 或空字符串。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        public IResourceLease LoadAsync<T>(string key, Action<T> onLoaded, Action<string> onFailed)
            where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("资源键不能为空。", nameof(key));
            }

            if (onLoaded == null)
            {
                throw new ArgumentNullException(nameof(onLoaded));
            }

            AsyncOperationHandle<T> handle = Addressables.LoadAssetAsync<T>(key);
            return new AddressablesLease<T>(handle, onLoaded, onFailed);
        }
    }
}
