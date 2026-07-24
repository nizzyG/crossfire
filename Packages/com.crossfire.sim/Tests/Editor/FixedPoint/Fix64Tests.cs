#nullable enable

using System;
using System.Numerics;
using Crossfire.Sim.FixedPoint;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.FixedPoint
{
    [TestFixture]
    public sealed class Fix64Tests
    {
        private const int SweepLength = 4096;

        /// <summary>
        /// Magnitude bits that keep a sweep clear of the format's edges, so an
        /// overflow in these tests means a defect rather than a chosen input.
        /// </summary>
        private const int SafeMagnitudeBits = 31;

        [Test]
        public void ConversionFromWholeNumbersScalesByTheFractionalBits()
        {
            Assert.That(Fix64.FromInt(0).RawValue, Is.EqualTo(0L));
            Assert.That(Fix64.FromInt(1).RawValue, Is.EqualTo(65536L));
            Assert.That(Fix64.FromInt(-3).RawValue, Is.EqualTo(-196608L));
            Assert.That(Fix64.One.RawValue, Is.EqualTo(1L << Fix64.FractionalBits));
        }

        [Test]
        public void TheRawValueRangeIsHeldSymmetric()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Fix64.FromRaw(long.MinValue));

            Assert.That(Fix64.MinValue, Is.EqualTo(-Fix64.MaxValue));
            Assert.That(-Fix64.MinValue, Is.EqualTo(Fix64.MaxValue));
        }

        [Test]
        public void FractionsAreAuthoredByRatioAndTruncateTowardZero()
        {
            Assert.That(Fix64.FromFraction(1, 2), Is.EqualTo(Fix64.Half));
            Assert.That(Fix64.FromFraction(-1, 4).RawValue, Is.EqualTo(-16384L));

            // A restitution of 0.82, the way a ported physics constant arrives.
            Assert.That(Fix64.FromFraction(82, 100).RawValue, Is.EqualTo(53739L));
            Assert.That(Fix64.FromFraction(-82, 100).RawValue, Is.EqualTo(-53739L));
            Assert.That(Fix64.FromFraction(82, -100).RawValue, Is.EqualTo(-53739L));

            Assert.Throws<DivideByZeroException>(() => Fix64.FromFraction(1, 0));
        }

        [Test]
        public void MultiplicationMatchesArbitraryPrecisionTruncatedTowardZero()
        {
            var sampler = new DeterministicSampler(0x8F1BBCDCBFA53E0BUL);

            foreach (var left in EdgeCaseRaws())
            {
                foreach (var right in EdgeCaseRaws())
                {
                    AssertProduct(left, right);
                }
            }

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                AssertProduct(
                    sampler.NextSigned(SafeMagnitudeBits),
                    sampler.NextSigned(SafeMagnitudeBits));
            }
        }

        [Test]
        public void DivisionMatchesArbitraryPrecisionTruncatedTowardZero()
        {
            var sampler = new DeterministicSampler(0x94D049BB133111EBUL);

            foreach (var left in EdgeCaseRaws())
            {
                foreach (var right in EdgeCaseRaws())
                {
                    if (right != 0L)
                    {
                        AssertQuotient(left, right);
                    }
                }
            }

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                AssertQuotient(
                    sampler.NextSigned(SafeMagnitudeBits),
                    sampler.NextNonZeroSigned(SafeMagnitudeBits));
            }
        }

        /// <summary>
        /// The property the rounding rule exists for. Crossfire's board is
        /// mirrored between the two players, so an operation that behaves
        /// differently on negative coordinates would give one half of the board
        /// physics the other half does not have.
        /// </summary>
        [Test]
        public void NegatingAnOperandNegatesEveryResult()
        {
            var sampler = new DeterministicSampler(0xBF58476D1CE4E5B9UL);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var left = Fix64.FromRaw(sampler.NextSigned(SafeMagnitudeBits));
                var right = Fix64.FromRaw(sampler.NextNonZeroSigned(SafeMagnitudeBits));

                Assert.That(-left * right, Is.EqualTo(-(left * right)), "multiply, left");
                Assert.That(left * -right, Is.EqualTo(-(left * right)), "multiply, right");
                Assert.That(-left * -right, Is.EqualTo(left * right), "multiply, both");

                Assert.That(-left / right, Is.EqualTo(-(left / right)), "divide, left");
                Assert.That(left / -right, Is.EqualTo(-(left / right)), "divide, right");
                Assert.That(-left / -right, Is.EqualTo(left / right), "divide, both");

                Assert.That(-left - -right, Is.EqualTo(-(left - right)), "subtract");
                Assert.That(-left + -right, Is.EqualTo(-(left + right)), "add");
            }
        }

        [Test]
        public void AdditionAndSubtractionAreExact()
        {
            var sampler = new DeterministicSampler(0xD6E8FEB86659FD93UL);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var leftRaw = sampler.NextSigned(SafeMagnitudeBits);
                var rightRaw = sampler.NextSigned(SafeMagnitudeBits);

                var left = Fix64.FromRaw(leftRaw);
                var right = Fix64.FromRaw(rightRaw);

                Assert.That((left + right).RawValue, Is.EqualTo(leftRaw + rightRaw));
                Assert.That((left - right).RawValue, Is.EqualTo(leftRaw - rightRaw));
            }
        }

        [Test]
        public void MultiplyingByOneAndZeroLeavesTheExpectedIdentities()
        {
            var sampler = new DeterministicSampler(0xA24BAED4963EE407UL);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var value = Fix64.FromRaw(sampler.NextSigned(SafeMagnitudeBits));

                Assert.That(value * Fix64.One, Is.EqualTo(value));
                Assert.That(Fix64.One * value, Is.EqualTo(value));
                Assert.That(value * Fix64.Zero, Is.EqualTo(Fix64.Zero));
                Assert.That(value * Fix64.MinusOne, Is.EqualTo(-value));
                Assert.That(value / Fix64.One, Is.EqualTo(value));
            }
        }

        [Test]
        public void TruncationDiscardsRatherThanRounds()
        {
            // A raw step squared is far below one step, so it vanishes; the
            // question is only which way. Toward zero, from both sides.
            Assert.That((Fix64.Epsilon * Fix64.Epsilon).RawValue, Is.EqualTo(0L));
            Assert.That((-Fix64.Epsilon * Fix64.Epsilon).RawValue, Is.EqualTo(0L));

            // 1.5 * 1.5 == 2.25 exactly, so nothing is lost there.
            var oneAndAHalf = Fix64.FromFraction(3, 2);
            Assert.That((oneAndAHalf * oneAndAHalf).RawValue, Is.EqualTo(147456L));

            // 1/3 in the format is 21845/65536, and squaring it truncates.
            var oneThird = Fix64.FromFraction(1, 3);
            Assert.That(oneThird.RawValue, Is.EqualTo(21845L));
            Assert.That((oneThird * oneThird).RawValue, Is.EqualTo(7281L));
        }

        [Test]
        public void OverflowThrowsRatherThanWrapping()
        {
            Assert.Throws<OverflowException>(() => { var _ = Fix64.MaxValue + Fix64.One; });
            Assert.Throws<OverflowException>(() => { var _ = Fix64.MinValue - Fix64.One; });
            Assert.Throws<OverflowException>(() => { var _ = Fix64.MaxValue * Fix64.MaxValue; });
            Assert.Throws<OverflowException>(() => { var _ = Fix64.MaxValue / Fix64.Epsilon; });
            Assert.Throws<OverflowException>(() => Fix64.FromInt(long.MaxValue));

            // The one value outside the symmetric range must not be reachable by
            // arithmetic either, or negation would stop being total.
            Assert.Throws<OverflowException>(
                () => { var _ = Fix64.MinValue - Fix64.Epsilon; });
        }

        [Test]
        public void DivisionByZeroThrows()
        {
            Assert.Throws<DivideByZeroException>(() => { var _ = Fix64.One / Fix64.Zero; });
            Assert.Throws<DivideByZeroException>(() => { var _ = Fix64.Zero / Fix64.Zero; });
        }

        [Test]
        public void TextIsTheExactValueRatherThanAnApproximation()
        {
            Assert.That(Fix64.Zero.ToString(), Is.EqualTo("0"));
            Assert.That(Fix64.One.ToString(), Is.EqualTo("1"));
            Assert.That(Fix64.MinusOne.ToString(), Is.EqualTo("-1"));
            Assert.That(Fix64.Half.ToString(), Is.EqualTo("0.5"));
            Assert.That(Fix64.FromInt(-3).ToString(), Is.EqualTo("-3"));
            Assert.That(Fix64.FromFraction(-1, 4).ToString(), Is.EqualTo("-0.25"));

            // One raw step is 2^-16, which terminates after sixteen digits.
            Assert.That(Fix64.Epsilon.ToString(), Is.EqualTo("0.0000152587890625"));
            Assert.That((-Fix64.Epsilon).ToString(), Is.EqualTo("-0.0000152587890625"));

            Assert.That(Fix64.MaxValue.ToString(),
                Is.EqualTo("140737488355327.9999847412109375"));
            Assert.That(Fix64.MinValue.ToString(),
                Is.EqualTo("-140737488355327.9999847412109375"));
        }

        [Test]
        public void ComparisonsFollowTheRawOrder()
        {
            var smaller = Fix64.FromFraction(-3, 2);
            var larger = Fix64.FromFraction(1, 8);

            Assert.That(smaller < larger, Is.True);
            Assert.That(smaller <= larger, Is.True);
            Assert.That(larger > smaller, Is.True);
            Assert.That(larger >= smaller, Is.True);
            Assert.That(smaller == larger, Is.False);
            Assert.That(smaller != larger, Is.True);
            Assert.That(smaller.CompareTo(larger), Is.LessThan(0));
            Assert.That(larger.CompareTo(larger), Is.EqualTo(0));

            var equal = Fix64.FromRaw(Fix64.Half.RawValue);

            Assert.That(Fix64.Half <= equal, Is.True);
            Assert.That(Fix64.Half >= equal, Is.True);
            Assert.That(Fix64.Half < equal, Is.False);
            Assert.That(Fix64.Half > equal, Is.False);
        }

        [Test]
        public void EqualityAndHashCodeAgree()
        {
            var value = Fix64.FromFraction(7, 3);
            var same = Fix64.FromRaw(value.RawValue);

            Assert.That(value.Equals(same), Is.True);
            Assert.That(value.Equals((object)same), Is.True);
            Assert.That(value.Equals("not a number"), Is.False);
            Assert.That(value.GetHashCode(), Is.EqualTo(same.GetHashCode()));
        }

        private static void AssertProduct(long leftRaw, long rightRaw)
        {
            var actual = Fix64.FromRaw(leftRaw) * Fix64.FromRaw(rightRaw);
            var expected = new BigInteger(leftRaw) * rightRaw / (BigInteger.One << Fix64.FractionalBits);

            Assert.That(new BigInteger(actual.RawValue), Is.EqualTo(expected),
                leftRaw + " * " + rightRaw);
        }

        private static void AssertQuotient(long leftRaw, long rightRaw)
        {
            var actual = Fix64.FromRaw(leftRaw) / Fix64.FromRaw(rightRaw);
            var expected = (new BigInteger(leftRaw) << Fix64.FractionalBits) / rightRaw;

            Assert.That(new BigInteger(actual.RawValue), Is.EqualTo(expected),
                leftRaw + " / " + rightRaw);
        }

        private static long[] EdgeCaseRaws()
        {
            return new[]
            {
                0L,
                1L,
                -1L,
                Fix64.RawOne,
                -Fix64.RawOne,
                Fix64.RawOne - 1L,
                -(Fix64.RawOne - 1L),
                65537L,
                -65537L,
                1L << 30,
                -(1L << 30),
            };
        }
    }
}
