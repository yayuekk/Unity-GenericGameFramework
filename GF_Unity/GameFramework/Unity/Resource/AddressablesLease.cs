using System;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// Addressables 资源租约，位于 Unity 层。包装一次 <see cref="Addressables.LoadAssetAsync{TObject}"/>
    /// 返回的 <see cref="AsyncOperationHandle{TObject}"/>，把完成通知、进度和释放出口收敛到资源模块能用的形状。
    /// <para>
    /// 职责：持有句柄到 <see cref="Release"/> 被调用为止；完成时调用一次成功或失败回调。由
    /// <see cref="AddressablesResourceBackend"/> 创建，不对外公开。
    /// </para>
    /// <para>
    /// 寿命与分配：每次加载一个实例，属于冷路径；回调引用在触发后清空，避免继续持有业务对象。
    /// </para>
    /// <para>
    /// 线程：只在 Unity 主线程使用；完成回调由 Addressables 在 LateUpdate 阶段派发。
    /// </para>
    /// </summary>
    /// <typeparam name="T">资源类型，必须是 <see cref="UnityEngine.Object"/> 的派生类。</typeparam>
    internal sealed class AddressablesLease<T> : IResourceLease
        where T : UnityEngine.Object
    {
        /// <summary>加载句柄。释放后置为 default，避免重复 Release 触发 Addressables 警告。</summary>
        private AsyncOperationHandle<T> _handle;

        /// <summary>成功回调；触发后清空，不长期持有业务闭包。</summary>
        private Action<T> _onLoaded;

        /// <summary>失败回调；触发后清空。</summary>
        private Action<string> _onFailed;

        /// <summary>失败原因；成功时为 null。</summary>
        private string _error;

        /// <summary>是否已经释放。重复释放是空操作。</summary>
        private bool _released;

        /// <summary>
        /// 包装一个已经发起的 Addressables 句柄。
        /// </summary>
        /// <param name="handle">Addressables 句柄，必须有效。所有权转给本租约，调用方不得再释放它。</param>
        /// <param name="onLoaded">成功回调，可为 null；为 null 时表示同步加载，不订阅完成事件。</param>
        /// <param name="onFailed">失败回调，可为 null；只在传入 <paramref name="onLoaded"/> 时订阅。</param>
        public AddressablesLease(AsyncOperationHandle<T> handle, Action<T> onLoaded, Action<string> onFailed)
        {
            _handle = handle;
            _onLoaded = onLoaded;
            _onFailed = onFailed;

            if (onLoaded != null)
            {
                handle.Completed += OnCompleted;
            }
        }

        /// <summary>
        /// 加载成功后的资源；未完成、失败或已释放时为 null。引用由 Addressables 句柄持有，
        /// 租约释放前有效。
        /// </summary>
        public UnityEngine.Object Asset
        {
            get
            {
                if (_released || _error != null || !_handle.IsValid() || !_handle.IsDone)
                {
                    return null;
                }

                return _handle.Status == AsyncOperationStatus.Succeeded ? _handle.Result : null;
            }
        }

        /// <summary>加载是否已经结束；已释放的租约视为结束。</summary>
        public bool IsDone
        {
            get { return !_handle.IsValid() || _handle.IsDone; }
        }

        /// <summary>加载进度，0 到 1；已释放时为 1。</summary>
        public float Progress
        {
            get { return _handle.IsValid() ? _handle.PercentComplete : 1f; }
        }

        /// <summary>失败原因；成功或仍在加载时为 null。</summary>
        public string Error
        {
            get { return _error; }
        }

        /// <summary>
        /// 释放 Addressables 句柄。由资源模块在引用计数归零时调用；重复调用是空操作，
        /// 释放后 <see cref="Asset"/> 恒为 null。
        /// </summary>
        public void Release()
        {
            if (_released)
            {
                return;
            }

            _released = true;
            _onLoaded = null;
            _onFailed = null;

            AsyncOperationHandle<T> handle = _handle;
            _handle = default;
            if (handle.IsValid())
            {
                Addressables.Release(handle);
            }
        }

        /// <summary>
        /// 同步加载结束后写入失败原因。只在句柄已经结束时调用一次，由
        /// <see cref="AddressablesResourceBackend"/> 使用。
        /// </summary>
        /// <param name="error">失败原因，不得为 null。本租约只保存引用。</param>
        public void SetError(string error)
        {
            _error = error;
        }

        /// <summary>
        /// Addressables 完成回调：成功时调用一次 <c>onLoaded</c>，失败时调用一次 <c>onFailed</c>，
        /// 然后把两个回调清空。只在 Unity 主线程调用。
        /// </summary>
        /// <param name="handle">完成的句柄，与构造时传入的是同一份操作。</param>
        private void OnCompleted(AsyncOperationHandle<T> handle)
        {
            Action<T> onLoaded = _onLoaded;
            Action<string> onFailed = _onFailed;
            _onLoaded = null;
            _onFailed = null;

            if (_released)
            {
                return;
            }

            if (!handle.IsValid() || handle.Status != AsyncOperationStatus.Succeeded)
            {
                _error = Describe(handle);
                if (onFailed != null)
                {
                    onFailed(_error);
                }

                return;
            }

            T asset = handle.Result;
            if (asset == null)
            {
                _error = "Addressables 返回了空资源";
                if (onFailed != null)
                {
                    onFailed(_error);
                }

                return;
            }

            if (onLoaded != null)
            {
                onLoaded(asset);
            }
        }

        /// <summary>
        /// 把失败句柄转成可读原因。只在失败路径调用，允许分配。
        /// </summary>
        /// <param name="handle">失败的句柄。</param>
        /// <returns>包含异常消息的原因文本。</returns>
        private static string Describe(AsyncOperationHandle<T> handle)
        {
            if (!handle.IsValid())
            {
                return "Addressables 句柄已失效，资源可能已经被释放";
            }

            Exception exception = handle.OperationException;
            return exception == null ? "Addressables 加载失败" : exception.Message;
        }
    }
}
