using System;
using System.Collections.Generic;
using GameFramework.Logging;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace GameFramework.Unity.Lua
{
    /// <summary>
    /// Lua 模块地址目录，位于 Unity 层。按 Addressables 标签列出脚本地址，供启动期的
    /// <c>core.ModuleCatalog</c> 把「打了模块标签的脚本」自动合并进注册表。
    /// <para>
    /// 职责：查询一次 Addressables 目录并返回地址数组；不加载脚本内容，不创建模块，也不缓存结果。
    /// 地址就是脚本模块名把点换成斜杠，例如 <c>app/modules/Player</c>，由 Lua 侧换算成模块名。
    /// </para>
    /// <para>
    /// 谁驱动：只由 <c>LuaScript.ListModuleAddresses</c> 转发调用，启动期执行一次。
    /// 引用：本类型放在 Unity 层，因为 XLua 桥所在程序集不直接引用 Addressables。
    /// </para>
    /// <para>
    /// 分配：查询结果、去重集合和返回数组在调用时分配，属于启动期冷路径；返回值由调用方持有。
    /// Addressables 目录尚未初始化、标签没有命中或查询抛错时都返回空数组，不向调用方抛出。
    /// </para>
    /// <para>线程：只允许 Unity 主线程调用；同步等待目录会阻塞主拍，不要在运行期调用。</para>
    /// </summary>
    public static class LuaScriptCatalog
    {
        /// <summary>
        /// 列出带指定标签的 Lua 脚本地址。同一个地址只保留一次，顺序按 Addressables 返回。
        /// 查询失败只写 Warning 并返回空数组，让启动退回手写清单。
        /// </summary>
        /// <param name="label">Addressables 标签名，不得为 null 或空白；空白时返回空数组。</param>
        /// <returns>脚本地址数组，没有命中时是空数组，调用方持有。</returns>
        public static string[] ListModuleAddresses(string label)
        {
            if (string.IsNullOrEmpty(label))
            {
                return Array.Empty<string>();
            }

            if (!HasLocator())
            {
                // 工程没用 Addressables，或者目录还没就绪：直接退回手写清单，不触发一次初始化。
                return Array.Empty<string>();
            }

            AsyncOperationHandle<IList<IResourceLocation>> handle = default;
            try
            {
                // 用非泛型 IEnumerable 重载，避免 IList<object> 那个已标记过时的签名。
                System.Collections.IEnumerable keys = new object[] { label };
                handle = Addressables.LoadResourceLocationsAsync(
                    keys, Addressables.MergeMode.Union, typeof(TextAsset));
                IList<IResourceLocation> locations = handle.WaitForCompletion();
                if (handle.Status != AsyncOperationStatus.Succeeded || locations == null || locations.Count == 0)
                {
                    return Array.Empty<string>();
                }

                HashSet<string> seen = new HashSet<string>(locations.Count, StringComparer.Ordinal);
                string[] addresses = new string[locations.Count];
                int count = 0;
                for (int i = 0; i < locations.Count; i++)
                {
                    IResourceLocation location = locations[i];
                    if (location == null || string.IsNullOrEmpty(location.PrimaryKey))
                    {
                        continue;
                    }

                    if (seen.Add(location.PrimaryKey))
                    {
                        addresses[count] = location.PrimaryKey;
                        count++;
                    }
                }

                if (count == 0)
                {
                    return Array.Empty<string>();
                }

                if (count == addresses.Length)
                {
                    return addresses;
                }

                string[] trimmed = new string[count];
                Array.Copy(addresses, trimmed, count);
                return trimmed;
            }
            catch (Exception exception)
            {
                Log.Warning("列出 Lua 模块地址失败，启动期只用手写清单：{0}", exception.Message);
                return Array.Empty<string>();
            }
            finally
            {
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }
        }

        /// <summary>
        /// 判断 Addressables 是否已经有可用的目录定位器。没有定位器时不发起一次初始化，
        /// 让不用 Addressables 的宿主不额外触发资源系统；查询本身属于启动期冷路径。
        /// </summary>
        /// <returns>至少有一个非空定位器返回 true。</returns>
        private static bool HasLocator()
        {
            foreach (IResourceLocator locator in Addressables.ResourceLocators)
            {
                if (locator != null)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
