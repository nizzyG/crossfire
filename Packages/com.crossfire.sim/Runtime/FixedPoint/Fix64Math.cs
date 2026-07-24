#nullable enable

using System;

namespace Crossfire.Sim.FixedPoint
{
    /// <summary>
    /// Scalar operations on <see cref="Fix64"/>, all of them pure integer work.
    /// </summary>
    public static class Fix64Math
    {
        /// <summary>Absolute value. Total, because a raw value is never <see cref="long.MinValue"/>.</summary>
        public static Fix64 Abs(Fix64 value)
        {
            return value.RawValue < 0L ? -value : value;
        }

        /// <summary>Returns -1, 0 or 1.</summary>
        public static int Sign(Fix64 value)
        {
            return Math.Sign(value.RawValue);
        }

        public static Fix64 Min(Fix64 left, Fix64 right)
        {
            return left.RawValue <= right.RawValue ? left : right;
        }

        public static Fix64 Max(Fix64 left, Fix64 right)
        {
            return left.RawValue >= right.RawValue ? left : right;
        }

        public static Fix64 Clamp(Fix64 value, Fix64 min, Fix64 max)
        {
            if (min > max)
            {
                throw new ArgumentException(
                    "A clamp range needs its minimum at or below its maximum.",
                    nameof(min));
            }

            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }

        /// <summary>
        /// Interpolates from <paramref name="start"/> to <paramref name="end"/>.
        /// Deliberately unclamped: the prototype's feel constants are read at
        /// amounts inside [0, 1] that the caller has already bounded, and
        /// clamping here would hide a caller that has not.
        /// </summary>
        public static Fix64 Lerp(Fix64 start, Fix64 end, Fix64 amount)
        {
            return start + ((end - start) * amount);
        }

        /// <summary>Largest whole value at or below this one.</summary>
        public static Fix64 Floor(Fix64 value)
        {
            return Fix64.FromRawChecked(value.RawValue & ~Fix64.RawFractionMask, "floor");
        }

        /// <summary>Smallest whole value at or above this one.</summary>
        public static Fix64 Ceiling(Fix64 value)
        {
            return -Floor(-value);
        }

        /// <summary>Discards the fractional part, toward zero.</summary>
        public static Fix64 Truncate(Fix64 value)
        {
            return value.RawValue < 0L ? Ceiling(value) : Floor(value);
        }

        /// <summary>
        /// Rounds to the nearest whole value, halves away from zero — the one
        /// tie-break rule that stays symmetric under negation, matching how the
        /// arithmetic itself truncates.
        /// </summary>
        public static Fix64 Round(Fix64 value)
        {
            return value.RawValue < 0L
                ? Ceiling(value - Fix64.Half)
                : Floor(value + Fix64.Half);
        }

        /// <summary>Floor, as a whole number.</summary>
        public static long FloorToInt(Fix64 value)
        {
            return value.RawValue >> Fix64.FractionalBits;
        }

        /// <summary>
        /// Square root, exact to the truncated last bit.
        /// </summary>
        /// <remarks>
        /// Widening the raw value by another 16 bits before taking the integer
        /// square root is what keeps the scaling right: sqrt(v * 2^32) is
        /// sqrt(v) * 2^16, which is the raw form of the answer. The 128-bit
        /// intermediate means no input in the format can overflow it.
        /// </remarks>
        public static Fix64 Sqrt(Fix64 value)
        {
            var raw = value.RawValue;

            if (raw < 0L)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value.ToString(),
                    "Fixed-point square root is undefined for negative values; there is no NaN to return.");
            }

            var widened = UInt128Raw.FromUInt64((ulong)raw).ShiftLeft(Fix64.FractionalBits);

            return Fix64.FromSignedMagnitude(
                false,
                UInt128Raw.FromUInt64(widened.IntegerSquareRoot()),
                "square root");
        }
    }
}
