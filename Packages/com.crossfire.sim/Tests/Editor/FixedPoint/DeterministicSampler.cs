#nullable enable

using System;

namespace Crossfire.Sim.Tests.FixedPoint
{
    /// <summary>
    /// A fixed sequence of pseudo-random values, so that sweep tests cover a
    /// wide spread of inputs and still fail on exactly the same case every time
    /// they fail.
    /// </summary>
    /// <remarks>
    /// Xorshift64*: three shifts and a multiply, no library dependency, and the
    /// same sequence on every platform. Test-only — the simulation itself has no
    /// randomness.
    /// </remarks>
    internal sealed class DeterministicSampler
    {
        private ulong _state;

        internal DeterministicSampler(ulong seed)
        {
            if (seed == 0UL)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(seed),
                    seed,
                    "Xorshift is degenerate at zero.");
            }

            _state = seed;
        }

        internal ulong NextUInt64()
        {
            unchecked
            {
                _state ^= _state >> 12;
                _state ^= _state << 25;
                _state ^= _state >> 27;
                return _state * 2685821657736338717UL;
            }
        }

        /// <summary>
        /// A signed value whose magnitude fits <paramref name="magnitudeBits"/>
        /// bits, spread across both signs.
        /// </summary>
        internal long NextSigned(int magnitudeBits)
        {
            if (magnitudeBits < 1 || magnitudeBits > 62)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(magnitudeBits),
                    magnitudeBits,
                    "A signed sample needs between 1 and 62 magnitude bits.");
            }

            var bits = NextUInt64();
            var magnitude = (long)(bits & ((1UL << magnitudeBits) - 1UL));

            return (bits & (1UL << 63)) != 0UL ? -magnitude : magnitude;
        }

        /// <summary>As <see cref="NextSigned"/>, but never zero.</summary>
        internal long NextNonZeroSigned(int magnitudeBits)
        {
            var value = NextSigned(magnitudeBits);
            return value == 0L ? 1L : value;
        }
    }
}
