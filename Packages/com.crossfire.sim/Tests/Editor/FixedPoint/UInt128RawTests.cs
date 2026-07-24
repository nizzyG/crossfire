#nullable enable

using System;
using System.Numerics;
using Crossfire.Sim.FixedPoint;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.FixedPoint
{
    /// <summary>
    /// The 128-bit backbone, checked against arbitrary-precision arithmetic.
    /// </summary>
    /// <remarks>
    /// <see cref="BigInteger"/> is the oracle: it is exact, and it is a
    /// different implementation from the one under test, so agreement between
    /// them is evidence rather than tautology. It belongs in tests only — the
    /// simulation cannot allocate per operation.
    /// </remarks>
    [TestFixture]
    public sealed class UInt128RawTests
    {
        private const int SweepLength = 2048;

        [Test]
        public void MultiplyMatchesArbitraryPrecision()
        {
            var sampler = new DeterministicSampler(0x9E3779B97F4A7C15UL);

            foreach (var left in EdgeCases())
            {
                foreach (var right in EdgeCases())
                {
                    AssertProduct(left, right);
                }
            }

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                AssertProduct(sampler.NextUInt64(), sampler.NextUInt64());
            }
        }

        [Test]
        public void MultiplyOfTheLargestValuesFillsBothHalves()
        {
            var product = UInt128Raw.Multiply(ulong.MaxValue, ulong.MaxValue);

            // (2^64 - 1)^2 == 2^128 - 2^65 + 1.
            Assert.That(product.High, Is.EqualTo(ulong.MaxValue - 1UL));
            Assert.That(product.Low, Is.EqualTo(1UL));
        }

        [Test]
        public void AddAndSubtractCarryBetweenHalves()
        {
            var justBelowTheBoundary = UInt128Raw.FromUInt64(ulong.MaxValue);
            var sum = UInt128Raw.Add(justBelowTheBoundary, UInt128Raw.FromUInt64(1UL));

            Assert.That(sum.High, Is.EqualTo(1UL));
            Assert.That(sum.Low, Is.EqualTo(0UL));

            var difference = UInt128Raw.Subtract(sum, UInt128Raw.FromUInt64(1UL));

            Assert.That(difference.High, Is.EqualTo(0UL));
            Assert.That(difference.Low, Is.EqualTo(ulong.MaxValue));
        }

        [Test]
        public void ShiftsMatchArbitraryPrecision()
        {
            var sampler = new DeterministicSampler(0xC2B2AE3D27D4EB4FUL);
            var mask = (BigInteger.One << 128) - BigInteger.One;

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var value = new UInt128Raw(sampler.NextUInt64(), sampler.NextUInt64());
                var expected = ToBigInteger(value);

                for (var bits = 0; bits <= 128; bits++)
                {
                    Assert.That(
                        ToBigInteger(value.ShiftRight(bits)),
                        Is.EqualTo(expected >> bits),
                        "right shift by " + bits);

                    Assert.That(
                        ToBigInteger(value.ShiftLeft(bits)),
                        Is.EqualTo((expected << bits) & mask),
                        "left shift by " + bits);
                }
            }
        }

        [Test]
        public void DivideMatchesArbitraryPrecision()
        {
            var sampler = new DeterministicSampler(0x165667B19E3779F9UL);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var dividend = new UInt128Raw(sampler.NextUInt64(), sampler.NextUInt64());
                var divisor = sampler.NextUInt64();

                if (divisor == 0UL)
                {
                    divisor = 1UL;
                }

                AssertQuotient(dividend, divisor);
            }

            // Divisors above long.MaxValue push the running remainder to 65 bits,
            // which is the one place the division loop could quietly lose a bit.
            AssertQuotient(new UInt128Raw(ulong.MaxValue, ulong.MaxValue), ulong.MaxValue);
            AssertQuotient(new UInt128Raw(ulong.MaxValue, ulong.MaxValue), 1UL << 63);
            AssertQuotient(new UInt128Raw(0UL, ulong.MaxValue), (1UL << 63) + 1UL);
        }

        [Test]
        public void DivideByZeroThrows()
        {
            var value = UInt128Raw.FromUInt64(1UL);

            Assert.Throws<DivideByZeroException>(() => value.DivideBy(0UL, out _));
        }

        [Test]
        public void SquareRootIsTheLargestRootWhoseSquareFits()
        {
            var sampler = new DeterministicSampler(0x27D4EB2F165667C5UL);

            AssertSquareRoot(UInt128Raw.Zero);
            AssertSquareRoot(UInt128Raw.FromUInt64(1UL));
            AssertSquareRoot(new UInt128Raw(ulong.MaxValue, ulong.MaxValue));

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                AssertSquareRoot(new UInt128Raw(sampler.NextUInt64(), sampler.NextUInt64()));

                // Narrow values exercise the leading-bit search on its own.
                AssertSquareRoot(UInt128Raw.FromUInt64(sampler.NextUInt64()));
            }
        }

        [Test]
        public void SquareRootOfAPerfectSquareIsExact()
        {
            for (var root = 0UL; root < 4096UL; root++)
            {
                Assert.That(UInt128Raw.Multiply(root, root).IntegerSquareRoot(), Is.EqualTo(root));
            }

            Assert.That(UInt128Raw.Multiply(uint.MaxValue, uint.MaxValue).IntegerSquareRoot(),
                Is.EqualTo((ulong)uint.MaxValue));
        }

        [Test]
        public void PowerOfTwoCoversTheWholeWidth()
        {
            for (var exponent = 0; exponent < 128; exponent++)
            {
                Assert.That(
                    ToBigInteger(UInt128Raw.PowerOfTwo(exponent)),
                    Is.EqualTo(BigInteger.One << exponent));
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => UInt128Raw.PowerOfTwo(128));
            Assert.Throws<ArgumentOutOfRangeException>(() => UInt128Raw.PowerOfTwo(-1));
        }

        private static void AssertProduct(ulong left, ulong right)
        {
            Assert.That(
                ToBigInteger(UInt128Raw.Multiply(left, right)),
                Is.EqualTo(new BigInteger(left) * right),
                left + " * " + right);
        }

        private static void AssertQuotient(UInt128Raw dividend, ulong divisor)
        {
            var quotient = dividend.DivideBy(divisor, out var remainder);
            var exact = ToBigInteger(dividend);

            Assert.That(ToBigInteger(quotient), Is.EqualTo(exact / divisor), "quotient");
            Assert.That(new BigInteger(remainder), Is.EqualTo(exact % divisor), "remainder");
        }

        private static void AssertSquareRoot(UInt128Raw value)
        {
            var root = new BigInteger(value.IntegerSquareRoot());
            var exact = ToBigInteger(value);

            // The successor is computed in arbitrary precision because the root
            // of the largest 128-bit value is ulong.MaxValue, and incrementing
            // it in machine words would wrap.
            Assert.That(root * root, Is.LessThanOrEqualTo(exact), "root is not too large");
            Assert.That((root + BigInteger.One) * (root + BigInteger.One),
                Is.GreaterThan(exact), "root is not too small");
        }

        private static ulong[] EdgeCases()
        {
            return new[]
            {
                0UL,
                1UL,
                2UL,
                uint.MaxValue,
                1UL << 32,
                (1UL << 32) + 1UL,
                1UL << 63,
                ulong.MaxValue - 1UL,
                ulong.MaxValue,
            };
        }

        private static BigInteger ToBigInteger(UInt128Raw value)
        {
            return (new BigInteger(value.High) << 64) + value.Low;
        }
    }
}
