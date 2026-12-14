using System.Collections;
using GameFramework.Unity.Coroutine;
using UnityEngine;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的协程入口，位于 XLua 层。Unity 协程需要一个 <see cref="IEnumerator"/>，Lua 侧无法直接构造，
    /// 所以这里提供最常用的等待原语，再由 Lua 把原语交给 <see cref="Run"/> 启动。
    /// <para>
    /// 职责：返回等待原语、启动和停止协程。不创建协程宿主，也不实现状态机。
    /// 寿命与分配：等待原语每次调用新建一个枚举器，属于冷路径；返回的 <see cref="Coroutine"/>
    /// 由 Lua 持有，停止后自动失效。线程：只允许 Unity 主线程调用。
    /// </para>
    /// </summary>
    public static class LuaCoroutine
    {
        /// <summary>启动一个协程，协程体必须是本类返回的等待原语或 C# 侧提供的枚举器。</summary>
        /// <param name="routine">协程体，不得为 null。</param>
        /// <returns>协程句柄；宿主未安装时返回 null。</returns>
        public static Coroutine Run(IEnumerator routine)
        {
            return routine == null ? null : CoroutineService.Run(routine);
        }

        /// <summary>停止一个协程。</summary>
        /// <param name="routine">协程句柄，可为 null。</param>
        public static void Stop(Coroutine routine)
        {
            CoroutineService.Stop(routine);
        }

        /// <summary>停止本模块启动的全部协程。</summary>
        public static void StopAll()
        {
            CoroutineService.StopAll();
        }

        /// <summary>生成一个等待指定秒数的协程体。</summary>
        /// <param name="seconds">等待秒数，必须是非负有限值。</param>
        /// <returns>可直接传给 <see cref="Run"/> 的枚举器。</returns>
        public static IEnumerator WaitSeconds(double seconds)
        {
            return CoroutineService.WaitSeconds(seconds);
        }

        /// <summary>生成一个等待到下一帧的协程体。</summary>
        /// <returns>可直接传给 <see cref="Run"/> 的枚举器。</returns>
        public static IEnumerator WaitNextFrame()
        {
            return WaitFrames(1);
        }

        /// <summary>生成一个等待若干帧的协程体。</summary>
        /// <param name="frames">帧数，小于 1 时按 1 帧处理。</param>
        /// <returns>可直接传给 <see cref="Run"/> 的枚举器。</returns>
        public static IEnumerator WaitFrames(int frames)
        {
            return new LuaFrameWait(frames < 1 ? 1 : frames);
        }

        /// <summary>等待若干帧的枚举器，位于 XLua 层。每帧返回 null，由 Unity 驱动。</summary>
        private sealed class LuaFrameWait : IEnumerator
        {
            /// <summary>还要等待的帧数，第一次 MoveNext 先消耗一帧。</summary>
            private int _remaining;

            /// <summary>创建等待体。</summary>
            /// <param name="frames">帧数，调用方已保证大于 0。</param>
            public LuaFrameWait(int frames)
            {
                _remaining = frames;
            }

            /// <summary>当前值恒为 null，Unity 协程按帧等待。</summary>
            public object Current
            {
                get { return null; }
            }

            /// <summary>消耗一帧；归零后返回 false 结束协程。</summary>
            /// <returns>还有帧要等返回 true。</returns>
            public bool MoveNext()
            {
                _remaining--;
                return _remaining > 0;
            }

            /// <summary>协程被 Stop 时清空计数。</summary>
            public void Reset()
            {
                _remaining = 0;
            }
        }
    }
}
