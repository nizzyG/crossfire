#nullable enable

using System;
using System.Runtime.CompilerServices;

namespace Crossfire.Sim.FixedPoint
{
    /// <summary>
    /// A 128-bit unsigned integer assembled from two 64-bit halves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every Q48.16 multiply, divide and square root needs an intermediate wider
    /// than 64 bits: two raw values near the format's limit overflow a
    /// <see cref="long"/> before the scaling shift can bring them back into
    /// range. <c>System.Int128</c> would serve, but it arrived in .NET 7 and is
    /// absent from the .NET Standard 2.1 surface the simulation package targets
    /// so that Unity compiles the same source. This type is the portable
    /// stand-in, built from 32-bit limbs.
    /// </para>
    /// <para>
    /// Arithmetic here is unsigned and wraps at 128 bits. Sign handling and
    /// range checking belong to <see cref="Fix64"/>, which drives every
    /// operation through sign-magnitude so that results truncate toward zero.
    /// </para>
    /// </remarks>
    internal readonly struct UInt128Raw
    {
        private const ulong LowLimbMask = 0xFFFFFFFFUL;

        internal static readonly UInt128Raw Zero = new UInt128Raw(0UL, 0UL);

        internal readonly ulong High;
        internal readonly ulong Low;

        internal UInt128Raw(ulong high, ulong low)
        {
            High = high;
            Low = low;
        }

        internal bool IsZero
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return (High | Low) == 0UL; }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static UInt128Raw FromUInt64(ulong value)
        {
            return new UInt128Raw(0UL, value);
        }

        /// <summary>Returns 2^<paramref name="exponent"/>.</summary>
        internal static UInt128Raw PowerOfTwo(int exponent)
        {
            if (exponent < 0 || exponent > 127)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(exponent),
                    exponent,
                    "A 128-bit power of two needs an exponent in [0, 127].");
            }

            return exponent >= 64
                ? new UInt128Raw(1UL << (exponent - 64), 0UL)
                : new UInt128Raw(0UL, 1UL << exponent);
        }

        /// <summary>Computes the exact 128-bit product of two 64-bit values.</summary>
        internal static UInt128Raw Multiply(ulong left, ulong right)
        {
            // Schoolbook multiplication over 32-bit limbs. Every partial product
            // fits a ulong, and the carry folding below never overflows because
            // (2^32 - 1)^2 + 2 * (2^32 - 1) < 2^64.
            var leftLow = left & LowLimbMask;
            var leftHigh = left >> 32;
            var rightLow = right & LowLimbMask;
            var rightHigh = right >> 32;

            var lowByLow = leftLow * rightLow;
            var lowByHigh = leftLow * rightHigh;
            var highByLow = leftHigh * rightLow;
            var highByHigh = leftHigh * rightHigh;

            var middle = highByLow + (lowByLow >> 32) + (lowByHigh & LowLimbMask);

            return new UInt128Raw(
                highByHigh + (middle >> 32) + (lowByHigh >> 32),
                (middle << 32) | (lowByLow & LowLimbMask));
        }

        internal static UInt128Raw Add(UInt128Raw left, UInt128Raw right)
        {
            var low = unchecked(left.Low + right.Low);
            var carry = low < left.Low ? 1UL : 0UL;
            return new UInt128Raw(unchecked(left.High + right.High + carry), low);
        }

        internal static UInt128Raw Subtract(UInt128Raw left, UInt128Raw right)
        {
            var low = unchecked(left.Low - right.Low);
            var borrow = left.Low < right.Low ? 1UL : 0UL;
            return new UInt128Raw(unchecked(left.High - right.High - borrow), low);
        }

        internal static int Compare(UInt128Raw left, UInt128Raw right)
        {
            if (left.High != right.High)
            {
                return left.High < right.High ? -1 : 1;
            }

            if (left.Low != right.Low)
            {
                return left.Low < right.Low ? -1 : 1;
            }

            return 0;
        }

        internal UInt128Raw ShiftLeft(int bits)
        {
            if (bits <= 0)
            {
                return this;
            }

            if (bits >= 128)
            {
                return Zero;
            }

            // C# masks shift counts to the operand width, so the 64-bit boundary
            // has to be split out rather than folded into the general case.
            return bits >= 64
                ? new UInt128Raw(Low << (bits - 64), 0UL)
                : new UInt128Raw((High << bits) | (Low >> (64 - bits)), Low << bits);
        }

        internal UInt128Raw ShiftRight(int bits)
        {
            if (bits <= 0)
            {
                return this;
            }

            if (bits >= 128)
            {
                return Zero;
            }

            return bits >= 64
                ? new UInt128Raw(0UL, High >> (bits - 64))
                : new UInt128Raw(High >> bits, (Low >> bits) | (High << (64 - bits)));
        }

        internal bool TryToUInt64(out ulong value)
        {
            value = Low;
            return High == 0UL;
        }

        /// <summary>
        /// Divides by a 64-bit divisor, truncating toward zero.
        /// </summary>
        internal UInt128Raw DivideBy(ulong divisor, out ulong remainder)
        {
            if (divisor == 0UL)
            {
                throw new DivideByZeroException("Fixed-point division by zero.");
            }

            var quotientHigh = 0UL;
            var quotientLow = 0UL;
            var running = 0UL;

            for (var bit = 127; bit >= 0; bit--)
            {
                // The running remainder is always below the divisor, so it needs
                // at most 65 bits after shifting in the next dividend bit. The
                // carried-out top bit is tracked separately rather than widened.
                var carried = (running >> 63) != 0UL;
                running = unchecked((running << 1) | GetBit(bit));

                if (!carried && running < divisor)
                {
                    continue;
                }

                running = unchecked(running - divisor);

                if (bit >= 64)
                {
                    quotientHigh |= 1UL << (bit - 64);
                }
                else
                {
                    quotientLow |= 1UL << bit;
                }
            }

            remainder = running;
            return new UInt128Raw(quotientHigh, quotientLow);
        }

        /// <summary>
        /// Returns the largest value whose square does not exceed this one.
        /// </summary>
        /// <remarks>
        /// Digit-by-digit binary square root: it uses only shifts, comparisons
        /// and subtraction, so it is bit-identical on every CPU. The result of a
        /// 128-bit input always fits 64 bits.
        /// </remarks>
        internal ulong IntegerSquareRoot()
        {
            var remainder = this;
            var result = Zero;
            var bit = PowerOfTwo(126);

            while (Compare(bit, remainder) > 0)
            {
                bit = bit.ShiftRight(2);
            }

            while (!bit.IsZero)
            {
                var trial = Add(result, bit);

                if (Compare(remainder, trial) >= 0)
                {
                    remainder = Subtract(remainder, trial);
                    result = Add(result.ShiftRight(1), bit);
                }
                else
                {
                    result = result.ShiftRight(1);
                }

                bit = bit.ShiftRight(2);
            }

            return result.Low;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private ulong GetBit(int bit)
        {
            return bit >= 64 ? (High >> (bit - 64)) & 1UL : (Low >> bit) & 1UL;
        }
    }
}
