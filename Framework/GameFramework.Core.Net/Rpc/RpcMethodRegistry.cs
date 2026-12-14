using System;
using System.Collections.Generic;

namespace GameFramework.Net
{
    /// <summary>
    /// RPC 方法注册表，位于 Core.Net。启动期把 gRPC 风格的方法路径 <c>/package.Service/Method</c>
    /// 转成稳定的 32 位 <see cref="RpcMethodId"/>，客户端和服务器各自注册同一份路径就得到同一编号，
    /// 不依赖注册顺序，也不需要生成代码或共享整数表。
    /// <para>
    /// 层：Core.Net 的冷路径配置原语。客户端和服务器共用一份注册表；运行期调用只看编号，
    /// 路径字符串只在注册、日志和诊断时使用。
    /// </para>
    /// <para>
    /// 寿命与分配：字典和路径字符串在构造与 <see cref="Register(string)"/> 时分配，属于启动期长生命；
    /// 注册一次后运行期不再增长。查询是字典查找，不分配。
    /// </para>
    /// <para>
    /// 线程：注册只在启动期主线程调用；查询可以任意线程只读。不要一边注册一边调度调用。
    /// </para>
    /// </summary>
    public sealed class RpcMethodRegistry
    {
        /// <summary>默认可注册的方法数量。</summary>
        public const int DefaultCapacity = 256;

        /// <summary>路径到编号的映射，注册后不再修改。</summary>
        private readonly Dictionary<string, RpcMethodId> _byPath;

        /// <summary>编号到路径的映射，供日志和诊断反查，注册后不再修改。</summary>
        private readonly Dictionary<int, string> _byId;

        /// <summary>可注册的方法数量上限，构造时确定。</summary>
        private readonly int _capacity;

        /// <summary>
        /// 创建方法注册表。构造属于启动期分配，一次确定容量，运行期不扩容。
        /// </summary>
        /// <param name="capacity">可注册的方法数量上限，必须大于 0。</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 小于等于 0。</exception>
        public RpcMethodRegistry(int capacity = DefaultCapacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "RPC 方法注册表容量必须大于 0。");
            }

            _capacity = capacity;
            _byPath = new Dictionary<string, RpcMethodId>(capacity, StringComparer.Ordinal);
            _byId = new Dictionary<int, string>(capacity);
        }

        /// <summary>已经注册的方法数量。</summary>
        public int Count
        {
            get { return _byPath.Count; }
        }

        /// <summary>可注册的方法数量上限，构造时确定。</summary>
        public int Capacity
        {
            get { return _capacity; }
        }

        /// <summary>
        /// 按路径注册方法并返回编号。路径已经注册时返回原编号；容量满或哈希冲突时抛异常。
        /// 冷路径，允许分配。只在启动期调用。
        /// </summary>
        /// <param name="path">方法路径，形如 <c>/package.Service/Method</c>，只允许 ASCII 字母、数字、点、下划线、减号和两个斜杠分隔段。</param>
        /// <returns>路径对应的稳定方法编号。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        /// <exception cref="ArgumentException">路径格式非法。</exception>
        /// <exception cref="InvalidOperationException">容量已满，或不同路径哈希到同一个编号。</exception>
        public RpcMethodId Register(string path)
        {
            return Register(path, new RpcMethodId(ComputePathHash(path)));
        }

        /// <summary>
        /// 用调用方指定的编号注册方法，供跨语言或跨进程约定固定编号时使用。同一路径重复注册同一编号是空操作。
        /// 冷路径，允许分配。只在启动期调用。
        /// </summary>
        /// <param name="path">方法路径，形如 <c>/package.Service/Method</c>。</param>
        /// <param name="id">方法编号，必须有效。</param>
        /// <returns>注册后的方法编号。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        /// <exception cref="ArgumentException">路径格式非法。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> 无效。</exception>
        /// <exception cref="InvalidOperationException">容量已满，或路径、编号已经被另一个方法占用。</exception>
        public RpcMethodId Register(string path, RpcMethodId id)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (!id.IsValid)
            {
                throw new ArgumentOutOfRangeException(nameof(id), "RPC 方法编号必须大于 0。");
            }

            if (!ValidatePath(path))
            {
                throw new ArgumentException("RPC 方法路径必须是 /Service/Method 形式，只允许 ASCII 字母、数字、点、下划线和减号。", nameof(path));
            }

            if (_byPath.TryGetValue(path, out RpcMethodId existing))
            {
                if (existing.Value != id.Value)
                {
                    throw new InvalidOperationException("RPC 方法路径已经以另一个编号注册：" + path);
                }

                return existing;
            }

            if (_byId.TryGetValue(id.Value, out string? usedBy))
            {
                throw new InvalidOperationException(
                    "RPC 方法编号 " + id.Value + " 已经被 " + usedBy + " 占用，路径 " + path + " 请改用 Register(path) 的哈希编号或换一个固定编号。");
            }

            if (_byPath.Count >= _capacity)
            {
                throw new InvalidOperationException(
                    "RPC 方法注册表已满，容量 " + _capacity + "；请在启动期调大 RpcMethodRegistry 容量。");
            }

            _byPath.Add(path, id);
            _byId.Add(id.Value, path);
            return id;
        }

        /// <summary>
        /// 按路径查询已注册的方法编号。任意线程只读，不分配。
        /// </summary>
        /// <param name="path">方法路径，不得为 null。</param>
        /// <param name="id">找到时写入方法编号，否则写入无效编号。</param>
        /// <returns>路径已经注册时返回 true。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> 为 null。</exception>
        public bool TryGetMethodId(string path, out RpcMethodId id)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            return _byPath.TryGetValue(path, out id);
        }

        /// <summary>
        /// 按编号反查路径，供日志和诊断使用。任意线程只读，不分配。
        /// </summary>
        /// <param name="id">方法编号。</param>
        /// <param name="path">找到时写入方法路径，否则写入 null。</param>
        /// <returns>编号已经注册时返回 true。</returns>
        public bool TryGetPath(RpcMethodId id, out string? path)
        {
            return _byId.TryGetValue(id.Value, out path);
        }

        /// <summary>
        /// 计算方法路径的稳定 32 位哈希（FNV-1a），结果裁剪成 31 位正整数。路径必须是合法 ASCII 路径，
        /// 否则返回 0。纯计算，不分配。
        /// </summary>
        /// <param name="path">方法路径。</param>
        /// <returns>1 到 int.MaxValue 的哈希；路径非法时返回 0。</returns>
        public static int ComputePathHash(string? path)
        {
            if (path == null || !ValidatePath(path))
            {
                return 0;
            }

            const uint Offset = 2166136261u;
            const uint Prime = 16777619u;
            uint hash = Offset;
            for (int i = 0; i < path.Length; i++)
            {
                hash ^= (byte)path[i];
                hash *= Prime;
            }

            int value = unchecked((int)(hash & 0x7FFFFFFFu));
            return value == 0 ? 1 : value;
        }

        /// <summary>
        /// 判断方法路径是否合法：以斜杠开头，恰好两段非空路径，只包含 ASCII 字母、数字、点、下划线和减号。
        /// 纯计算，不分配。
        /// </summary>
        /// <param name="path">待校验路径，可为 null。</param>
        /// <returns>合法返回 true。</returns>
        public static bool ValidatePath(string? path)
        {
            if (path == null || path.Length < 2 || path.Length > RpcProtocol.MaxPathLength)
            {
                return false;
            }

            if (path[0] != '/')
            {
                return false;
            }

            int separator = path.IndexOf('/', 1);
            if (separator <= 1 || separator >= path.Length - 1)
            {
                return false;
            }

            for (int i = 1; i < path.Length; i++)
            {
                char current = path[i];
                if (current == '/')
                {
                    if (i != separator)
                    {
                        return false;
                    }

                    continue;
                }

                bool allowed = (current >= 'a' && current <= 'z') ||
                               (current >= 'A' && current <= 'Z') ||
                               (current >= '0' && current <= '9') ||
                               current == '.' || current == '_' || current == '-';
                if (!allowed)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
