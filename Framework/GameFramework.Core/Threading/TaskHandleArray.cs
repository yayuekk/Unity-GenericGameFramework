using System;

namespace GameFramework.Threading
{
    /// <summary>
    /// 最多四个前驱凭证的内联集合，位于 Core。给 <see cref="TaskGraphSystem.Submit(IGraphTask, TaskHandleArray, TaskThread)"/> 和
    /// <see cref="TaskGraphSystem.Join"/> 传递依赖，避免 <c>params</c> 和数组分配。
    /// <para>
    /// 四个前驱覆盖游戏里常见的扇入。需要更多时先 <see cref="TaskGraphSystem.Join"/> 出一个汇合节点，
    /// 再把汇合凭证当作前驱，等价于 UE 里用中间 <c>FGraphEvent</c> 串起来。
    /// </para>
    /// <para>
    /// 寿命与分配：值类型，随调用栈走，不产生堆分配。热路径上用 <see cref="Count"/> 和下标读取，
    /// 不要用接口 <c>foreach</c>。
    /// </para>
    /// </summary>
    public readonly struct TaskHandleArray
    {
        /// <summary>内联可容纳的前驱数量上限。</summary>
        public const int Capacity = 4;

        /// <summary>第 1 个前驱。未使用时为默认凭证。</summary>
        private readonly TaskHandle _h0;

        /// <summary>第 2 个前驱。未使用时为默认凭证。</summary>
        private readonly TaskHandle _h1;

        /// <summary>第 3 个前驱。未使用时为默认凭证。</summary>
        private readonly TaskHandle _h2;

        /// <summary>第 4 个前驱。未使用时为默认凭证。</summary>
        private readonly TaskHandle _h3;

        /// <summary>实际前驱数量，范围 0 到 <see cref="Capacity"/>。</summary>
        private readonly int _count;

        /// <summary>空集合。提交时表示没有前驱，节点在构造锁解开后立刻派发。</summary>
        public static TaskHandleArray Empty
        {
            get { return default; }
        }

        /// <summary>用一个前驱构造集合。</summary>
        /// <param name="first">第一个前驱。无效或已完成的凭证在提交时视为已满足。</param>
        public TaskHandleArray(TaskHandle first)
        {
            _h0 = first;
            _h1 = default;
            _h2 = default;
            _h3 = default;
            _count = 1;
        }

        /// <summary>用两个前驱构造集合。</summary>
        /// <param name="first">第一个前驱。</param>
        /// <param name="second">第二个前驱。</param>
        public TaskHandleArray(TaskHandle first, TaskHandle second)
        {
            _h0 = first;
            _h1 = second;
            _h2 = default;
            _h3 = default;
            _count = 2;
        }

        /// <summary>用三个前驱构造集合。</summary>
        /// <param name="first">第一个前驱。</param>
        /// <param name="second">第二个前驱。</param>
        /// <param name="third">第三个前驱。</param>
        public TaskHandleArray(TaskHandle first, TaskHandle second, TaskHandle third)
        {
            _h0 = first;
            _h1 = second;
            _h2 = third;
            _h3 = default;
            _count = 3;
        }

        /// <summary>用四个前驱构造集合。</summary>
        /// <param name="first">第一个前驱。</param>
        /// <param name="second">第二个前驱。</param>
        /// <param name="third">第三个前驱。</param>
        /// <param name="fourth">第四个前驱。</param>
        public TaskHandleArray(TaskHandle first, TaskHandle second, TaskHandle third, TaskHandle fourth)
        {
            _h0 = first;
            _h1 = second;
            _h2 = third;
            _h3 = fourth;
            _count = 4;
        }

        /// <summary>实际前驱数量。</summary>
        public int Count
        {
            get { return _count; }
        }

        /// <summary>按位置读取前驱。越界抛异常，属于冷路径参数错误。</summary>
        /// <param name="index">位置，从 0 到 <see cref="Count"/> 减一。</param>
        /// <returns>该位置的凭证。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> 不在有效范围。</exception>
        public TaskHandle this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index), "前驱下标超出集合长度。");
                }

                switch (index)
                {
                    case 0:
                        return _h0;
                    case 1:
                        return _h1;
                    case 2:
                        return _h2;
                    default:
                        return _h3;
                }
            }
        }
    }
}
