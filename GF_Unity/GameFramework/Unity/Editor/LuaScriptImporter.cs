using System.IO;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace GameFramework.Unity.EditorTools
{
    /// <summary>
    /// <c>.lua</c> 文件的导入器，位于 Unity 编辑器程序集。Unity 默认把未知扩展名导入成
    /// <see cref="DefaultAsset"/>，无法用 <see cref="TextAsset"/> 的 API 读内容，也无法被 Addressables
    /// 按文本资源加载；这里把 <c>.lua</c> 导入成名为 script 的 <see cref="TextAsset"/> 子对象，
    /// 让它能被 Addressables 正常寻址、被 <c>AddressablesLuaScriptSource</c> 读成字节。
    /// <para>
    /// 职责：只做扩展名到 <see cref="TextAsset"/> 的映射，不解析 Lua、不改写内容。
    /// 文件内容按 UTF-8 读取，BOM 由 .NET 的读取器剥掉，运行期还会再剥一次作为保险。
    /// </para>
    /// <para>
    /// 寿命与分配：只在编辑器导入资产时运行，每次导入分配一个字符串和一份文本；
    /// 导入结果由 Unity 持有，不进构建产物，也不参与运行期热路径。
    /// </para>
    /// <para>线程：由 Unity 资产导入管线在编辑器里调用，没有锁。</para>
    /// </summary>
    [ScriptedImporter(Version, "lua")]
    public sealed class LuaScriptImporter : ScriptedImporter
    {
        /// <summary>导入器版本。修改导入逻辑（例如换编码）时加一，Unity 会重新导入全部 <c>.lua</c>。</summary>
        private const int Version = 1;

        /// <summary>子对象名。导入结果的主对象就是这个 <see cref="TextAsset"/>。</summary>
        private const string MainObjectName = "script";

        /// <summary>
        /// 把 <c>.lua</c> 文件读成文本并登记成主对象。读取失败时写 Error 并返回，不生成半成品资源。
        /// </summary>
        /// <param name="ctx">Unity 提供的导入上下文，不得为 null；本方法只向它登记对象。</param>
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string text;
            try
            {
                text = File.ReadAllText(ctx.assetPath, Encoding.UTF8);
            }
            catch (System.Exception exception)
            {
                ctx.LogImportError("读取 Lua 脚本失败：" + exception.Message);
                return;
            }

            TextAsset asset = new TextAsset(text);
            // 用文件名当显示名，Profiler 和依赖窗口里能直接看出是哪个脚本。
            asset.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            ctx.AddObjectToAsset(MainObjectName, asset);
            ctx.SetMainObject(asset);
        }
    }
}
