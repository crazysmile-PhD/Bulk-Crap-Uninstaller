/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Globalization;

namespace Klocman
{




    public struct Limited<T> : IComparable, IFormattable, IConvertible, IComparable<T>, IEquatable<T>
        where T : struct, IComparable, IFormattable, IConvertible, IComparable<T>, IEquatable<T>
    {
        T _value, _minimum, _maximum;






        public T Value
        {
            get { return _value; }
            set
            {
                _value = GetLimitedValue(value, Minimum, Maximum, ThrowOutOfRange);
            }
        }

        private static Tvalue GetLimitedValue<Tvalue>(Tvalue value, Tvalue min, Tvalue max, bool throwOutOfRange)
            where Tvalue : IComparable<Tvalue>
        {
            if (value.CompareTo(max) > 0)
            {
                if (throwOutOfRange) throw new ArgumentOutOfRangeException(nameof(value), @"New value must be equal to or in between the minimum and maximum values");
                return max;
            }
            else if (value.CompareTo(min) < 0)
            {
                if (throwOutOfRange) throw new ArgumentOutOfRangeException(nameof(value), @"New value must be equal to or in between the minimum and maximum values");
                return min;
            }
            return value;
        }





        public T Minimum
        {
            get { return _minimum; }
            set
            {
                if (value.CompareTo(_maximum) > 0)
                    throw new ArgumentOutOfRangeException(nameof(value), @"Minimum value must be lower than or equal to the maximum value");
                _minimum = value;

                if (value.CompareTo(_value) > 0)
                    _value = value;
            }
        }





        public T Maximum
        {
            get { return _maximum; }
            set
            {
                if (value.CompareTo(_minimum) < 0)
                    throw new ArgumentOutOfRangeException(nameof(value), @"Minimum value must be lower than or equal to the maximum value");
                _maximum = value;

                if (value.CompareTo(_value) < 0)
                    _value = value;
            }
        }





        public bool ThrowOutOfRange { get; set; }








        public Limited(T value, T min, T max, bool throwOutOfRange)
        {
            ThrowOutOfRange = throwOutOfRange;

            if (min.CompareTo(max) > 0)
                throw new ArgumentException("Minimum value must be lower than or equal to the maximum value");
            _minimum = min;
            _maximum = max;

            _value = GetLimitedValue(value, min, max, throwOutOfRange);
        }







        public Limited(T value, T min, T max) : this(value, min, max, false) { }





        public Limited(T max) : this(default(T), default(T), max) { }

        public int CompareTo(T other)
        {
            return _value.CompareTo(other);
        }

        public int CompareTo(object obj)
        {
            return _value.CompareTo(obj);
        }

        public bool Equals(T other)
        {
            return _value.Equals(other);
        }

        public override bool Equals(object obj)
        {
            return _value.Equals(obj);
        }

        public static bool operator ==(Limited<T> a, Limited<T> b)
        {
            return a.Equals(b);
        }

        public static bool operator !=(Limited<T> a, Limited<T> b)
        {
            return !(a == b);
        }

        public string ToString(string format, IFormatProvider formatProvider)
        {
            return _value.ToString(format, formatProvider);
        }

        public override string ToString()
        {
            return _value.ToString(CultureInfo.CurrentCulture);
        }

        public override int GetHashCode()
        {
            return _value.GetHashCode();
        }

        TypeCode IConvertible.GetTypeCode()
        {
            return _value.GetTypeCode();
        }

        bool IConvertible.ToBoolean(IFormatProvider provider)
        {
            return _value.ToBoolean(provider);
        }

        byte IConvertible.ToByte(IFormatProvider provider)
        {
            return _value.ToByte(provider);
        }

        char IConvertible.ToChar(IFormatProvider provider)
        {
            return _value.ToChar(provider);
        }

        DateTime IConvertible.ToDateTime(IFormatProvider provider)
        {
            return _value.ToDateTime(provider);
        }

        decimal IConvertible.ToDecimal(IFormatProvider provider)
        {
            return _value.ToDecimal(provider);
        }

        double IConvertible.ToDouble(IFormatProvider provider)
        {
            return _value.ToDouble(provider);
        }

        short IConvertible.ToInt16(IFormatProvider provider)
        {
            return _value.ToInt16(provider);
        }

        int IConvertible.ToInt32(IFormatProvider provider)
        {
            return _value.ToInt32(provider);
        }

        long IConvertible.ToInt64(IFormatProvider provider)
        {
            return _value.ToInt64(provider);
        }

        sbyte IConvertible.ToSByte(IFormatProvider provider)
        {
            return _value.ToSByte(provider);
        }

        float IConvertible.ToSingle(IFormatProvider provider)
        {
            return _value.ToSingle(provider);
        }

        public string ToString(IFormatProvider provider)
        {
            return _value.ToString(provider);
        }

        object IConvertible.ToType(Type conversionType, IFormatProvider provider)
        {
            return _value.ToType(conversionType, provider);
        }

        ushort IConvertible.ToUInt16(IFormatProvider provider)
        {
            return _value.ToUInt16(provider);
        }

        uint IConvertible.ToUInt32(IFormatProvider provider)
        {
            return _value.ToUInt32(provider);
        }

        ulong IConvertible.ToUInt64(IFormatProvider provider)
        {
            return _value.ToUInt64(provider);
        }
    }
}
