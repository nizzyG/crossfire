#nullable enable

using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.FixedPoint;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Simulation
{
    [TestFixture]
    public sealed class BoardGeometryTests
    {
        [Test]
        public void TheOutlineIsWoundCounterClockwiseSoItsNormalsPointInward()
        {
            Assert.That(
                Fix64Polygon.DoubleSignedArea(BoardGeometry.Outline),
                Is.GreaterThan(Fix64.Zero),
                "winding");

            // Every inward normal must actually face the middle of the board.
            for (var index = 0; index < BoardGeometry.Outline.Length; index++)
            {
                var toCentre = -BoardGeometry.Outline[index];

                Assert.That(
                    Fix64Vector2.Dot(BoardGeometry.InwardNormals[index], toCentre),
                    Is.GreaterThan(Fix64.Zero),
                    "normal " + index + " faces inward");
            }
        }

        [Test]
        public void TheNormalsAreUnitLength()
        {
            var tolerance = Fix64.FromRaw(4L);

            for (var index = 0; index < BoardGeometry.InwardNormals.Length; index++)
            {
                var drift = Fix64Math.Abs(BoardGeometry.InwardNormals[index].Length() - Fix64.One);

                Assert.That(drift, Is.LessThanOrEqualTo(tolerance), "normal " + index);
            }
        }

        /// <summary>
        /// The fairness property the whole project rests on. If the two halves
        /// were not exact reflections, one player would be playing a subtly
        /// different board — and no desync test would ever notice, because both
        /// peers would agree about the unfairness.
        /// </summary>
        [Test]
        public void TheTwoHalvesAreExactMirrors()
        {
            for (var index = 0; index < BoardGeometry.Outline.Length; index++)
            {
                var vertex = BoardGeometry.Outline[index];
                var opposite = BoardGeometry.Outline[
                    (index + (BoardGeometry.Outline.Length / 2)) % BoardGeometry.Outline.Length];

                Assert.That(opposite, Is.EqualTo(-vertex), "vertex " + index);
            }

            Assert.That(BoardGeometry.TopCannon, Is.EqualTo(-BoardGeometry.BottomCannon));
        }

        [Test]
        public void FiringMirrorsBetweenTheTwoPlayers()
        {
            var sampler = new DeterministicSampler(0x51AFD7ED558CCDFFUL);

            for (var iteration = 0; iteration < 512; iteration++)
            {
                var aim = Fix64.FromRaw(sampler.NextSigned(18));

                Assert.That(
                    BoardGeometry.FireDirection(PlayerSlot.Top, aim),
                    Is.EqualTo(-BoardGeometry.FireDirection(PlayerSlot.Bottom, aim)),
                    "aim " + aim);
            }
        }

        [Test]
        public void AnUnaimedShotTravelsStraightDownTheBoard()
        {
            var bottom = BoardGeometry.FireDirection(PlayerSlot.Bottom, Fix64.Zero);

            Assert.That(bottom.X, Is.EqualTo(Fix64.Zero));
            Assert.That(bottom.Y, Is.EqualTo(Fix64.One), "toward the far goal");

            // And it must be aimed at the opponent's goal, not the wall beside it.
            Assert.That(
                BoardGeometry.EndAt(BoardGeometry.BottomCannon + (bottom * Fix64.FromInt(29))),
                Is.EqualTo(BoardEnd.Top));
        }

        [Test]
        public void TheCannonsSitBehindTheirOwnGoals()
        {
            Assert.That(BoardGeometry.Contains(BoardGeometry.BottomCannon, Fix64.Zero), Is.False);
            Assert.That(BoardGeometry.Contains(BoardGeometry.TopCannon, Fix64.Zero), Is.False);

            Assert.That(BoardGeometry.EndAt(BoardGeometry.BottomCannon), Is.EqualTo(BoardEnd.Bottom));
            Assert.That(BoardGeometry.EndAt(BoardGeometry.TopCannon), Is.EqualTo(BoardEnd.Top));
        }

        [Test]
        public void TheCentreAndTheSpawnPointsAreInsideTheWalls()
        {
            Assert.That(BoardGeometry.Contains(Fix64Vector2.Zero, Fix64.One), Is.True);

            foreach (var shape in new[] { PuckShape.Triangle, PuckShape.Star })
            {
                var outline = PuckShapes.Outline(shape);

                Assert.That(
                    BoardGeometry.Contains(
                        PuckShapes.SpawnPosition(shape),
                        Fix64Polygon.BoundingRadius(outline)),
                    Is.True,
                    shape + " spawns clear of the walls");
            }
        }

        [Test]
        public void AGoalBelongsToThePlayerWhoDroveThePuckIntoIt()
        {
            // Driving a puck into the far end scores for you, not against you.
            Assert.That(BoardGeometry.ScorerFor(BoardEnd.Top), Is.EqualTo(PlayerSlot.Bottom));
            Assert.That(BoardGeometry.ScorerFor(BoardEnd.Bottom), Is.EqualTo(PlayerSlot.Top));

            // But a ball rolling back to an end belongs to the player standing there.
            Assert.That(BoardGeometry.CollectorFor(BoardEnd.Top), Is.EqualTo(PlayerSlot.Top));
            Assert.That(BoardGeometry.CollectorFor(BoardEnd.Bottom), Is.EqualTo(PlayerSlot.Bottom));
        }

        [Test]
        public void AGoalMouthIsNarrowerThanTheEndWall()
        {
            var justInsideTheMouth = new Fix64Vector2(Fix64.FromInt(2), -Fix64.FromInt(14));
            var besideTheMouth = new Fix64Vector2(Fix64.FromFraction(21, 10), -Fix64.FromInt(14));

            Assert.That(BoardGeometry.EndAt(justInsideTheMouth), Is.EqualTo(BoardEnd.Bottom));
            Assert.That(BoardGeometry.EndAt(besideTheMouth), Is.EqualTo(BoardEnd.None));
            Assert.That(BoardGeometry.EndAt(Fix64Vector2.Zero), Is.EqualTo(BoardEnd.None));
        }
    }
}
