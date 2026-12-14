using System;
using GameFramework.Event;
using UnityEngine;

namespace GameFramework.Unity.Event
{
    /// <summary>
    /// Unity 层的 owner 校验器，位于 Unity。Core 事件系统在派发前和每拍扫描时调用它，
    /// 用 <see cref="UnityEngine.Object"/> 重载的 <c>== null</c> 判断 GameObject、Component、
    /// ScriptableObject 是否已经被销毁，从而自动移除没手动取消的订阅和事件。
    /// <para>
    /// 层：实现 Core 的 <see cref="IEventOwnerValidator"/>，把引擎销毁语义注入 Core；Core 不引用
    /// <c>UnityEngine</c>。Unity 宿主在 <c>UnityRuntimeBootstrap</c> 里创建一份并放进
    /// <see cref="EventOptions.OwnerValidator"/>。
    /// </para>
    /// <para>
    /// 寿命：启动期创建，事件系统只保存引用；由创建者持有到运行时关闭。无状态，可复用。
    /// </para>
    /// <para>线程：只能由 Unity 主线程调用，和其他 Unity API 一样不加锁。</para>
    /// </summary>
    public sealed class UnityEventOwnerValidator : IEventOwnerValidator
    {
        /// <summary>可选的下一级校验器，可为 null。用于串联宿主自己的失效规则。</summary>
        private readonly IEventOwnerValidator _inner;

        /// <summary>
        /// 创建 Unity owner 校验器。先判断 Unity 对象是否已销毁，再交给可选的下级校验器。
        /// </summary>
        /// <param name="inner">下级校验器，可为 null。本类型只保存引用，不释放它。</param>
        public UnityEventOwnerValidator(IEventOwnerValidator inner = null)
        {
            _inner = inner;
        }

        /// <summary>
        /// 判断 owner 是否仍然有效。Unity 对象已被销毁时返回 false；其余 owner 交给下级校验器，
        /// 没有下级校验器时返回 true。只在主线程调用，不分配。
        /// </summary>
        /// <param name="owner">待检查的 owner，不得为 null。事件系统只保存引用，不释放它。</param>
        /// <returns>owner 仍有效返回 true；Unity 对象已销毁或下级校验器判定失效时返回 false。</returns>
        public bool IsAlive(object owner)
        {
            if (owner == null)
            {
                return false;
            }

            if (owner is UnityEngine.Object unityObject && unityObject == null)
            {
                return false;
            }

            IEventOwnerValidator inner = _inner;
            return inner == null || inner.IsAlive(owner);
        }
    }
}
