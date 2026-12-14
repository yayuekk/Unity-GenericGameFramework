using System;

namespace GameFramework.Runtime.Tick
{
    /// <summary>
    /// 每拍接收一次驱动的对象，位于 Runtime。给上层业务（玩法系统、界面、Lua 绑定前的 C# 系统）一个
    /// 统一的每拍入口，由 <see cref="TickDriver"/> 注册并驱动，业务不必各自持有 <c>MonoBehaviour</c> 或
    /// 自己维护帧间隔。
    /// <para>
    /// 线程：只在主拍调用，与 <see cref="TickDriver.Tick()"/> 同线程。实现里不要阻塞，也不要递归调用
    /// <see cref="TickDriver.Tick()"/>；需要计时和整点事件时用驱动器的 <see cref="TickDriver.Time"/>，
    /// 不要自己再取一份时钟。
    /// </para>
    /// <para>
    /// 回调抛出的异常由 <see cref="TickDriver"/> 捕获并写 Error 日志，其余接收者继续推进。
    /// </para>
    /// </summary>
    public interface ITickable
    {
        /// <summary>
        /// 每拍调用一次。第一次调用发生在注册之后的下一拍。
        /// </summary>
        /// <param name="deltaSeconds">本拍的有效增量，单位为秒；非法值已经被夹成 0，暂停时为 0。</param>
        void OnTick(double deltaSeconds);
    }
}
