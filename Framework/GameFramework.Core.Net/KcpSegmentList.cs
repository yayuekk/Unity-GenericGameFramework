namespace GameFramework.Net
{
    /// <summary>
    /// KCP 内部使用的双向链表，位于 Core.Net。提供发送队列、接收队列、发送重传窗口和
    /// 接收重排窗口需要的 O(1) 头尾操作，以及接收窗口按序列号插入。
    /// <para>
    /// 寿命与分配：只维护节点指针，不分配节点；节点由 <see cref="KcpCore"/> 池化。
    /// </para>
    /// </summary>
    internal sealed class KcpSegmentList
    {
        /// <summary>头节点；空链表为 null。</summary>
        internal KcpSegment? Head;

        /// <summary>尾节点；空链表为 null。</summary>
        internal KcpSegment? Tail;

        /// <summary>当前节点数量。</summary>
        internal int Count;

        /// <summary>把节点追加到尾部。</summary>
        /// <param name="segment">节点，不得为 null，且不能已经在其它链表里。</param>
        internal void PushBack(KcpSegment segment)
        {
            segment.Prev = Tail;
            segment.Next = null;
            if (Tail == null)
            {
                Head = segment;
            }
            else
            {
                Tail.Next = segment;
            }

            Tail = segment;
            Count++;
        }

        /// <summary>取出头节点。</summary>
        /// <returns>头节点；空链表为 null。取出后节点不再属于本链表。</returns>
        internal KcpSegment? PopFront()
        {
            KcpSegment? segment = Head;
            if (segment == null)
            {
                return null;
            }

            Head = segment.Next;
            if (Head == null)
            {
                Tail = null;
            }
            else
            {
                Head.Prev = null;
            }

            segment.Next = null;
            segment.Prev = null;
            Count--;
            return segment;
        }

        /// <summary>从链表中移除一个节点。节点不属于本链表时返回 false。</summary>
        /// <param name="segment">要移除的节点，不得为 null。</param>
        /// <returns>找到并移除时返回 true。</returns>
        internal bool Remove(KcpSegment segment)
        {
            KcpSegment? previous = segment.Prev;
            KcpSegment? next = segment.Next;
            if (previous == null)
            {
                if (!ReferenceEquals(Head, segment))
                {
                    return false;
                }

                Head = next;
            }
            else
            {
                previous.Next = next;
            }

            if (next == null)
            {
                if (!ReferenceEquals(Tail, segment))
                {
                    return false;
                }

                Tail = previous;
            }
            else
            {
                next.Prev = previous;
            }

            segment.Prev = null;
            segment.Next = null;
            Count--;
            return true;
        }

        /// <summary>
        /// 按序列号升序插入接收重排窗口。已有相同序列号时拒绝插入，节点仍归调用方。
        /// </summary>
        /// <param name="segment">要插入的节点，不得为 null。</param>
        /// <returns>插入成功返回 true；序列号重复返回 false。</returns>
        internal bool InsertOrdered(KcpSegment segment)
        {
            KcpSegment? current = Tail;
            while (current != null && (int)(current.Sn - segment.Sn) > 0)
            {
                current = current.Prev;
            }

            if (current != null && current.Sn == segment.Sn)
            {
                return false;
            }

            if (current == null)
            {
                segment.Prev = null;
                segment.Next = Head;
                if (Head == null)
                {
                    Tail = segment;
                }
                else
                {
                    Head.Prev = segment;
                }

                Head = segment;
            }
            else
            {
                segment.Prev = current;
                segment.Next = current.Next;
                if (current.Next == null)
                {
                    Tail = segment;
                }
                else
                {
                    current.Next.Prev = segment;
                }

                current.Next = segment;
            }

            Count++;
            return true;
        }
    }
}
