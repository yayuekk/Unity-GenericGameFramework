using System;

namespace GameFramework.Event
{
    /// <summary>
    /// 一次事件携带的参数，位于 Core。最多内联 15 个 <see cref="EventArg"/>，
    /// 没有参数时等于 <see cref="Empty"/>。值类型，随事件一起复制，不产生堆分配。
    /// <para>
    /// 层：Core 值类型，由 <see cref="EventSystem"/> 传给 <see cref="IEventListener"/>，
    /// 也出现在延迟、条件和队列槽位里。
    /// </para>
    /// <para>
    /// 寿命：创建它的调用方持有；事件队列内部保存一份副本，回调期间以 <c>in</c> 传入，
    /// 回调结束后不再引用。字符串和对象引用仍由调用方保证有效。
    /// </para>
    /// <para>
    /// 线程：值类型，可跨线程复制；回调只在主拍执行。
    /// </para>
    /// </summary>
    public readonly struct EventData
    {
        /// <summary>第 1 个参数槽。</summary>
        private readonly EventArg _arg0;

        /// <summary>第 2 个参数槽。</summary>
        private readonly EventArg _arg1;

        /// <summary>第 3 个参数槽。</summary>
        private readonly EventArg _arg2;

        /// <summary>第 4 个参数槽。</summary>
        private readonly EventArg _arg3;

        /// <summary>第 5 个参数槽。</summary>
        private readonly EventArg _arg4;

        /// <summary>第 6 个参数槽。</summary>
        private readonly EventArg _arg5;

        /// <summary>第 7 个参数槽。</summary>
        private readonly EventArg _arg6;

        /// <summary>第 8 个参数槽。</summary>
        private readonly EventArg _arg7;

        /// <summary>第 9 个参数槽。</summary>
        private readonly EventArg _arg8;

        /// <summary>第 10 个参数槽。</summary>
        private readonly EventArg _arg9;

        /// <summary>第 11 个参数槽。</summary>
        private readonly EventArg _arg10;

        /// <summary>第 12 个参数槽。</summary>
        private readonly EventArg _arg11;

        /// <summary>第 13 个参数槽。</summary>
        private readonly EventArg _arg12;

        /// <summary>第 14 个参数槽。</summary>
        private readonly EventArg _arg13;

        /// <summary>第 15 个参数槽。</summary>
        private readonly EventArg _arg14;

        /// <summary>有效参数数量，范围 0 到 15。</summary>
        private readonly int _count;

        /// <summary>没有参数的默认值。无参数事件使用它，不分配。</summary>
        public static EventData Empty
        {
            get { return default; }
        }

        /// <summary>有效参数数量，范围 0 到 15。小于这个数量的下标才有意义。</summary>
        public int Count
        {
            get { return _count; }
        }

        /// <summary>是否没有参数。</summary>
        public bool IsEmpty
        {
            get { return _count == 0; }
        }

        /// <summary>第 1 个参数槽。</summary>
        public EventArg Arg0
        {
            get { return _arg0; }
        }

        /// <summary>第 2 个参数槽。</summary>
        public EventArg Arg1
        {
            get { return _arg1; }
        }

        /// <summary>第 3 个参数槽。</summary>
        public EventArg Arg2
        {
            get { return _arg2; }
        }

        /// <summary>第 4 个参数槽。</summary>
        public EventArg Arg3
        {
            get { return _arg3; }
        }

        /// <summary>第 5 个参数槽。</summary>
        public EventArg Arg4
        {
            get { return _arg4; }
        }

        /// <summary>第 6 个参数槽。</summary>
        public EventArg Arg5
        {
            get { return _arg5; }
        }

        /// <summary>第 7 个参数槽。</summary>
        public EventArg Arg6
        {
            get { return _arg6; }
        }

        /// <summary>第 8 个参数槽。</summary>
        public EventArg Arg7
        {
            get { return _arg7; }
        }

        /// <summary>第 9 个参数槽。</summary>
        public EventArg Arg8
        {
            get { return _arg8; }
        }

        /// <summary>第 10 个参数槽。</summary>
        public EventArg Arg9
        {
            get { return _arg9; }
        }

        /// <summary>第 11 个参数槽。</summary>
        public EventArg Arg10
        {
            get { return _arg10; }
        }

        /// <summary>第 12 个参数槽。</summary>
        public EventArg Arg11
        {
            get { return _arg11; }
        }

        /// <summary>第 13 个参数槽。</summary>
        public EventArg Arg12
        {
            get { return _arg12; }
        }

        /// <summary>第 14 个参数槽。</summary>
        public EventArg Arg13
        {
            get { return _arg13; }
        }

        /// <summary>第 15 个参数槽。</summary>
        public EventArg Arg14
        {
            get { return _arg14; }
        }

        /// <summary>按下标读取参数槽。</summary>
        /// <param name="index">参数下标，范围 0 到 14。</param>
        /// <returns>对应位置的参数槽。</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> 不在 0 到 14 之间。</exception>
        public EventArg this[int index]
        {
            get
            {
                switch (index)
                {
                    case 0:
                        return _arg0;
                    case 1:
                        return _arg1;
                    case 2:
                        return _arg2;
                    case 3:
                        return _arg3;
                    case 4:
                        return _arg4;
                    case 5:
                        return _arg5;
                    case 6:
                        return _arg6;
                    case 7:
                        return _arg7;
                    case 8:
                        return _arg8;
                    case 9:
                        return _arg9;
                    case 10:
                        return _arg10;
                    case 11:
                        return _arg11;
                    case 12:
                        return _arg12;
                    case 13:
                        return _arg13;
                    case 14:
                        return _arg14;
                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(index), "事件参数下标必须是 0 到 14。");
                }
            }
        }

        /// <summary>创建携带 1 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <returns>参数数量为 1 的事件数据。</returns>
        public static EventData Create(EventArg arg0)
        {
            return new EventData(1, arg0);
        }

        /// <summary>创建携带 2 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <returns>参数数量为 2 的事件数据。</returns>
        public static EventData Create(EventArg arg0, EventArg arg1)
        {
            return new EventData(2, arg0, arg1);
        }

        /// <summary>创建携带 3 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <returns>参数数量为 3 的事件数据。</returns>
        public static EventData Create(EventArg arg0, EventArg arg1, EventArg arg2)
        {
            return new EventData(3, arg0, arg1, arg2);
        }

        /// <summary>创建携带 4 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <returns>参数数量为 4 的事件数据。</returns>
        public static EventData Create(EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3)
        {
            return new EventData(4, arg0, arg1, arg2, arg3);
        }

        /// <summary>创建携带 5 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <returns>参数数量为 5 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4)
        {
            return new EventData(5, arg0, arg1, arg2, arg3, arg4);
        }

        /// <summary>创建携带 6 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <returns>参数数量为 6 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5)
        {
            return new EventData(6, arg0, arg1, arg2, arg3, arg4, arg5);
        }

        /// <summary>创建携带 7 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <returns>参数数量为 7 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6)
        {
            return new EventData(7, arg0, arg1, arg2, arg3, arg4, arg5, arg6);
        }

        /// <summary>创建携带 8 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <returns>参数数量为 8 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7)
        {
            return new EventData(8, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7);
        }

        /// <summary>创建携带 9 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <param name="arg8">第 9 个参数。</param>
        /// <returns>参数数量为 9 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7, EventArg arg8)
        {
            return new EventData(9, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8);
        }

        /// <summary>创建携带 10 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <param name="arg8">第 9 个参数。</param>
        /// <param name="arg9">第 10 个参数。</param>
        /// <returns>参数数量为 10 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7, EventArg arg8, EventArg arg9)
        {
            return new EventData(10, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9);
        }

        /// <summary>创建携带 11 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <param name="arg8">第 9 个参数。</param>
        /// <param name="arg9">第 10 个参数。</param>
        /// <param name="arg10">第 11 个参数。</param>
        /// <returns>参数数量为 11 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7, EventArg arg8, EventArg arg9, EventArg arg10)
        {
            return new EventData(11, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10);
        }

        /// <summary>创建携带 12 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <param name="arg8">第 9 个参数。</param>
        /// <param name="arg9">第 10 个参数。</param>
        /// <param name="arg10">第 11 个参数。</param>
        /// <param name="arg11">第 12 个参数。</param>
        /// <returns>参数数量为 12 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7, EventArg arg8, EventArg arg9, EventArg arg10, EventArg arg11)
        {
            return new EventData(
                12, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11);
        }

        /// <summary>创建携带 13 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <param name="arg8">第 9 个参数。</param>
        /// <param name="arg9">第 10 个参数。</param>
        /// <param name="arg10">第 11 个参数。</param>
        /// <param name="arg11">第 12 个参数。</param>
        /// <param name="arg12">第 13 个参数。</param>
        /// <returns>参数数量为 13 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7, EventArg arg8, EventArg arg9, EventArg arg10, EventArg arg11,
            EventArg arg12)
        {
            return new EventData(
                13, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12);
        }

        /// <summary>创建携带 14 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <param name="arg8">第 9 个参数。</param>
        /// <param name="arg9">第 10 个参数。</param>
        /// <param name="arg10">第 11 个参数。</param>
        /// <param name="arg11">第 12 个参数。</param>
        /// <param name="arg12">第 13 个参数。</param>
        /// <param name="arg13">第 14 个参数。</param>
        /// <returns>参数数量为 14 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7, EventArg arg8, EventArg arg9, EventArg arg10, EventArg arg11,
            EventArg arg12, EventArg arg13)
        {
            return new EventData(
                14, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12, arg13);
        }

        /// <summary>创建携带 15 个参数的事件数据。</summary>
        /// <param name="arg0">第 1 个参数。</param>
        /// <param name="arg1">第 2 个参数。</param>
        /// <param name="arg2">第 3 个参数。</param>
        /// <param name="arg3">第 4 个参数。</param>
        /// <param name="arg4">第 5 个参数。</param>
        /// <param name="arg5">第 6 个参数。</param>
        /// <param name="arg6">第 7 个参数。</param>
        /// <param name="arg7">第 8 个参数。</param>
        /// <param name="arg8">第 9 个参数。</param>
        /// <param name="arg9">第 10 个参数。</param>
        /// <param name="arg10">第 11 个参数。</param>
        /// <param name="arg11">第 12 个参数。</param>
        /// <param name="arg12">第 13 个参数。</param>
        /// <param name="arg13">第 14 个参数。</param>
        /// <param name="arg14">第 15 个参数。</param>
        /// <returns>参数数量为 15 的事件数据。</returns>
        public static EventData Create(
            EventArg arg0, EventArg arg1, EventArg arg2, EventArg arg3, EventArg arg4, EventArg arg5,
            EventArg arg6, EventArg arg7, EventArg arg8, EventArg arg9, EventArg arg10, EventArg arg11,
            EventArg arg12, EventArg arg13, EventArg arg14)
        {
            return new EventData(
                15, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, arg10, arg11, arg12, arg13,
                arg14);
        }

        /// <summary>
        /// 一次写满全部参数槽。只由 <see cref="Create(EventArg)"/> 系列调用；
        /// 未传的参数保持 <see cref="EventArgType.None"/>。
        /// </summary>
        /// <param name="count">有效参数数量。</param>
        /// <param name="arg0">第 1 个参数槽。</param>
        /// <param name="arg1">第 2 个参数槽。</param>
        /// <param name="arg2">第 3 个参数槽。</param>
        /// <param name="arg3">第 4 个参数槽。</param>
        /// <param name="arg4">第 5 个参数槽。</param>
        /// <param name="arg5">第 6 个参数槽。</param>
        /// <param name="arg6">第 7 个参数槽。</param>
        /// <param name="arg7">第 8 个参数槽。</param>
        /// <param name="arg8">第 9 个参数槽。</param>
        /// <param name="arg9">第 10 个参数槽。</param>
        /// <param name="arg10">第 11 个参数槽。</param>
        /// <param name="arg11">第 12 个参数槽。</param>
        /// <param name="arg12">第 13 个参数槽。</param>
        /// <param name="arg13">第 14 个参数槽。</param>
        /// <param name="arg14">第 15 个参数槽。</param>
        private EventData(
            int count,
            EventArg arg0 = default,
            EventArg arg1 = default,
            EventArg arg2 = default,
            EventArg arg3 = default,
            EventArg arg4 = default,
            EventArg arg5 = default,
            EventArg arg6 = default,
            EventArg arg7 = default,
            EventArg arg8 = default,
            EventArg arg9 = default,
            EventArg arg10 = default,
            EventArg arg11 = default,
            EventArg arg12 = default,
            EventArg arg13 = default,
            EventArg arg14 = default)
        {
            _count = count;
            _arg0 = arg0;
            _arg1 = arg1;
            _arg2 = arg2;
            _arg3 = arg3;
            _arg4 = arg4;
            _arg5 = arg5;
            _arg6 = arg6;
            _arg7 = arg7;
            _arg8 = arg8;
            _arg9 = arg9;
            _arg10 = arg10;
            _arg11 = arg11;
            _arg12 = arg12;
            _arg13 = arg13;
            _arg14 = arg14;
        }
    }
}
