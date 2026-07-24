#nullable enable

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Crossfire.Sim.FixedPoint
{
    /// <summary>
    /// A Q48.16 fixed-point number: a signed 64-bit integer scaled by 2^16.
    /// The scalar every value in the deterministic simulation is expressed in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The format is fixed by ADR-0004. Integer arithmetic is bit-identical on
    /// every CPU, which is what lets two phones running different architectures
    /// agree on the simulation tick for tick.
    /// </para>
    /// <para><b>Rounding: results truncate toward zero.</b> Multiplication,
    /// division and interpolation all discard the bits below 2^-16 rather than
    /// rounding to nearest or flooring. Truncation is the only rule of the three
    /// that is odd-symmetric, so <c>(-a) * b</c> equals <c>-(a * b)</c> exactly.
    /// Crossfire's board is mirror-symmetric between the two players, and a
    /// rounding rule that treats negative coordinates differently would make one
    /// half of the board behave measurably unlike the other.</para>
    /// <para>
    /// Note what this does and does not buy. <c>trunc(-z) == -trunc(z)</c>, so
    /// negating an operand negates the result. It is not invariant under
    /// translation the way flooring is — <c>trunc(5 - 0.5)</c> is 4 while
    /// <c>5 - trunc(0.5)</c> is 5 — so an identity that reaches a value from a
    /// shifted starting point is not automatically preserved. Symmetry that has
    /// to hold exactly is better arranged structurally than argued from the
    /// rounding rule; <see cref="Fix64Trig"/> folds the sign out before it reads
    /// its table for exactly that reason.</para>
    /// <para><b>Overflow throws.</b> ADR-0004 chose Q48.16 for headroom
    /// precisely because a silent overflow is a desync that only shows up on the
    /// platform where it happens to occur. Every operation that can leave the
    /// range raises <see cref="OverflowException"/>, which is deterministic:
    /// both peers reach it on the same tick. At ±140 trillion, reaching it at
    /// all means the simulation has a bug worth stopping for.</para>
    /// <para><b>The raw value is never <see cref="long.MinValue"/>.</b> Holding
    /// the range symmetric costs one representable value out at 1.4e14 and buys
    /// total negation and absolute value: neither can fail, so no caller has to
    /// guard them.</para>
    /// </remarks>
    public readonly struct Fix64 : IEquatable<Fix64>, IComparable<Fix64>
    {
        /// <summary>Bits of the raw value that hold the fractional part.</summary>
        public const int FractionalBits = 16;

        internal const long RawOne = 1L << FractionalBits;
        internal const long RawFractionMask = RawOne - 1;

        /// <summary>Exactly 5^16, the multiplier that turns a raw fraction into 16 decimal digits.</summary>
        private const long DecimalDigitScale = 152587890625L;

        private const int DecimalDigitCount = 16;

        public static readonly Fix64 Zero = new Fix64(0L);
        public static readonly Fix64 One = new Fix64(RawOne);
        public static readonly Fix64 MinusOne = new Fix64(-RawOne);
        public static readonly Fix64 Half = new Fix64(RawOne >> 1);

        /// <summary>The smallest representable step, 2^-16.</summary>
        public static readonly Fix64 Epsilon = new Fix64(1L);

        public static readonly Fix64 MaxValue = new Fix64(long.MaxValue);

        /// <summary>The negation of <see cref="MaxValue"/>.</summary>
        public static readonly Fix64 MinValue = new Fix64(-long.MaxValue);

        private readonly long _raw;

        private Fix64(long raw)
        {
            _raw = raw;
        }

        /// <summary>The underlying scaled integer. Hash this, serialise this, compare this.</summary>
        public long RawValue
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _raw; }
        }

        /// <summary>Wraps an already-scaled integer.</summary>
        public static Fix64 FromRaw(long raw)
        {
            if (raw == long.MinValue)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(raw),
                    raw,
                    "The raw value is held symmetric so that negation cannot fail; long.MinValue is one step outside it.");
            }

            return new Fix64(raw);
        }

        /// <summary>Scales a whole number into the format.</summary>
        public static Fix64 FromInt(long value)
        {
            return FromRawChecked(checked(value * RawOne), "conversion");
        }

        /// <summary>
        /// Expresses a ratio in the format, truncating toward zero. The way
        /// physics constants ported from the prototype's floats are authored:
        /// a restitution of 0.82 is <c>FromFraction(82, 100)</c>.
        /// </summary>
        public static Fix64 FromFraction(long numerator, long denominator)
        {
            return DivideRaw(numerator, denominator, "fraction");
        }

        public static Fix64 operator +(Fix64 left, Fix64 right)
        {
            return FromRawChecked(checked(left._raw + right._raw), "addition");
        }

        public static Fix64 operator -(Fix64 left, Fix64 right)
        {
            return FromRawChecked(checked(left._raw - right._raw), "subtraction");
        }

        public static Fix64 operator -(Fix64 value)
        {
            // Total, because the raw value is never long.MinValue.
            return new Fix64(-value._raw);
        }

        public static Fix64 operator *(Fix64 left, Fix64 right)
        {
            var negative = (left._raw < 0L) ^ (right._raw < 0L);
            var product = UInt128Raw.Multiply(Magnitude(left._raw), Magnitude(right._raw));

            return FromSignedMagnitude(negative, product.ShiftRight(FractionalBits), "multiplication");
        }

        public static Fix64 operator /(Fix64 left, Fix64 right)
        {
            return DivideRaw(left._raw, right._raw, "division");
        }

        public static bool operator ==(Fix64 left, Fix64 right)
        {
            return left._raw == right._raw;
        }

        public static bool operator !=(Fix64 left, Fix64 right)
        {
            return left._raw != right._raw;
        }

        public static bool operator <(Fix64 left, Fix64 right)
        {
            return left._raw < right._raw;
        }

        public static bool operator >(Fix64 left, Fix64 right)
        {
            return left._raw > right._raw;
        }

        public static bool operator <=(Fix64 left, Fix64 right)
        {
            return left._raw <= right._raw;
        }

        public static bool operator >=(Fix64 left, Fix64 right)
        {
            return left._raw >= right._raw;
        }

        public int CompareTo(Fix64 other)
        {
            return _raw.CompareTo(other._raw);
        }

        public bool Equals(Fix64 other)
        {
            return _raw == other._raw;
        }

        public override bool Equals(object? obj)
        {
            return obj is Fix64 other && Equals(other);
        }

        public override int GetHashCode()
        {
            return _raw.GetHashCode();
        }

        /// <summary>
        /// Renders the exact value. Every Q48.16 number is a multiple of
        /// 2^-16 and therefore has a finite decimal expansion of at most 16
        /// digits, so this is the true value rather than an approximation of it
        /// — and it is produced without touching a float.
        /// </summary>
        public override string ToString()
        {
            var magnitude = Magnitude(_raw);
            var integerPart = magnitude >> FractionalBits;
            var fractionRaw = (long)(magnitude & (ulong)RawFractionMask);

            var text = new StringBuilder();

            if (_raw < 0L)
            {
                text.Append('-');
            }

            text.Append(integerPart.ToString(CultureInfo.InvariantCulture));

            if (fractionRaw == 0L)
            {
                return text.ToString();
            }

            var digits = (fractionRaw * DecimalDigitScale)
                .ToString(CultureInfo.InvariantCulture)
                .PadLeft(DecimalDigitCount, '0')
                .TrimEnd('0');

            return text.Append('.').Append(digits).ToString();
        }

        /// <summary>Absolute value as an unsigned magnitude, total across the whole long range.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static ulong Magnitude(long value)
        {
            return unchecked(value < 0L ? 0UL - (ulong)value : (ulong)value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static Fix64 FromRawUnchecked(long raw)
        {
            return new Fix64(raw);
        }

        /// <summary>
        /// Dividing one scaled integer by another, shared by division and by
        /// authoring a fraction — which are the same computation reached from
        /// two directions.
        /// </summary>
        /// <remarks>
        /// The dividend is widened before the shift rather than after: a raw
        /// value using the upper integer bits would lose them to a 64-bit
        /// left shift, and the loss would be silent.
        /// </remarks>
        private static Fix64 DivideRaw(long dividend, long divisor, string operation)
        {
            if (divisor == 0L)
            {
                throw new DivideByZeroException(
                    "A fixed-point " + operation + " needs a non-zero divisor.");
            }

            var negative = (dividend < 0L) ^ (divisor < 0L);
            var scaled = UInt128Raw.FromUInt64(Magnitude(dividend)).ShiftLeft(FractionalBits);
            var quotient = scaled.DivideBy(Magnitude(divisor), out _);

            return FromSignedMagnitude(negative, quotient, operation);
        }

        internal static Fix64 FromRawChecked(long raw, string operation)
        {
            if (raw == long.MinValue)
            {
                throw new OverflowException(
                    "Fixed-point " + operation + " left the representable Q48.16 range.");
            }

            return new Fix64(raw);
        }

        /// <summary>
        /// The single range check every producing operation funnels through, so
        /// that "left the format" is decided in one place and reported the same
        /// way wherever it happens.
        /// </summary>
        internal static Fix64 FromSignedMagnitude(bool negative, UInt128Raw magnitude, string operation)
        {
            if (!magnitude.TryToUInt64(out var value) || value > (ulong)long.MaxValue)
            {
                throw new OverflowException(
                    "Fixed-point " + operation + " left the representable Q48.16 range.");
            }

            return new Fix64(negative ? -(long)value : (long)value);
        }
    }
}
