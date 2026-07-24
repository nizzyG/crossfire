#nullable enable

using Crossfire.Sim.FixedPoint;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.FixedPoint
{
    /// <summary>
    /// The trigonometry table and the functions that read it.
    /// </summary>
    /// <remarks>
    /// The table is verified where it sits, with integer arithmetic only.
    /// Regenerating it and comparing would be worse than useless: the generator
    /// runs on <c>Math.Sin</c>, whose last bit is exactly the sort of thing that
    /// can differ between an x86 host and an ARM one, so such a test would go
    /// red for the one reason that says nothing about the committed data. What
    /// these tests check instead are properties the table must have for
    /// <see cref="Fix64Trig"/> to be correct — and which no corrupted table
    /// could satisfy by accident.
    /// </remarks>
    [TestFixture]
    public sealed class Fix64TrigTests
    {
        private const int Length = Fix64TrigTables.Length;
        private const int Quarter = Fix64TrigTables.QuarterTurn;
        private const int IndexMask = Length - 1;

        [Test]
        public void TheTableIsAnchoredAtTheQuadrantBoundaries()
        {
            Assert.That(Fix64TrigTables.Sine.Length, Is.EqualTo(Length));

            Assert.That(Fix64TrigTables.Sine[0], Is.EqualTo(0L), "sin 0");
            Assert.That(Fix64TrigTables.Sine[Quarter], Is.EqualTo(Fix64.RawOne), "sin pi/2");
            Assert.That(Fix64TrigTables.Sine[2 * Quarter], Is.EqualTo(0L), "sin pi");
            Assert.That(Fix64TrigTables.Sine[3 * Quarter], Is.EqualTo(-Fix64.RawOne), "sin 3pi/2");
        }

        [Test]
        public void TheTableIsOddAboutZeroAndEvenAboutTheQuarterTurn()
        {
            for (var index = 0; index < Length; index++)
            {
                Assert.That(
                    Fix64TrigTables.Sine[(Length - index) & IndexMask],
                    Is.EqualTo(-Fix64TrigTables.Sine[index]),
                    "odd about zero at " + index);

                Assert.That(
                    Fix64TrigTables.Sine[(Quarter + index) & IndexMask],
                    Is.EqualTo(Fix64TrigTables.Sine[(Quarter - index) & IndexMask]),
                    "even about the quarter turn at " + index);
            }
        }

        [Test]
        public void TheFirstQuadrantRisesMonotonicallyAndStaysInRange()
        {
            // Non-decreasing rather than strictly increasing: sine flattens
            // approaching the quarter turn, and the last few entries genuinely
            // round to the same representable value.
            for (var index = 1; index <= Quarter; index++)
            {
                Assert.That(
                    Fix64TrigTables.Sine[index],
                    Is.GreaterThanOrEqualTo(Fix64TrigTables.Sine[index - 1]),
                    "rising at " + index);
            }

            Assert.That(Fix64TrigTables.Sine[1], Is.GreaterThan(0L), "the rise starts");

            for (var index = 0; index < Length; index++)
            {
                Assert.That(Fix64TrigTables.Sine[index], Is.InRange(-Fix64.RawOne, Fix64.RawOne));
            }
        }

        [Test]
        public void EveryTableEntryPairSatisfiesThePythagoreanIdentity()
        {
            // Each entry carries at most half a step of rounding error, so the
            // sum of squares can drift by about 2 * 2^16 * 0.5 in raw units.
            // Anything beyond that is a corrupted entry, not rounding.
            const long Target = Fix64.RawOne * Fix64.RawOne;
            const long Tolerance = 2 * Fix64.RawOne;

            for (var index = 0; index < Length; index++)
            {
                var sine = Fix64TrigTables.Sine[index];
                var cosine = Fix64TrigTables.Sine[(index + Quarter) & IndexMask];
                var sumOfSquares = (sine * sine) + (cosine * cosine);

                Assert.That(sumOfSquares, Is.InRange(Target - Tolerance, Target + Tolerance),
                    "identity at " + index);
            }
        }

        [Test]
        public void TheAnchorAnglesReadExactly()
        {
            Assert.That(Fix64Trig.Sin(Fix64.Zero), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Trig.Sin(Fix64Trig.HalfPi), Is.EqualTo(Fix64.One));
            Assert.That(Fix64Trig.Cos(Fix64.Zero), Is.EqualTo(Fix64.One));
            Assert.That(Fix64Trig.Cos(Fix64Trig.HalfPi), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Trig.Cos(Fix64Trig.Pi), Is.EqualTo(Fix64.MinusOne));
        }

        /// <summary>
        /// Exactly odd and exactly even, not merely close. The mirrored halves
        /// of the board depend on it.
        /// </summary>
        [Test]
        public void SineIsOddAndCosineIsEvenToTheBit()
        {
            var sampler = new DeterministicSampler(0x5851F42D4C957F2DUL);

            for (var iteration = 0; iteration < 8192; iteration++)
            {
                // Angles far outside one turn as well as inside it: the wrap is
                // part of what has to stay symmetric.
                var angle = Fix64.FromRaw(sampler.NextSigned(40));

                Assert.That(Fix64Trig.Sin(-angle), Is.EqualTo(-Fix64Trig.Sin(angle)),
                    "sine at " + angle);
                Assert.That(Fix64Trig.Cos(-angle), Is.EqualTo(Fix64Trig.Cos(angle)),
                    "cosine at " + angle);
            }
        }

        [Test]
        public void SineAndCosineStayWithinTheUnitRange()
        {
            var sampler = new DeterministicSampler(0x14057B7EF767814FUL);

            for (var iteration = 0; iteration < 8192; iteration++)
            {
                var angle = Fix64.FromRaw(sampler.NextSigned(40));

                Assert.That(Fix64Trig.Sin(angle), Is.InRange(Fix64.MinusOne, Fix64.One));
                Assert.That(Fix64Trig.Cos(angle), Is.InRange(Fix64.MinusOne, Fix64.One));
            }
        }

        [Test]
        public void TheInterpolatedFunctionsSatisfyThePythagoreanIdentity()
        {
            // Squaring a value near one roughly doubles its error, and two
            // squares are summed, so a handful of steps is the honest bound.
            var tolerance = Fix64.FromRaw(8L);
            var sampler = new DeterministicSampler(0x7B7EF767814F1405UL);

            for (var iteration = 0; iteration < 8192; iteration++)
            {
                var angle = Fix64.FromRaw(sampler.NextSigned(24));
                var sine = Fix64Trig.Sin(angle);
                var cosine = Fix64Trig.Cos(angle);
                var drift = Fix64Math.Abs(((sine * sine) + (cosine * cosine)) - Fix64.One);

                Assert.That(drift, Is.LessThanOrEqualTo(tolerance), "identity at " + angle);
            }
        }

        [Test]
        public void AFullTurnReturnsToWhereItStarted()
        {
            // Not exact: a full turn is not exactly representable, so the
            // reduction lands a fraction of a table step away each lap.
            var tolerance = Fix64.FromRaw(4L);
            var sampler = new DeterministicSampler(0x0F1BBCDCBFA53E0AUL);

            for (var iteration = 0; iteration < 4096; iteration++)
            {
                var angle = Fix64.FromRaw(sampler.NextSigned(18));
                var drift = Fix64Math.Abs(Fix64Trig.Sin(angle + Fix64Trig.TwoPi) - Fix64Trig.Sin(angle));

                Assert.That(drift, Is.LessThanOrEqualTo(tolerance), "one turn on from " + angle);
            }
        }

        [Test]
        public void CosineLeadsSineByAQuarterTurn()
        {
            var tolerance = Fix64.FromRaw(4L);
            var sampler = new DeterministicSampler(0xBFA53E0A0F1BBCDCUL);

            for (var iteration = 0; iteration < 4096; iteration++)
            {
                var angle = Fix64.FromRaw(sampler.NextSigned(18));
                var drift = Fix64Math.Abs(Fix64Trig.Cos(angle) - Fix64Trig.Sin(angle + Fix64Trig.HalfPi));

                Assert.That(drift, Is.LessThanOrEqualTo(tolerance), "quarter turn from " + angle);
            }
        }
    }
}
