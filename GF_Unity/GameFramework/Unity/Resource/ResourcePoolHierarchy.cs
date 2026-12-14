using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameFramework.Unity.Resource
{
    /// <summary>
    /// Unity 资源池的场景层级，位于 Unity 层。创建一个常驻的 <c>GameFramework</c> 根节点并放进
    /// <c>DontDestroyOnLoad</c>，在它下面挂一个 <c>PoolSystem</c> 节点，再按对象池名称在
    /// <c>PoolSystem</c> 下创建各自的根节点。UI 预制体的池根节点使用 <see cref="RectTransform"/>，
    /// 普通预制体使用 <see cref="Transform"/>，避免池根节点缺少矩形时把界面元素的锚点算错。
    /// <para>
    /// 职责：只负责创建、查找和销毁池根节点，不加载资源、不实例化预制体、不参与对象池算法。
    /// 由 <see cref="ResourceModule"/> 在构造时创建一次；模块自己创建时由模块在关闭时销毁，
    /// 外部传入时所有权仍归外部。
    /// </para>
    /// <para>
    /// 寿命与分配：根节点、<c>PoolSystem</c> 节点和名字到节点的查找表都在构造时一次分配，属于启动期长生命；
    /// 每个池第一次创建时分配一个根节点，属于冷路径。查找池根节点是字典查找，不分配。销毁后所有成员
    /// 返回 null 或空操作。根节点跨场景常驻，换场景不会连带删除池里的实例。
    /// </para>
    /// <para>线程：只允许 Unity 主线程创建、查找和销毁，没有锁。</para>
    /// </summary>
    public sealed class ResourcePoolHierarchy
    {
        /// <summary>常驻根节点的名字。所有资源池根节点都在它下面。</summary>
        public const string RootName = "GameFramework";

        /// <summary>对象池根节点容器的名字，挂在 <see cref="RootName"/> 节点下。</summary>
        public const string PoolSystemName = "PoolSystem";

        /// <summary>池名称到节点和引用次数的查找表。键是调用方给的原始名称，不是清理后的显示名。</summary>
        private readonly Dictionary<string, PoolRoot> _roots;

        /// <summary>常驻根节点。销毁后置为 null，避免对已经销毁的对象继续操作。</summary>
        private GameObject _root;

        /// <summary>对象池根节点的父节点。销毁后置为 null。</summary>
        private Transform _poolSystem;

        /// <summary>是否已经销毁。销毁后所有创建和查找都是空操作。</summary>
        private bool _isDestroyed;

        /// <summary>
        /// 创建 <c>GameFramework</c> 常驻根和 <c>PoolSystem</c> 容器。属于启动期分配，之后创建池根节点是冷路径。
        /// 编辑模式下不调用 <c>DontDestroyOnLoad</c>，避免 Unity 报错。
        /// </summary>
        public ResourcePoolHierarchy()
        {
            _roots = new Dictionary<string, PoolRoot>(8);

            _root = new GameObject(RootName);
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            GameObject poolSystem = new GameObject(PoolSystemName);
            poolSystem.transform.SetParent(_root.transform, false);
            _poolSystem = poolSystem.transform;
        }

        /// <summary>常驻根节点的 Transform；销毁后为 null。</summary>
        public Transform Root
        {
            get { return _root == null ? null : _root.transform; }
        }

        /// <summary><c>PoolSystem</c> 容器的 Transform；销毁后为 null。</summary>
        public Transform PoolSystem
        {
            get { return _poolSystem; }
        }

        /// <summary>当前存在的池根节点数量。诊断用，直接读字典计数。</summary>
        public int PoolRootCount
        {
            get { return _roots.Count; }
        }

        /// <summary>是否已经销毁。</summary>
        public bool IsDestroyed
        {
            get { return _isDestroyed; }
        }

        /// <summary>
        /// 取一个对象池的根节点，没有时按名称创建。同一个名称多次调用返回同一个节点并累加引用次数；
        /// 引用次数由 <see cref="ReleasePoolRoot"/> 扣减，归零时销毁节点。
        /// </summary>
        /// <param name="poolName">
        /// 对象池名称，不得为 null 或空白。节点显示名会把路径分隔符换成下划线，查找仍按原始名称。
        /// 调用方保留字符串所有权。
        /// </param>
        /// <param name="rectTransform">
        /// true 表示这个池装的是 UI 预制体，根节点用 <see cref="RectTransform"/>；
        /// false 表示普通预制体，根节点用 <see cref="Transform"/>。
        /// </param>
        /// <returns>池根节点的 Transform；本层级已销毁时返回 null。</returns>
        /// <exception cref="ArgumentException"><paramref name="poolName"/> 为 null 或空白。</exception>
        public Transform GetPoolRoot(string poolName, bool rectTransform)
        {
            if (string.IsNullOrWhiteSpace(poolName))
            {
                throw new ArgumentException("对象池名称不能为空。", nameof(poolName));
            }

            if (_isDestroyed || _poolSystem == null)
            {
                return null;
            }

            PoolRoot root;
            if (_roots.TryGetValue(poolName, out root))
            {
                // 节点被外部销毁时重建，避免把已经失效的 Transform 交给对象池。
                if (root.Transform == null)
                {
                    _roots.Remove(poolName);
                }
                else
                {
                    root.ReferenceCount++;
                    return root.Transform;
                }
            }

            if (_root == null)
            {
                return null;
            }

            GameObject node = rectTransform
                ? new GameObject(SanitizeName(poolName), typeof(RectTransform))
                : new GameObject(SanitizeName(poolName));
            Transform nodeTransform = node.transform;
            nodeTransform.SetParent(_poolSystem, false);

            if (rectTransform)
            {
                RectTransform rect = (RectTransform)nodeTransform;
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = Vector2.zero;
                rect.anchoredPosition3D = Vector3.zero;
                rect.localRotation = Quaternion.identity;
                rect.localScale = Vector3.one;
            }

            root = new PoolRoot(nodeTransform, rectTransform);
            _roots.Add(poolName, root);
            return nodeTransform;
        }

        /// <summary>
        /// 尝试取一个已经存在的池根节点，不创建也不增加引用次数。诊断和归还路径使用。
        /// </summary>
        /// <param name="poolName">对象池名称，可为 null。</param>
        /// <param name="root">找到时写入 Transform；没找到时写入 null。</param>
        /// <returns>找到池根节点时返回 true。</returns>
        public bool TryGetPoolRoot(string poolName, out Transform root)
        {
            root = null;
            if (_isDestroyed || poolName == null)
            {
                return false;
            }

            PoolRoot poolRoot;
            if (!_roots.TryGetValue(poolName, out poolRoot))
            {
                return false;
            }

            root = poolRoot.Transform;
            return root != null;
        }

        /// <summary>
        /// 归还一个池根节点的引用，引用次数归零时销毁节点。已经销毁的层级或找不到的名称是空操作。
        /// 销毁池时由 <see cref="ResourceModule"/> 调用，业务不调用。
        /// </summary>
        /// <param name="poolName">对象池名称，可为 null。</param>
        public void ReleasePoolRoot(string poolName)
        {
            if (_isDestroyed || poolName == null)
            {
                return;
            }

            PoolRoot root;
            if (!_roots.TryGetValue(poolName, out root))
            {
                return;
            }

            root.ReferenceCount--;
            if (root.ReferenceCount > 0)
            {
                return;
            }

            _roots.Remove(poolName);
            Transform transform = root.Transform;
            if (transform == null)
            {
                return;
            }

            // 池销毁前已经清空缓存；残留的子对象是漏归还的实例，一起销毁，避免跨场景常驻。
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(transform.gameObject);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(transform.gameObject);
            }
        }

        /// <summary>
        /// 销毁整个层级，包括 <c>GameFramework</c> 根节点和所有池根节点。由创建者调用一次；
        /// 重复调用是空操作。销毁后 <see cref="GetPoolRoot"/> 返回 null。
        /// </summary>
        public void Destroy()
        {
            if (_isDestroyed)
            {
                return;
            }

            _isDestroyed = true;
            _roots.Clear();
            _poolSystem = null;

            GameObject root = _root;
            _root = null;
            if (root == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(root);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 把池名称转成节点显示名。Unity 的节点名不能带路径分隔符，这里统一换成下划线；
        /// 空白名称由调用方提前拒绝。
        /// </summary>
        /// <param name="poolName">原始池名称，不得为 null。</param>
        /// <returns>可用于节点的显示名。</returns>
        private static string SanitizeName(string poolName)
        {
            return poolName.Replace('/', '_').Replace('\\', '_');
        }

        /// <summary>
        /// 一个池根节点的记录，位于 Unity 层。保存 Transform 和引用次数，引用归零时销毁节点。
        /// 由 <see cref="ResourcePoolHierarchy"/> 独占，节点销毁时随记录移除。
        /// </summary>
        private sealed class PoolRoot
        {
            /// <summary>节点 Transform；节点被外部销毁后为 null。</summary>
            public readonly Transform Transform;

            /// <summary>节点是否是 <see cref="RectTransform"/>，用于诊断。</summary>
            public readonly bool IsRectTransform;

            /// <summary>引用次数。取根节点加一，归还池减一，归零时销毁节点。</summary>
            public int ReferenceCount;

            /// <summary>创建一条池根节点记录。</summary>
            /// <param name="transform">节点 Transform，不得为 null。</param>
            /// <param name="isRectTransform">是否是 UI 根节点。</param>
            public PoolRoot(Transform transform, bool isRectTransform)
            {
                Transform = transform;
                IsRectTransform = isRectTransform;
                ReferenceCount = 1;
            }
        }
    }
}
