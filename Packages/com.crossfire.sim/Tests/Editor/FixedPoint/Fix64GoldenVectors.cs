#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Tests.FixedPoint
{
    /// <summary>
    /// Runs every fixed-point operation across a fixed spread of inputs and
    /// folds all of the results into a single number.
    /// </summary>
    /// <remarks>
    /// <para>
    /// "Passes on x86 and passes on ARM" is weaker than it sounds — two runs can
    /// both be green while disagreeing about the last bit of every square root,
    /// because each only ever compares itself against its own tolerances. What
    /// lockstep needs is that the two architectures produce the <em>same</em>
    /// answers, and the way to check that is to have both compute one value and
    /// compare it against a number written down in advance.
    /// </para>
    /// <para>
    /// So the hash is the assertion. Both continuous-integration legs run this
    /// sweep and compare against the same committed constant; if any operation
    /// differs anywhere by a single raw step on either machine, both cannot
    /// match. This is the miniature of Ticket 3's desync harness — same idea,
    /// applied to arithmetic rather than to simulation state.
    /// </para>
    /// <para>
    /// If a deliberate change to an operation moves the hash, that is the
    /// constant asking to be re-derived, not a nuisance: the numeric behaviour
    /// of this module is a cross-cutting invariant, and changing it should
    /// require saying so out loud.
    /// </para>
    /// </remarks>
    internal static class Fix64GoldenVectors
    {
        /// <summary>
        /// The value <see cref="Compute"/> must produce on every platform.
        /// Re-derive it deliberately, never to make a red test go green.
        /// </summary>
        internal const ulong ExpectedHash = 0xBD03D222953923B6UL;

        internal const ulong FnvOffsetBasis = 14695981039346656037UL;

        private const ulong FnvPrime = 1099511628211UL;

        private const int SweepLength = 4096;

        /// <summary>
        /// Magnitude bits chosen so that every operation below stays inside the
        /// format. An overflow here would mean the sweep is testing the
        /// exception path rather than the arithmetic.
        /// </summary>
        private const int SampleMagnitudeBits = 31;

        internal static ulong Compute()
        {
            var sampler = new DeterministicSampler(0x1D872B41A0F3C9E7UL);
            var hash = FnvOffsetBasis;

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                hash = Accumulate(
                    hash,
                    Fix64.FromRaw(sampler.NextSigned(SampleMagnitudeBits)),
                    Fix64.FromRaw(sampler.NextNonZeroSigned(SampleMagnitudeBits)),
                    Fix64.FromRaw(sampler.NextSigned(Fix64.FractionalBits)));
            }

            // The boundaries a random sweep is unlikely to land on exactly.
            var anchors = Anchors();

            foreach (var left in anchors)
            {
                foreach (var right in anchors)
                {
                    if (right.RawValue != 0L)
                    {
                        hash = Accumulate(hash, left, right, Fix64.Half);
                    }
                }
            }

            return hash;
        }

        private static ulong Accumulate(ulong hash, Fix64 left, Fix64 right, Fix64 amount)
        {
            hash = Mix(hash, (left + right).RawValue);
            hash = Mix(hash, (left - right).RawValue);
            hash = Mix(hash, (-left).RawValue);
            hash = Mix(hash, (left * right).RawValue);
            hash = Mix(hash, (left / right).RawValue);
            hash = Mix(hash, Fix64.FromFraction(left.RawValue, right.RawValue).RawValue);

            hash = Mix(hash, Fix64Math.Abs(left).RawValue);
            hash = Mix(hash, Fix64Math.Sqrt(Fix64Math.Abs(left)).RawValue);
            hash = Mix(hash, Fix64Math.Floor(left).RawValue);
            hash = Mix(hash, Fix64Math.Ceiling(left).RawValue);
            hash = Mix(hash, Fix64Math.Round(left).RawValue);
            hash = Mix(hash, Fix64Math.Truncate(left).RawValue);
            hash = Mix(hash, Fix64Math.Min(left, right).RawValue);
            hash = Mix(hash, Fix64Math.Max(left, right).RawValue);
            hash = Mix(hash, Fix64Math.Lerp(left, right, amount).RawValue);
            hash = Mix(hash, (long)Fix64Math.Sign(left));
            hash = Mix(hash, Fix64Math.FloorToInt(left));

            hash = Mix(hash, Fix64Trig.Sin(left).RawValue);
            hash = Mix(hash, Fix64Trig.Cos(left).RawValue);
            hash = Mix(hash, Fix64Trig.Sin(right).RawValue);
            hash = Mix(hash, Fix64Trig.Cos(right).RawValue);

            var vector = new Fix64Vector2(left, right);
            var mirrored = new Fix64Vector2(right, left);

            hash = Mix(hash, vector.LengthSquared().RawValue);
            hash = Mix(hash, vector.Length().RawValue);
            hash = Mix(hash, Fix64Vector2.Dot(vector, mirrored).RawValue);
            hash = Mix(hash, Fix64Vector2.Cross(vector, mirrored).RawValue);
            hash = Mix(hash, Fix64Vector2.Distance(vector, mirrored).RawValue);

            var normalised = vector.Normalized();
            hash = Mix(hash, normalised.X.RawValue);
            hash = Mix(hash, normalised.Y.RawValue);

            var interpolated = Fix64Vector2.Lerp(vector, mirrored, amount);
            hash = Mix(hash, interpolated.X.RawValue);
            hash = Mix(hash, interpolated.Y.RawValue);

            return hash;
        }

        /// <summary>
        /// FNV-1a over the value's bytes, extracted by shifting so that the
        /// result does not depend on how the machine orders them in memory.
        /// </summary>
        private static ulong Mix(ulong hash, long value)
        {
            var bits = unchecked((ulong)value);

            unchecked
            {
                for (var shift = 0; shift < 64; shift += 8)
                {
                    hash ^= (bits >> shift) & 0xFFUL;
                    hash *= FnvPrime;
                }
            }

            return hash;
        }

        private static Fix64[] Anchors()
        {
            return new[]
            {
                Fix64.Zero,
                Fix64.Epsilon,
                -Fix64.Epsilon,
                Fix64.Half,
                -Fix64.Half,
                Fix64.One,
                Fix64.MinusOne,
                Fix64.FromRaw(Fix64.RawOne - 1L),
                Fix64.FromRaw(-(Fix64.RawOne - 1L)),
                Fix64.FromInt(3),
                Fix64.FromInt(-3),
            };
        }
    }
}
