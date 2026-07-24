#nullable enable

using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Simulation
{
    [TestFixture]
    public sealed class Fix64PolygonTests
    {
        /// <summary>A unit square, wound counter-clockwise.</summary>
        private static readonly Fix64Vector2[] UnitSquare =
        {
            new Fix64Vector2(-Fix64.One, -Fix64.One),
            new Fix64Vector2(Fix64.One, -Fix64.One),
            new Fix64Vector2(Fix64.One, Fix64.One),
            new Fix64Vector2(-Fix64.One, Fix64.One),
        };

        [Test]
        public void SignedAreaMeasuresTheShapeAndItsWinding()
        {
            // A 2x2 square has area 4, so twice the signed area is 8.
            Assert.That(
                Fix64Polygon.DoubleSignedArea(UnitSquare),
                Is.EqualTo(Fix64.FromInt(8)));

            var clockwise = new[] { UnitSquare[3], UnitSquare[2], UnitSquare[1], UnitSquare[0] };

            Assert.That(
                Fix64Polygon.DoubleSignedArea(clockwise),
                Is.EqualTo(Fix64.FromInt(-8)),
                "reversing the winding flips the sign");
        }

        [Test]
        public void BoundingRadiusReachesTheFurthestCorner()
        {
            var expected = Fix64Math.Sqrt(Fix64.FromInt(2));
            var drift = Fix64Math.Abs(Fix64Polygon.BoundingRadius(UnitSquare) - expected);

            Assert.That(drift, Is.LessThanOrEqualTo(Fix64.FromRaw(2L)));
        }

        [Test]
        public void SupportExtentMeasuresTheReachAlongAnAxis()
        {
            Assert.That(
                Fix64Polygon.SupportExtent(UnitSquare, Fix64Vector2.UnitX, Fix64.Zero),
                Is.EqualTo(Fix64.One));

            Assert.That(
                Fix64Polygon.SupportExtent(UnitSquare, Fix64Vector2.UnitY, Fix64.Zero),
                Is.EqualTo(Fix64.One));

            // Never below the floor, so callers can divide by it.
            Assert.That(
                Fix64Polygon.SupportExtent(
                    new[] { Fix64Vector2.Zero },
                    Fix64Vector2.UnitX,
                    SimulationSettings.ContactEpsilon),
                Is.EqualTo(SimulationSettings.ContactEpsilon));
        }

        [Test]
        public void ContainmentSeparatesInsideFromOutside()
        {
            Assert.That(Fix64Polygon.Contains(UnitSquare, Fix64Vector2.Zero), Is.True);
            Assert.That(
                Fix64Polygon.Contains(UnitSquare, new Fix64Vector2(Fix64.Half, -Fix64.Half)),
                Is.True);
            Assert.That(
                Fix64Polygon.Contains(UnitSquare, new Fix64Vector2(Fix64.FromInt(2), Fix64.Zero)),
                Is.False);
            Assert.That(
                Fix64Polygon.Contains(UnitSquare, new Fix64Vector2(Fix64.Zero, -Fix64.FromInt(3))),
                Is.False);
        }

        [Test]
        public void ProjectingOntoASegmentClampsToItsEnds()
        {
            var start = new Fix64Vector2(-Fix64.One, Fix64.Zero);
            var end = new Fix64Vector2(Fix64.One, Fix64.Zero);

            Assert.That(
                Fix64Polygon.NearestPointOnSegment(
                    new Fix64Vector2(Fix64.Zero, Fix64.FromInt(5)),
                    start,
                    end,
                    SimulationSettings.ContactEpsilonSquared),
                Is.EqualTo(Fix64Vector2.Zero),
                "straight above the middle");

            Assert.That(
                Fix64Polygon.NearestPointOnSegment(
                    new Fix64Vector2(Fix64.FromInt(9), Fix64.FromInt(9)),
                    start,
                    end,
                    SimulationSettings.ContactEpsilonSquared),
                Is.EqualTo(end),
                "past the far end");

            Assert.That(
                Fix64Polygon.NearestPointOnSegment(
                    Fix64Vector2.Zero,
                    start,
                    start,
                    SimulationSettings.ContactEpsilonSquared),
                Is.EqualTo(start),
                "a degenerate segment answers with itself");
        }

        [Test]
        public void ProjectingOntoAPolygonFindsTheNearestEdgeAndItsOutwardNormal()
        {
            var above = new Fix64Vector2(Fix64.Zero, Fix64.FromInt(3));
            var projection = Fix64Polygon.NearestPointOnPolygon(
                UnitSquare,
                above,
                SimulationSettings.ContactEpsilonSquared);

            Assert.That(projection.Point, Is.EqualTo(new Fix64Vector2(Fix64.Zero, Fix64.One)));
            Assert.That(projection.Distance, Is.EqualTo(Fix64.FromInt(2)));
            Assert.That(projection.Normal, Is.EqualTo(Fix64Vector2.UnitY), "outward");

            var below = Fix64Polygon.NearestPointOnPolygon(
                UnitSquare,
                new Fix64Vector2(Fix64.Zero, -Fix64.FromInt(3)),
                SimulationSettings.ContactEpsilonSquared);

            Assert.That(below.Normal, Is.EqualTo(-Fix64Vector2.UnitY), "outward the other way");
        }

        /// <summary>
        /// Whichever way the vertices are listed, the outward normal must still
        /// point out — otherwise a puck authored with the opposite winding would
        /// pull balls in rather than push them away.
        /// </summary>
        [Test]
        public void OutwardNormalsDoNotDependOnTheWindingDirection()
        {
            var clockwise = new[] { UnitSquare[3], UnitSquare[2], UnitSquare[1], UnitSquare[0] };
            var above = new Fix64Vector2(Fix64.Zero, Fix64.FromInt(3));

            Assert.That(
                Fix64Polygon.NearestPointOnPolygon(
                    clockwise, above, SimulationSettings.ContactEpsilonSquared).Normal,
                Is.EqualTo(Fix64Vector2.UnitY));
        }

        [Test]
        public void MomentOfInertiaMatchesTheKnownResultForASquarePlate()
        {
            // For a square plate of side s about its centre: m * s^2 / 6.
            // Here s = 2 and m = 3, so the answer is 2.
            var actual = Fix64Polygon.MomentOfInertia(
                UnitSquare,
                Fix64.FromInt(3),
                SimulationSettings.ContactEpsilon);

            var drift = Fix64Math.Abs(actual - Fix64.FromInt(2));

            Assert.That(drift, Is.LessThanOrEqualTo(Fix64.FromRaw(16L)), "was " + actual);
        }

        [Test]
        public void MomentOfInertiaStaysUsableForADegenerateOutline()
        {
            var line = new[]
            {
                new Fix64Vector2(-Fix64.One, Fix64.Zero),
                new Fix64Vector2(Fix64.One, Fix64.Zero),
            };

            var actual = Fix64Polygon.MomentOfInertia(
                line,
                Fix64.One,
                SimulationSettings.ContactEpsilon);

            Assert.That(actual, Is.GreaterThanOrEqualTo(SimulationSettings.ContactEpsilon),
                "never zero, so callers can divide by it");
        }

        [Test]
        public void BothPuckOutlinesAreWellFormed()
        {
            foreach (var shape in new[] { PuckShape.Triangle, PuckShape.Star })
            {
                var outline = PuckShapes.Outline(shape);

                Assert.That(outline.Length, Is.EqualTo(shape == PuckShape.Triangle ? 3 : 10));

                Assert.That(
                    Fix64Polygon.DoubleSignedArea(outline),
                    Is.Not.EqualTo(Fix64.Zero),
                    shape + " encloses area");

                Assert.That(
                    Fix64Polygon.Contains(outline, Fix64Vector2.Zero),
                    Is.True,
                    shape + " contains its own centre of rotation");

                Assert.That(
                    Fix64Polygon.MomentOfInertia(outline, Fix64.One, SimulationSettings.ContactEpsilon),
                    Is.GreaterThan(Fix64.Zero),
                    shape + " resists being spun");
            }
        }

        /// <summary>
        /// The star has to actually alternate, or it is a decagon wearing a
        /// star's name and its edge hits would spin pucks quite differently.
        /// </summary>
        [Test]
        public void TheStarAlternatesBetweenPointsAndValleys()
        {
            var star = PuckShapes.Star;

            for (var index = 0; index < star.Length; index += 2)
            {
                var point = star[index].Length();
                var valley = star[index + 1].Length();

                Assert.That(point, Is.GreaterThan(valley), "point " + index + " reaches further");
            }
        }
    }
}
