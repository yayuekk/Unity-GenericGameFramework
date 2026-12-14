using UnityEngine;

namespace GameFramework.Unity.Coroutine
{
    /// <summary>
    /// 协程桥的宿主组件，位于 Unity 层。挂在一个隐藏的常驻对象上，只为 Unity 的
    /// <c>StartCoroutine</c> / <c>StopCoroutine</c> 提供一个 MonoBehaviour 宿主，自身不实现任何逻辑。
    /// <para>
    /// 职责：作为协程运行的载体。由 <see cref="CoroutineModule"/> 在启动期创建，和模块同寿命。
    /// </para>
    /// <para>线程：只在 Unity 主线程使用；协程本身由 Unity 在每帧推进。</para>
    /// </summary>
    public sealed class CoroutineRunner : MonoBehaviour
    {
    }
}
