using System;
using UnityEngine;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// 资源后端端口，位于 Unity 层。资源模块只通过本接口加载资源，不直接调用 Addressables、
    /// <c>Resources</c> 或 AssetBundle API；换后端只需要换一个实现，引用计数、实例池和公开接口不动。
    /// <para>
    /// 当前只有 <see cref="AddressablesResourceBackend"/> 一个实现。键的语义由实现决定：Addressables
    /// 实现使用 Addressables 地址，键必须在 Addressables 分组里登记过。
    /// </para>
    /// <para>
    /// 寿命与分配：后端由 <c>UnityRuntimeBootstrap</c> 在启动期创建一次，和资源模块同寿命；
    /// 每次加载额外分配一个租约对象，属于冷路径。
    /// </para>
    /// <para>
    /// 线程：只允许 Unity 主线程调用。异步加载的完成回调由引擎回到主线程，实现不得自行开线程。
    /// 加载失败不抛异常，通过 <see cref="IResourceLease.Error"/> 和 <c>onFailed</c> 报告。
    /// </para>
    /// </summary>
    public interface IResourceBackend
    {
        /// <summary>
        /// 同步加载资源。会阻塞主线程直到完成，只能用于启动期或过场等冷路径，热路径不要调用。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">后端定义的资源键，不得为 null 或空字符串。调用方保留字符串所有权。</param>
        /// <returns>
        /// 已完成的租约；加载失败时租约的 <see cref="IResourceLease.Asset"/> 为 null，
        /// <see cref="IResourceLease.Error"/> 写清原因。返回的租约由调用方负责 <see cref="IResourceLease.Release"/>。
        /// </returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> 为 null 或空字符串。</exception>
        IResourceLease Load<T>(string key)
            where T : UnityEngine.Object;

        /// <summary>
        /// 异步加载资源，完成后在 Unity 主线程回调一次。失败只回调 <paramref name="onFailed"/>，
        /// 两个回调不会同时触发，也不会触发多次。
        /// </summary>
        /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
        /// <param name="key">后端定义的资源键，不得为 null 或空字符串。调用方保留字符串所有权。</param>
        /// <param name="onLoaded">成功回调，不得为 null。收到的资源由租约持有，调用方不得销毁。</param>
        /// <param name="onFailed">失败回调，可为 null。参数是失败原因，调用方不得修改或长期持有。</param>
        /// <returns>
        /// 加载租约，从调用开始就有效；调用方可以立即保存并在取消时 <see cref="IResourceLease.Release"/>。
        /// 租约由调用方负责释放。
        /// </returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> 为 null 或空字符串。</exception>
        /// <exception cref="ArgumentNullException"><paramref name="onLoaded"/> 为 null。</exception>
        IResourceLease LoadAsync<T>(string key, Action<T> onLoaded, Action<string> onFailed)
            where T : UnityEngine.Object;
    }
}
