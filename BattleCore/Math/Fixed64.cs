using System;

namespace BattleCore.Math
{
    /// <summary>
    /// Q16.16 定点数：高 16 位整数、低 16 位小数，全部运算基于 32/64 位整数，跨平台位级确定。
    /// 仅 FromFloat / ToFloat 允许在配置加载与表现层使用，战斗核心内禁止浮点运算。
    /// </summary>
    public readonly struct Fixed64 : IComparable<Fixed64>, IEquatable<Fixed64>
    {
        public const int Shift = 16;
        public const int One = 1 << Shift; // 65536
        public const int MaxRaw = int.MaxValue;
        public const int MinRaw = int.MinValue;

        public readonly int Raw;

        public static readonly Fixed64 Zero = new Fixed64(0);
        public static readonly Fixed64 OneValue = new Fixed64(One);

        public Fixed64(int raw) { Raw = raw; }

        public static Fixed64 FromRaw(int raw) => new Fixed64(raw);
        public static Fixed64 FromInt(int value) => new Fixed64(checked(value * One));
        public static Fixed64 FromLong(long value) => new Fixed64(checked((int)(value * One)));

        /// <summary>仅用于配置反序列化/编辑器工具，禁止在战斗计算路径调用。</summary>
        public static Fixed64 FromFloat(float value)
            => new Fixed64((int)System.Math.Round(value * One, MidpointRounding.AwayFromZero));

        public float ToFloat() => Raw / (float)One;
        public int ToInt() => Raw / One;
        public int FloorToInt() => Raw >= 0 ? Raw >> Shift : -(((-Raw) + One - 1) >> Shift);

        public static Fixed64 operator +(Fixed64 a, Fixed64 b) => new Fixed64(checked(a.Raw + b.Raw));
        public static Fixed64 operator -(Fixed64 a, Fixed64 b) => new Fixed64(checked(a.Raw - b.Raw));
        public static Fixed64 operator -(Fixed64 a) => new Fixed64(checked(-a.Raw));
        public static Fixed64 operator *(Fixed64 a, Fixed64 b)
            => new Fixed64((int)(((long)a.Raw * b.Raw) >> Shift));
        public static Fixed64 operator /(Fixed64 a, Fixed64 b)
        {
            if (b.Raw == 0) throw new DivideByZeroException("Fixed64 division by zero.");
            return new Fixed64((int)(((long)a.Raw << Shift) / b.Raw));
        }
        public static Fixed64 operator *(Fixed64 a, int b) => new Fixed64(checked(a.Raw * b));
        public static Fixed64 operator /(Fixed64 a, int b)
        {
            if (b == 0) throw new DivideByZeroException("Fixed64 division by zero.");
            return new Fixed64(a.Raw / b);
        }

        public static bool operator ==(Fixed64 a, Fixed64 b) => a.Raw == b.Raw;
        public static bool operator !=(Fixed64 a, Fixed64 b) => a.Raw != b.Raw;
        public static bool operator <(Fixed64 a, Fixed64 b) => a.Raw < b.Raw;
        public static bool operator >(Fixed64 a, Fixed64 b) => a.Raw > b.Raw;
        public static bool operator <=(Fixed64 a, Fixed64 b) => a.Raw <= b.Raw;
        public static bool operator >=(Fixed64 a, Fixed64 b) => a.Raw >= b.Raw;

        public int CompareTo(Fixed64 other) => Raw.CompareTo(other.Raw);
        public bool Equals(Fixed64 other) => Raw == other.Raw;
        public override bool Equals(object obj) => obj is Fixed64 other && Raw == other.Raw;
        public override int GetHashCode() => Raw.GetHashCode();
        public override string ToString() => (Raw / (float)One).ToString("F4");

        public static Fixed64 Min(Fixed64 a, Fixed64 b) => a.Raw <= b.Raw ? a : b;
        public static Fixed64 Max(Fixed64 a, Fixed64 b) => a.Raw >= b.Raw ? a : b;
        public static Fixed64 Abs(Fixed64 a) => a.Raw >= 0 ? a : -a;
        public static Fixed64 Clamp(Fixed64 v, Fixed64 min, Fixed64 max)
            => v.Raw < min.Raw ? min : (v.Raw > max.Raw ? max : v);
    }
}
