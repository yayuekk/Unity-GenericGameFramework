using GameFramework.Save;

namespace GameFramework.Runtime.Save
{
    /// <summary>
    /// 分节编解码器，位于 Runtime。C# 业务模块用它把内存里的强类型状态和存档树里的某个顶层分节互相转换，
    /// 和 Lua 直接读写文档树并存，这就是混合分节模型。
    /// <para>
    /// 职责：一个实现只负责一个顶层分节，<see cref="Write"/> 把当前状态写进新文档，
    /// <see cref="Read"/> 把文档内容刷回内存状态。不碰文件、校验、加密和槽位，那些由存档模块完成。
    /// </para>
    /// <para>
    /// 寿命：由业务模块在启动期创建并注册，存档模块只保存引用，不释放实现；注册后一直生效到注销或模块关闭。
    /// </para>
    /// <para>
    /// 线程：两个方法都在主拍调用；<see cref="Write"/> 在提交写档的同一拍执行，之后文档交给工作线程，
    /// 所以实现里不得把可变的活对象引用留在分节里，只能写值、字符串和不可变字节数组。
    /// </para>
    /// </summary>
    public interface ISaveSectionCodec
    {
        /// <summary>本编解码器负责的顶层分节名，不得为空，注册后不可更改。</summary>
        string SectionName { get; }

        /// <summary>
        /// 把当前内存状态写进分节。每次写档都会调用一次，传入的是新建文档里的空分节，
        /// 实现只需要写当前值，不必清理旧内容。抛出的异常由存档模块捕获并记为写档失败。
        /// </summary>
        /// <param name="section">本次要填充的顶层分节，不得为 null，归存档模块持有。</param>
        void Write(SaveSection section);

        /// <summary>
        /// 把分节内容刷回内存状态。老档缺字段时必须用默认值继续，不能抛异常，否则整个读档被判失败。
        /// 抛出的异常由存档模块捕获并记为读档失败。
        /// </summary>
        /// <param name="section">从存档还原出的顶层分节，不得为 null，归调用方持有。</param>
        void Read(SaveSection section);
    }
}
