using System;
using System.IO;
using UnityEditor;

namespace GameFramework.XLua.EditorTools
{
    /// <summary>
    /// xLua 2.1.16 的代码生成器会把 C# 的 <c>in</c> 参数写成 <c>ref</c> 传参，生成结果编译不过。
    /// 位于 XLua 层编辑器程序集，由 Unity 资源导入回调驱动，只在编辑器主线程执行，属于冷路径；
    /// 播放器不编译本类型。
    /// <para>
    /// 目前只作用于 <c>GameFrameworkRuntimeEventEventServiceWrap.cs</c> 的 <c>EventService</c>
    /// 带 <c>in EventData</c> 的重载：把 <c>ref _data</c> 改成按值传参。写法与上游生成器一致，
    /// 重新生成后会自动修正；新增其它 <c>in</c> 参数类型时要在 <c>Docs/07-XLua.md</c> 登记并扩展这里。
    /// </para>
    /// </summary>
    internal sealed class XLuaGeneratedCodeFixer : AssetPostprocessor
    {
        /// <summary>带 <c>in</c> 参数生成的包装文件名。只在导入这个文件时做文本替换。</summary>
        private const string EventWrapFileName = "GameFrameworkRuntimeEventEventServiceWrap.cs";

        /// <summary>生成器写出的错误传参片段。按值调用可以省略 <c>in</c>，替换后即可编译。</summary>
        private const string BrokenCall = ", ref _data )";

        /// <summary>替换后的按值传参片段。</summary>
        private const string FixedCall = ", _data )";

        /// <summary>
        /// Unity 资源导入回调。发现目标包装文件含错误片段时改写并重新导入；改写后片段消失，
        /// 重新导入不会再次进入替换分支。
        /// </summary>
        /// <param name="importedAssets">本次导入的资源路径，由 Unity 提供。</param>
        /// <param name="deletedAssets">本次删除的资源路径，本类型不使用。</param>
        /// <param name="movedAssets">本次移动的资源路径，本类型不使用。</param>
        /// <param name="movedFromAssetPaths">移动前的资源路径，本类型不使用。</param>
        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            for (int i = 0; i < importedAssets.Length; i++)
            {
                string path = importedAssets[i];
                if (!string.Equals(Path.GetFileName(path), EventWrapFileName, StringComparison.Ordinal))
                {
                    continue;
                }

                string text = File.ReadAllText(path);
                if (text.IndexOf(BrokenCall, StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                File.WriteAllText(path, text.Replace(BrokenCall, FixedCall));
                string fixedPath = path;
                EditorApplication.delayCall += () => AssetDatabase.ImportAsset(fixedPath);
            }
        }
    }
}
