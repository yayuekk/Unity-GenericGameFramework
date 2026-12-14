using System;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// Lua 脚本来源端口，位于 Unity 层。把「一段 Lua 源码从哪里读出来」和虚拟机的
    /// <c>require</c> 流程分开：加载器只问来源要字节，不关心是文件、Addressables 还是别的载体。
    /// <para>
    /// 职责：按模块名提供脚本字节。不解析脚本、不缓存虚拟机状态、不决定加载顺序；
    /// 多个来源的优先级由持有它们的 <c>LuaOptions</c> 决定。
    /// </para>
    /// <para>
    /// 实现约束：<see cref="TryRead"/> 在主拍同步调用，必须自己把结果准备好，不能返回「稍后再说」。
    /// Addressables 实现用同步等待完成，因此只适合启动期和冷路径。未命中返回 false 而不是抛异常，
    /// 让下一个来源继续尝试。
    /// </para>
    /// <para>
    /// 寿命与分配：来源由 `LuaOptions` 在启动期创建一次，随虚拟机存活，关闭时
    /// <see cref="Release"/>；每次命中都会分配一份脚本字节，这是 Lua 编译器的输入，属于冷路径。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public interface ILuaScriptSource
    {
        /// <summary>来源描述，用于启动日志和错误定位，例如目录列表或 Addressables 标签列表。</summary>
        string Description { get; }

        /// <summary>
        /// 读取一个模块的脚本字节。主拍同步调用，未命中返回 false 且不写日志，
        /// 由调用方继续尝试下一个来源；真正读失败（文件损坏、bundle 加载失败）写 Error 并返回 false。
        /// </summary>
        /// <param name="moduleName">Lua 传来的模块名，例如 <c>core.Class</c> 或 <c>Main</c>。本方法不修改它。</param>
        /// <param name="bytes">命中时写入脚本字节，含 BOM 的已被剥除；未命中时写入 null。由 Lua 编译器消费，本方法不保留引用。</param>
        /// <param name="resolvedName">命中时写入解析后的定位名，例如文件路径或 <c>addressable:core/Class</c>，用于错误栈；未命中时写入 null。</param>
        /// <returns>读到脚本返回 true；未命中或读取失败返回 false。</returns>
        bool TryRead(string moduleName, out byte[] bytes, out string resolvedName);

        /// <summary>
        /// 释放来源持有的资源。虚拟机拆除时调用一次，重复调用是空操作。
        /// 文件来源没有资源可释放；Addressables 来源在这里释放仍然持有的句柄。
        /// </summary>
        void Release();
    }
}
