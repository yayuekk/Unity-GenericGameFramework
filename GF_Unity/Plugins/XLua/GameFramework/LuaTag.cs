using System;
using GameFramework.Logging;
using GameFramework.Runtime.Tag;
using GameFramework.Tag;

namespace GameFramework.XLua
{
    /// <summary>
    /// Lua 的标签入口，位于 XLua 层。Lua 业务只按点分标签名查询、登记和判断层级关系，
    /// 不持有 <see cref="TagId"/>，避免把 4 字节句柄散落到脚本里。
    /// <para>
    /// 职责：把标签名解析成已登记的句柄再转给 <see cref="TagService"/>。不创建标签注册表，
    /// 也不在运行期删除标签；名字解析是字典查找，属于冷路径。
    /// </para>
    /// <para>
    /// 寿命与分配：没有需要释放的状态；每次调用会做一次字符串比较和字典查找，允许分配。
    /// 需要每拍匹配时把解析结果缓存到 Lua 侧，不要反复查名字。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用，没有锁。</para>
    /// </summary>
    public static class LuaTag
    {
        /// <summary>已登记的标签数量，包含隐式父标签。</summary>
        public static int Count
        {
            get { return TagService.TagCount; }
        }

        /// <summary>标签注册表容量，由组合根在启动期确定，不扩容。</summary>
        public static int Capacity
        {
            get { return TagService.TagCapacity; }
        }

        /// <summary>按名字登记标签；缺失的父标签会被自动补齐。</summary>
        /// <param name="tagName">点分标签名，例如 <c>Unit.Player.Local</c>。</param>
        /// <returns>登记成功或已经存在返回 true；名字非法或容量满返回 false。</returns>
        public static bool Register(string tagName)
        {
            try
            {
                return TagService.Register(tagName).IsValid;
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return false;
            }
        }

        /// <summary>按名字查询标签是否已经登记。</summary>
        /// <param name="tagName">点分标签名。</param>
        /// <returns>已经登记返回 true。</returns>
        public static bool Has(string tagName)
        {
            return TryResolve(tagName, out _);
        }

        /// <summary>判断标签是否等于查询标签或是它的后代。</summary>
        /// <param name="tagName">被判断的标签名。</param>
        /// <param name="queryName">查询标签名，通常是父标签。</param>
        /// <returns>等于或属于后代返回 true；任一名字未登记返回 false。</returns>
        public static bool Matches(string tagName, string queryName)
        {
            if (!TryResolve(tagName, out TagId tag) || !TryResolve(queryName, out TagId query))
            {
                return false;
            }

            return TagService.Matches(tag, query);
        }

        /// <summary>判断标签是否是另一个标签的严格后代，不包含相等。</summary>
        /// <param name="childName">子标签名。</param>
        /// <param name="ancestorName">祖先标签名。</param>
        /// <returns>严格后代返回 true；任一名字未登记返回 false。</returns>
        public static bool IsDescendantOf(string childName, string ancestorName)
        {
            if (!TryResolve(childName, out TagId child) || !TryResolve(ancestorName, out TagId ancestor))
            {
                return false;
            }

            return TagService.IsDescendantOf(child, ancestor);
        }

        /// <summary>把标签名解析成句柄。未登记时写 Warning。</summary>
        /// <param name="tagName">点分标签名。</param>
        /// <param name="tag">解析成功时写入句柄。</param>
        /// <returns>标签已登记返回 true。</returns>
        private static bool TryResolve(string tagName, out TagId tag)
        {
            tag = TagId.Invalid;
            if (string.IsNullOrWhiteSpace(tagName))
            {
                Log.Warning("LuaTag 收到空白标签名。");
                return false;
            }

            try
            {
                if (TagService.TryGetTag(tagName, out tag))
                {
                    return true;
                }
            }
            catch (Exception exception)
            {
                Log.Error(exception);
                return false;
            }

            Log.Warning("LuaTag 标签未登记：" + tagName);
            return false;
        }
    }
}
