#nullable enable

using System.Numerics;
using Crossfire.Sim.FixedPoint;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.FixedPoint
{
    [TestFixture]
    public sealed class Fix64Vector2Tests
    {
        private const int SweepLength = 4096;
        private const int SafeMagnitudeBits = 31;

        [Test]
        public void ComponentwiseArithmeticBehavesAsExpected()
        {
            var left = Vector(3, 4);
            var right = Vector(-1, 2);

            Assert.That(left + right, Is.EqualTo(Vector(2, 6)));
            Assert.That(left - right, Is.EqualTo(Vector(4, 2)));
            Assert.That(-left, Is.EqualTo(Vector(-3, -4)));
            Assert.That(left * Fix64.FromInt(2), Is.EqualTo(Vector(6, 8)));
            Assert.That(Fix64.FromInt(2) * left, Is.EqualTo(Vector(6, 8)));
            Assert.That(left / Fix64.FromInt(2), Is.EqualTo(new Fix64Vector2(
                Fix64.FromFraction(3, 2),
                Fix64.FromInt(2))));
        }

        [Test]
        public void DotAndCrossProduceTheExpectedScalars()
        {
            var left = Vector(3, 4);
            var right = Vector(-2, 5);

            Assert.That(Fix64Vector2.Dot(left, right), Is.EqualTo(Fix64.FromInt(14)));
            Assert.That(Fix64Vector2.Cross(left, right), Is.EqualTo(Fix64.FromInt(23)));

            // Perpendicular vectors have no dot; parallel ones have no cross.
            Assert.That(
                Fix64Vector2.Dot(Fix64Vector2.UnitX, Fix64Vector2.UnitY),
                Is.EqualTo(Fix64.Zero));
            Assert.That(
                Fix64Vector2.Cross(left, left * Fix64.FromInt(3)),
                Is.EqualTo(Fix64.Zero));

            // Cross is antisymmetric, dot is symmetric.
            Assert.That(Fix64Vector2.Cross(right, left),
                Is.EqualTo(-Fix64Vector2.Cross(left, right)));
            Assert.That(Fix64Vector2.Dot(right, left),
                Is.EqualTo(Fix64Vector2.Dot(left, right)));
        }

        [Test]
        public void LengthIsExactOnThePythagoreanTriples()
        {
            Assert.That(Vector(3, 4).Length(), Is.EqualTo(Fix64.FromInt(5)));
            Assert.That(Vector(-3, 4).Length(), Is.EqualTo(Fix64.FromInt(5)));
            Assert.That(Vector(3, -4).Length(), Is.EqualTo(Fix64.FromInt(5)));
            Assert.That(Vector(5, 12).Length(), Is.EqualTo(Fix64.FromInt(13)));
            Assert.That(Vector(8, 15).Length(), Is.EqualTo(Fix64.FromInt(17)));

            Assert.That(Fix64Vector2.Zero.Length(), Is.EqualTo(Fix64.Zero));
            Assert.That(Fix64Vector2.UnitX.Length(), Is.EqualTo(Fix64.One));

            Assert.That(Vector(3, 4).LengthSquared(), Is.EqualTo(Fix64.FromInt(25)));
            Assert.That(Fix64Vector2.Distance(Vector(1, 1), Vector(4, 5)),
                Is.EqualTo(Fix64.FromInt(5)));
            Assert.That(Fix64Vector2.DistanceSquared(Vector(1, 1), Vector(4, 5)),
                Is.EqualTo(Fix64.FromInt(25)));
        }

        [Test]
        public void LengthIsTheLargestValueWhoseSquareFits()
        {
            var sampler = new DeterministicSampler(0x9E3779B185EBCA87UL);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var vector = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(SafeMagnitudeBits)),
                    Fix64.FromRaw(sampler.NextSigned(SafeMagnitudeBits)));

                // The raw values already carry 2^16, so their squares carry
                // 2^32 and the root brings that back to 2^16 unaided. That is
                // why the expectation needs no rescaling.
                var x = new BigInteger(vector.X.RawValue);
                var y = new BigInteger(vector.Y.RawValue);
                var sumOfSquares = (x * x) + (y * y);
                var length = new BigInteger(vector.Length().RawValue);

                Assert.That(length * length, Is.LessThanOrEqualTo(sumOfSquares),
                    "length is not too large");
                Assert.That((length + BigInteger.One) * (length + BigInteger.One),
                    Is.GreaterThan(sumOfSquares), "length is not too small");

                // Magnitude ignores the sign of either component.
                Assert.That((-vector).Length(), Is.EqualTo(vector.Length()));
            }
        }

        [Test]
        public void NormalisingProducesAUnitVectorAndToleratesZero()
        {
            var normalised = Vector(3, 4).Normalized();

            Assert.That(normalised.X, Is.EqualTo(Fix64.FromFraction(3, 5)));
            Assert.That(normalised.Y, Is.EqualTo(Fix64.FromFraction(4, 5)));

            Assert.That(Fix64Vector2.UnitY.Normalized(), Is.EqualTo(Fix64Vector2.UnitY));

            // Coincident bodies are ordinary in a collision solver.
            Assert.That(Fix64Vector2.Zero.Normalized(), Is.EqualTo(Fix64Vector2.Zero));

            var sampler = new DeterministicSampler(0xFF51AFD7ED558CCDUL);
            var tolerance = Fix64.FromRaw(4L);

            for (var iteration = 0; iteration < SweepLength; iteration++)
            {
                var vector = new Fix64Vector2(
                    Fix64.FromRaw(sampler.NextSigned(24)),
                    Fix64.FromRaw(sampler.NextSigned(24)));

                if (vector == Fix64Vector2.Zero)
                {
                    continue;
                }

                var drift = Fix64Math.Abs(vector.Normalized().Length() - Fix64.One);

                Assert.That(drift, Is.LessThanOrEqualTo(tolerance), "unit length at " + vector);
            }
        }

        [Test]
        public void InterpolationHitsBothEndpoints()
        {
            var start = Vector(-2, 6);
            var end = Vector(10, -4);

            Assert.That(Fix64Vector2.Lerp(start, end, Fix64.Zero), Is.EqualTo(start));
            Assert.That(Fix64Vector2.Lerp(start, end, Fix64.One), Is.EqualTo(end));
            Assert.That(Fix64Vector2.Lerp(start, end, Fix64.Half), Is.EqualTo(Vector(4, 1)));
        }

        [Test]
        public void EqualityAndTextReadAsExpected()
        {
            var value = Vector(3, -4);
            var same = Vector(3, -4);

            Assert.That(value == same, Is.True);
            Assert.That(value != Fix64Vector2.One, Is.True);
            Assert.That(value.Equals((object)same), Is.True);
            Assert.That(value.Equals("not a vector"), Is.False);
            Assert.That(value.GetHashCode(), Is.EqualTo(same.GetHashCode()));

            Assert.That(new Fix64Vector2(Fix64.Half, -Fix64.Half).ToString(),
                Is.EqualTo("(0.5, -0.5)"));
        }

        private static Fix64Vector2 Vector(long x, long y)
        {
            return new Fix64Vector2(Fix64.FromInt(x), Fix64.FromInt(y));
        }
    }
}
