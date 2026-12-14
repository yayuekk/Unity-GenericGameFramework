using System.IO;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// Lua 模块名与脚本字节的共用处理，位于 Unity 层。运行期加载器和编辑器工具共用这一份，
    /// 地址与路径的写法不会出现两套。
    /// <para>
    /// 职责：把 <c>require</c> 的模块名规整成相对路径或 Addressables 地址、剥掉 UTF-8 BOM、
    /// 做目录归属判断。不读文件、不碰 Addressables。
    /// </para>
    /// <para>
    /// 分配：<see cref="ToRelativePath"/> 和 <see cref="ToAddress"/> 每次调用拼接一个字符串，
    /// <see cref="StripUtf8Bom"/> 在带 BOM 时复制一份数组；它们只在 <c>require</c> 冷路径和编辑器里出现。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用。</para>
    /// </summary>
    public static class LuaScriptPath
    {
        /// <summary>Lua 脚本扩展名。</summary>
        private const string LuaExtension = ".lua";

        /// <summary>目录入口文件名。Lua 脚本统一 PascalCase，<c>require 'core.ui'</c> 补成 <c>core/ui/Init.lua</c>。</summary>
        private const string DirectoryEntryName = "Init";

        /// <summary>
        /// 判断是不是裸脚本名，也就是 <c>LuaBehaviour</c> 检视面板里填的那种名字：非空、不含目录分隔符、
        /// 不含点、不以 <c>.lua</c> 结尾。裸脚本名同时是类名，按文件名在脚本来源里唯一查找。
        /// 不分配，可反复调用。
        /// </summary>
        /// <param name="name">待判断的名字，可为 null。</param>
        /// <returns>是裸脚本名返回 true。</returns>
        public static bool IsBareScriptName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '/' || c == '\\' || c == '.')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 从模块名、地址或文件路径里取脚本名：最后一个 <c>/</c>、<c>\</c> 或 <c>.</c> 之后的部分，
        /// 再去掉 <c>.lua</c> 后缀。<c>sample.Rotator</c>、<c>sample/Rotator</c> 和
        /// <c>Assets/Scripts/sample/Rotator.lua</c> 都得到 <c>Rotator</c>。
        /// 只在绑定失败、编辑器检查这类冷路径调用，每次分配一个字符串。
        /// </summary>
        /// <param name="moduleName">模块名、地址或路径，可为 null 或空白。</param>
        /// <returns>脚本名；输入为空时返回 null。</returns>
        public static string GetScriptName(string moduleName)
        {
            if (string.IsNullOrEmpty(moduleName))
            {
                return null;
            }

            string name = moduleName;
            if (name.EndsWith(LuaExtension, System.StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - LuaExtension.Length);
            }

            int start = 0;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '/' || c == '\\' || c == '.')
                {
                    start = i + 1;
                }
            }

            if (start > 0)
            {
                name = name.Substring(start);
            }

            return name.Length == 0 ? null : name;
        }

        /// <summary>
        /// 把模块名规整成相对路径：点换成斜杠、补 <c>.lua</c>。
        /// <c>core.Class</c> 变成 <c>core/Class.lua</c>，已经带后缀的保持不变。
        /// </summary>
        /// <param name="moduleName">Lua 传来的模块名，不得为 null 或空白。</param>
        /// <returns>相对路径，使用正斜杠。</returns>
        public static string ToRelativePath(string moduleName)
        {
            string relative = moduleName.Replace('.', '/');
            if (!relative.EndsWith(LuaExtension, System.StringComparison.OrdinalIgnoreCase))
            {
                relative += LuaExtension;
            }

            return relative;
        }

        /// <summary>
        /// 把模块名规整成「目录入口」的相对路径：<c>core/ui/Init.lua</c>。
        /// Lua 惯例里 <c>require 'core.ui'</c> 既可能对应 <c>core/ui.lua</c>，也可能对应
        /// <c>core/ui/Init.lua</c>，本框架两种都认，先试前者再试后者。
        /// </summary>
        /// <param name="moduleName">Lua 传来的模块名，不得为 null 或空白。</param>
        /// <returns>目录入口的相对路径；模块名本身以 <c>.lua</c> 结尾时返回 null。</returns>
        public static string ToInitRelativePath(string moduleName)
        {
            if (moduleName.EndsWith(LuaExtension, System.StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return moduleName.Replace('.', '/') + "/" + DirectoryEntryName + LuaExtension;
        }

        /// <summary>
        /// 把模块名规整成 Addressables 地址：点换斜杠、去掉 <c>.lua</c> 后缀。
        /// 编辑器工具写地址、运行期查地址都走这里，两边不会因为写法不同对不上。
        /// 路径里已经带斜杠时原样保留。
        /// </summary>
        /// <param name="moduleName">模块名或相对路径，不得为 null 或空白。</param>
        /// <returns>不带后缀的地址，例如 <c>core/Class</c>。</returns>
        public static string ToAddress(string moduleName)
        {
            string name = moduleName;
            if (name.EndsWith(LuaExtension, System.StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - LuaExtension.Length);
            }

            return name.Replace('.', '/');
        }

        /// <summary>
        /// 把模块名规整成「目录入口」的 Addressables 地址：<c>core.ui</c> → <c>core/ui/Init</c>。
        /// 与 <see cref="ToInitRelativePath"/> 对应，供 Addressables 来源在直连地址未命中时兜底。
        /// </summary>
        /// <param name="moduleName">Lua 传来的模块名，不得为 null 或空白。</param>
        /// <returns>目录入口地址；模块名本身以 <c>.lua</c> 结尾时返回 null。</returns>
        public static string ToInitAddress(string moduleName)
        {
            if (moduleName.EndsWith(LuaExtension, System.StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return moduleName.Replace('.', '/') + "/" + DirectoryEntryName;
        }

        /// <summary>
        /// 去掉 UTF-8 BOM。Lua 5.3 编译器不接受带 BOM 的源码。
        /// </summary>
        /// <param name="bytes">原始字节，不得为 null。本方法可能返回同一个数组。</param>
        /// <returns>去掉 BOM 后的字节；没有 BOM 时原样返回。</returns>
        public static byte[] StripUtf8Bom(byte[] bytes)
        {
            if (bytes.Length < 3 || bytes[0] != 0xEF || bytes[1] != 0xBB || bytes[2] != 0xBF)
            {
                return bytes;
            }

            byte[] trimmed = new byte[bytes.Length - 3];
            System.Buffer.BlockCopy(bytes, 3, trimmed, 0, trimmed.Length);
            return trimmed;
        }

        /// <summary>把绝对或相对路径规整成 Unity 资产路径写法（正斜杠），只用于日志和比较。</summary>
        /// <param name="path">路径，不得为 null。</param>
        /// <returns>正斜杠写法。</returns>
        public static string ToAssetPath(string path)
        {
            return path.Replace('\\', '/');
        }

        /// <summary>判断给定路径是否落在某个目录下（不区分大小写，按目录边界比较）。</summary>
        /// <param name="path">待判断的资产路径，正斜杠写法。</param>
        /// <param name="directory">目录路径，正斜杠写法，不能以斜杠结尾。</param>
        /// <returns>在目录内返回 true。</returns>
        public static bool IsUnder(string path, string directory)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(directory))
            {
                return false;
            }

            if (!path.StartsWith(directory, System.StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (path.Length == directory.Length)
            {
                return true;
            }

            return path[directory.Length] == '/';
        }

        /// <summary>拼接路径分隔符并保证使用正斜杠，避免不同平台写出的地址不一致。</summary>
        /// <param name="directory">目录，不得为 null。</param>
        /// <param name="relative">相对路径，不得为 null。</param>
        /// <returns>正斜杠连接的路径。</returns>
        public static string Combine(string directory, string relative)
        {
            return Path.Combine(directory, relative).Replace('\\', '/');
        }
    }
}
