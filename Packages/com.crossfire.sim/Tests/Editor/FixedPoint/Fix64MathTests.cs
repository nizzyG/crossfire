#nullable enable

using System;
using System.Numerics;
using Crossfire.Sim.FixedPoint;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.FixedPoint
{
    [TestFixture]
    public sealed class Fix64MathTests
    {
        private const int SweepLength = 4096;
        private const int SafeMagnitudeBits = 31;

        [Test]
        public void AbsoluteValueAndSignAreTotal()
        {
            Assert.That(Fix64Math.Abs(Fix64.FromInt(-7)), Is.EqualTo(Fix64.FromInt(7)));
            Assert.That(Fix64Math.Abs(Fix64.FromInt(7)), Is.EqualTo(Fix64.FromInt(7)));
            Assert.That(Fix64Math.Abs(Fix64.Zero), Is.EqualTo(Fix64.Zero));

            // The symmetric raw range is what makes this safe at the extremes.
            Assert.That(Fix64Math.Abs(Fix64.MinValue), Is.EqualTo(Fix64.MaxValue));

            Assert.That(Fix64Math.Sign(Fix64.MinValue), Is.EqualTo(-1));
            Assert.That(Fix64Math.Sign(Fix64.Zero), Is.EqualTo(0));
            Assert.That(Fix64Math.Sign(Fix64.Epsilon), Is.EqualTo(1));
        }

        [Test]
        public void MinimumAndMaximumPickTheExpectedOperand()
        {
            var low = Fix64.FromFraction(-5, 4);
            var high = Fix64.FromFraction(5, 4);

            Assert.That(Fix64Math.Min(low, high), Is.EqualTo(low));
            Assert.That(Fix64Math.Min(high, low), Is.EqualTo(low));
            Assert.That(Fix64Math.Max(low, high), Is.EqualTo(high));
            Assert.That(Fix64Math.Max(high, low), Is.EqualTo(high));
        }

        [Test]
        public void ClampBoundsTheValueAndRejectsAnInvertedRange()
        {
            var min = Fix64.FromInt(-2);
            var max = Fix64.FromInt(3);

            Assert.That(Fix64Math.Clamp(Fix64.FromInt(-9), min, max), Is.EqualTo(min));
            Assert.That(Fix64Math.Clamp(Fix64.FromInt(9), min, max), Is.EqualTo(max));
            Assert.That(Fix64Math.Clamp(Fix64.One, min, max), Is.EqualTo(Fix64.One));
            Assert.That(Fix64Math.Clamp(min, min, max), Is.EqualTo(min));
            Assert.That(Fix64Math.Clamp(max, min, max), Is.EqualTo(max));

            Assert.Throws<ArgumentException>(() => Fix64Math.Clamp(Fix64.Zero, max, min));
        }

        [Test]
        public void InterpolationHitsBothEndpointsAndStaysSymmetric()
        {
            var sampler = new DeterministicSampler(0x2545F4914F6CDD1DUL);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var start = Fix64.FromRaw(sampler.NextSigned(SafeMagnitudeBits));
                var end = Fix64.FromRaw(sampler.NextSigned(SafeMagnitudeBits));
                var amount = Fix64.FromRaw(sampler.NextSigned(Fix64.FractionalBits));

                Assert.That(Fix64Math.Lerp(start, end, Fix64.Zero), Is.EqualTo(start));
                Assert.That(Fix64Math.Lerp(start, end, Fix64.One), Is.EqualTo(end));

                Assert.That(
                    Fix64Math.Lerp(-start, -end, amount),
                    Is.EqualTo(-Fix64Math.Lerp(start, end, amount)),
                    "interpolation negates with its endpoints");
            }

            Assert.That(
                Fix64Math.Lerp(Fix64.Zero, Fix64.FromInt(8), Fix64.Half),
                Is.EqualTo(Fix64.FromInt(4)));
        }

        [Test]
        public void WholeNumberRoundingUsesTheStatedDirections()
        {
            var half = Fix64.Half;
            var negativeHalf = -Fix64.Half;
            var oneAndAHalf = Fix64.FromFraction(3, 2);

            Assert.That(Fix64Math.Floor(half), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Math.Floor(negativeHalf), Is.EqualTo(Fix64.MinusOne));
            Assert.That(Fix64Math.Floor(Fix64.FromInt(-2)), Is.EqualTo(Fix64.FromInt(-2)));

            Assert.That(Fix64Math.Ceiling(half), Is.EqualTo(Fix64.One));
            Assert.That(Fix64Math.Ceiling(negativeHalf), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Math.Ceiling(Fix64.FromInt(-2)), Is.EqualTo(Fix64.FromInt(-2)));

            Assert.That(Fix64Math.Truncate(half), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Math.Truncate(negativeHalf), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Math.Truncate(-oneAndAHalf), Is.EqualTo(Fix64.MinusOne));

            // Halves go away from zero, which keeps rounding odd-symmetric.
            Assert.That(Fix64Math.Round(half), Is.EqualTo(Fix64.One));
            Assert.That(Fix64Math.Round(negativeHalf), Is.EqualTo(Fix64.MinusOne));
            Assert.That(Fix64Math.Round(oneAndAHalf), Is.EqualTo(Fix64.FromInt(2)));
            Assert.That(Fix64Math.Round(-oneAndAHalf), Is.EqualTo(Fix64.FromInt(-2)));
            Assert.That(Fix64Math.Round(Fix64.FromFraction(5, 2)), Is.EqualTo(Fix64.FromInt(3)));

            Assert.That(Fix64Math.FloorToInt(negativeHalf), Is.EqualTo(-1L));
            Assert.That(Fix64Math.FloorToInt(Fix64.FromFraction(9, 4)), Is.EqualTo(2L));
        }

        [Test]
        public void RoundingIsSymmetricUnderNegation()
        {
            var sampler = new DeterministicSampler(0x3C79AC492BA7B653UL);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var value = Fix64.FromRaw(sampler.NextSigned(SafeMagnitudeBits));

                Assert.That(Fix64Math.Round(-value), Is.EqualTo(-Fix64Math.Round(value)));
                Assert.That(Fix64Math.Truncate(-value), Is.EqualTo(-Fix64Math.Truncate(value)));
                Assert.That(Fix64Math.Ceiling(-value), Is.EqualTo(-Fix64Math.Floor(value)));
            }
        }

        [Test]
        public void SquareRootIsExactOnPerfectSquares()
        {
            Assert.That(Fix64Math.Sqrt(Fix64.Zero), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Math.Sqrt(Fix64.One), Is.EqualTo(Fix64.One));
            Assert.That(Fix64Math.Sqrt(Fix64.FromInt(4)), Is.EqualTo(Fix64.FromInt(2)));

            // The 3-4-5 triangle, the check the translation notes call for.
            Assert.That(Fix64Math.Sqrt(Fix64.FromInt(25)), Is.EqualTo(Fix64.FromInt(5)));

            Assert.That(Fix64Math.Sqrt(Fix64.FromFraction(1, 4)), Is.EqualTo(Fix64.Half));

            for (var whole = 0; whole <= 512; whole++)
            {
                Assert.That(
                    Fix64Math.Sqrt(Fix64.FromInt((long)whole * whole)),
                    Is.EqualTo(Fix64.FromInt(whole)),
                    "sqrt of " + (whole * whole));
            }
        }

        [Test]
        public void SquareRootIsTheLargestRootWhoseSquareFits()
        {
            var sampler = new DeterministicSampler(0x6C078965B5026F5BUL);
            var scale = BigInteger.One << Fix64.FractionalBits;

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                // Anything representable, including the very large: the widened
                // intermediate is meant to swallow the whole format.
                var value = Fix64.FromRaw(sampler.NextSigned(62) & long.MaxValue);
                var root = new BigInteger(Fix64Math.Sqrt(value).RawValue);
                var target = new BigInteger(value.RawValue) * scale;

                Assert.That(root * root, Is.LessThanOrEqualTo(target), "root is not too large");
                Assert.That((root + BigInteger.One) * (root + BigInteger.One),
                    Is.GreaterThan(target), "root is not too small");
            }

            Assert.That(Fix64Math.Sqrt(Fix64.MaxValue).RawValue, Is.GreaterThan(0L));
        }

        [Test]
        public void SquareRootOfANegativeThrows()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Fix64Math.Sqrt(-Fix64.Epsilon));
            Assert.Throws<ArgumentOutOfRangeException>(() => Fix64Math.Sqrt(Fix64.MinValue));
        }
    }
}
