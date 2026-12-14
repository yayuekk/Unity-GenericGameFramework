using System;

namespace GameFramework.Event
{
    /// <summary>
    /// 一个事件参数槽，位于 Core。保存一个布尔、整数、浮点、字符串或任意引用值，
    /// 由 <see cref="EventData"/> 最多内联 15 个。结构体，创建和读取都不产生堆分配。
    /// <para>
    /// 层：Core 值类型，事件系统、Runtime 门面和 Unity 层共用。默认值是
    /// <see cref="EventArgType.None"/>，表示槽位没有内容。
    /// </para>
    /// <para>
    /// 寿命：作为 <see cref="EventData"/> 的字段随事件一起复制；事件系统不持有它的所有权，
    /// 字符串和对象引用由调用方保证在回调期间仍然有效。
    /// </para>
    /// <para>
    /// 线程：值类型，可跨线程复制；事件回调本身仍在主拍执行。
    /// </para>
    /// </summary>
    public readonly struct EventArg : IEquatable<EventArg>
    {
        /// <summary>参数值的原始位。整数、布尔和浮点都放在这里，引用类型不使用。</summary>
        private readonly long _value;

        /// <summary>字符串或任意对象引用。基本类型和空槽为 null。</summary>
        private readonly object? _reference;

        /// <summary>参数类型，决定 <see cref="_value"/> 和 <see cref="_reference"/> 的解释方式。</summary>
        private readonly EventArgType _type;

        /// <summary>创建一个参数槽。只由隐式转换和 <see cref="FromObject"/> 调用。</summary>
        /// <param name="type">参数类型。</param>
        /// <param name="value">基本类型的位值，引用类型传 0。</param>
        /// <param name="reference">引用值，基本类型传 null。</param>
        private EventArg(EventArgType type, long value, object? reference)
        {
            _type = type;
            _value = value;
            _reference = reference;
        }

        /// <summary>参数类型。读取前先用它确认槽位内容，避免拿错访问方法。</summary>
        public EventArgType Type
        {
            get { return _type; }
        }

        /// <summary>槽位是否没有值。空槽、null 字符串和 null 对象都返回 true；false 布尔值不算空。</summary>
        public bool IsNull
        {
            get
            {
                if (_type == EventArgType.None)
                {
                    return true;
                }

                return (_type == EventArgType.String || _type == EventArgType.Object) && _reference == null;
            }
        }

        /// <summary>把槽位当成布尔值读取。</summary>
        /// <returns>创建时传入的布尔值。</returns>
        /// <exception cref="InvalidOperationException">槽位类型不是 <see cref="EventArgType.Bool"/>。</exception>
        public bool AsBool()
        {
            RequireType(EventArgType.Bool, "布尔值");
            return _value != 0;
        }

        /// <summary>把槽位当成 32 位有符号整数读取。</summary>
        /// <returns>创建时传入的整数。</returns>
        /// <exception cref="InvalidOperationException">槽位类型不是 <see cref="EventArgType.Int"/>。</exception>
        public int AsInt()
        {
            RequireType(EventArgType.Int, "32 位整数");
            return unchecked((int)_value);
        }

        /// <summary>把槽位当成 64 位有符号整数读取。</summary>
        /// <returns>创建时传入的长整数。</returns>
        /// <exception cref="InvalidOperationException">槽位类型不是 <see cref="EventArgType.Long"/>。</exception>
        public long AsLong()
        {
            RequireType(EventArgType.Long, "64 位整数");
            return _value;
        }

        /// <summary>把槽位当成单精度浮点数读取。</summary>
        /// <returns>创建时传入的单精度值。</returns>
        /// <exception cref="InvalidOperationException">槽位类型不是 <see cref="EventArgType.Float"/>。</exception>
        public float AsFloat()
        {
            RequireType(EventArgType.Float, "单精度浮点数");
            return BitConverter.Int32BitsToSingle(unchecked((int)_value));
        }

        /// <summary>把槽位当成双精度浮点数读取。</summary>
        /// <returns>创建时传入的双精度值。</returns>
        /// <exception cref="InvalidOperationException">槽位类型不是 <see cref="EventArgType.Double"/>。</exception>
        public double AsDouble()
        {
            RequireType(EventArgType.Double, "双精度浮点数");
            return BitConverter.Int64BitsToDouble(_value);
        }

        /// <summary>把槽位当成字符串读取。</summary>
        /// <returns>创建时传入的字符串，可能为 null。</returns>
        /// <exception cref="InvalidOperationException">槽位类型不是 <see cref="EventArgType.String"/>。</exception>
        public string? AsString()
        {
            RequireType(EventArgType.String, "字符串");
            return (string?)_reference;
        }

        /// <summary>把槽位当成任意对象读取。</summary>
        /// <returns>创建时传入的对象，可能为 null。</returns>
        /// <exception cref="InvalidOperationException">槽位类型不是 <see cref="EventArgType.Object"/>。</exception>
        public object? AsObject()
        {
            RequireType(EventArgType.Object, "对象");
            return _reference;
        }

        /// <summary>用任意引用类型创建参数槽。属于冷路径，不分配；null 会保存成空对象槽。</summary>
        /// <param name="value">参数对象，可为 null。</param>
        /// <returns>类型为 <see cref="EventArgType.Object"/> 的参数槽。</returns>
        public static EventArg FromObject(object? value)
        {
            return new EventArg(EventArgType.Object, 0L, value);
        }

        /// <summary>把一个布尔值隐式转成参数槽。不分配、不装箱。</summary>
        /// <param name="value">布尔值。</param>
        public static implicit operator EventArg(bool value)
        {
            return new EventArg(EventArgType.Bool, value ? 1L : 0L, null);
        }

        /// <summary>把一个 32 位整数隐式转成参数槽。不分配、不装箱。</summary>
        /// <param name="value">整数。</param>
        public static implicit operator EventArg(int value)
        {
            return new EventArg(EventArgType.Int, value, null);
        }

        /// <summary>把一个 64 位整数隐式转成参数槽。不分配、不装箱。</summary>
        /// <param name="value">长整数。</param>
        public static implicit operator EventArg(long value)
        {
            return new EventArg(EventArgType.Long, value, null);
        }

        /// <summary>把一个单精度浮点数隐式转成参数槽，按位保存。不分配、不装箱。</summary>
        /// <param name="value">单精度值。</param>
        public static implicit operator EventArg(float value)
        {
            return new EventArg(EventArgType.Float, BitConverter.SingleToInt32Bits(value), null);
        }

        /// <summary>把一个双精度浮点数隐式转成参数槽，按位保存。不分配、不装箱。</summary>
        /// <param name="value">双精度值。</param>
        public static implicit operator EventArg(double value)
        {
            return new EventArg(EventArgType.Double, BitConverter.DoubleToInt64Bits(value), null);
        }

        /// <summary>把一个字符串隐式转成参数槽。不分配；null 保存成空字符串槽。</summary>
        /// <param name="value">字符串，可为 null。</param>
        public static implicit operator EventArg(string? value)
        {
            return new EventArg(EventArgType.String, 0L, value);
        }

        /// <summary>判断两个参数槽的类型和值是否相同。</summary>
        /// <param name="other">另一个参数槽。</param>
        /// <returns>类型和值都相同时返回 true。</returns>
        public bool Equals(EventArg other)
        {
            if (_type != other._type || _value != other._value)
            {
                return false;
            }

            if (_type == EventArgType.String || _type == EventArgType.Object)
            {
                return Equals(_reference, other._reference);
            }

            return true;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            return obj is EventArg other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            int referenceHash = _reference == null ? 0 : _reference.GetHashCode();
            return (((int)_type * 397) ^ _value.GetHashCode()) * 397 ^ referenceHash;
        }

        /// <summary>判断两个参数槽是否相同。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>类型和值都相同时返回 true。</returns>
        public static bool operator ==(EventArg left, EventArg right)
        {
            return left.Equals(right);
        }

        /// <summary>判断两个参数槽是否不同。</summary>
        /// <param name="left">左操作数。</param>
        /// <param name="right">右操作数。</param>
        /// <returns>类型或值不同时返回 true。</returns>
        public static bool operator !=(EventArg left, EventArg right)
        {
            return !left.Equals(right);
        }

        /// <summary>校验槽位类型，不匹配时抛出明确的编程错误。</summary>
        /// <param name="expected">期望的类型。</param>
        /// <param name="name">给异常消息用的中文名称。</param>
        /// <exception cref="InvalidOperationException">槽位类型与期望不一致。</exception>
        private void RequireType(EventArgType expected, string name)
        {
            if (_type != expected)
            {
                throw new InvalidOperationException(
                    "事件参数类型不匹配：期望" + name + "，实际是 " + _type + "。");
            }
        }
    }
}
