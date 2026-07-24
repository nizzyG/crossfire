#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>Which of the two pucks this is.</summary>
    /// <remarks>
    /// Canon, not decoration: the Milton Bradley and Hasbro editions ship a
    /// triangle and a star, and either one in the far goal is a point. They are
    /// identity, not placeholders (ADR-0005).
    /// </remarks>
    public enum PuckShape
    {
        Triangle = 0,
        Star = 1,
    }

    /// <summary>
    /// The two puck outlines, as polygons in the puck's own frame.
    /// </summary>
    /// <remarks>
    /// Generated at startup from <see cref="Fix64Trig"/> rather than written out
    /// as vertex tables. The trigonometry is integer table lookup, so every
    /// machine builds the identical polygon — and stating the shapes as "three
    /// points around a circle" and "ten alternating points" keeps them legible
    /// as the shapes they are.
    /// </remarks>
    public static class PuckShapes
    {
        private static readonly Fix64 TriangleRadius = Fix64.FromFraction(34, 100);

        private static readonly Fix64 StarOuterRadius = Fix64.FromFraction(36, 100);

        private static readonly Fix64 StarInnerRadius = Fix64.FromFraction(16, 100);

        public static readonly Fix64Vector2[] Triangle = BuildTriangle();

        public static readonly Fix64Vector2[] Star = BuildStar();

        public static Fix64Vector2[] Outline(PuckShape shape)
        {
            return shape == PuckShape.Triangle ? Triangle : Star;
        }

        /// <summary>Where each puck rests at the start of a round.</summary>
        public static Fix64Vector2 SpawnPosition(PuckShape shape)
        {
            return shape == PuckShape.Triangle
                ? new Fix64Vector2(-Fix64.FromFraction(72, 100), Fix64.FromFraction(86, 100))
                : new Fix64Vector2(Fix64.FromFraction(74, 100), -Fix64.FromFraction(84, 100));
        }

        /// <summary>How each puck is turned at the start of a round.</summary>
        public static Fix64 SpawnAngle(PuckShape shape)
        {
            var degrees = shape == PuckShape.Triangle
                ? Fix64.FromInt(28)
                : Fix64.FromInt(-18);

            return degrees * Fix64Trig.Pi / Fix64.FromInt(180);
        }

        private static Fix64Vector2[] BuildTriangle()
        {
            return BuildRing(3, TriangleRadius, TriangleRadius);
        }

        private static Fix64Vector2[] BuildStar()
        {
            return BuildRing(10, StarOuterRadius, StarInnerRadius);
        }

        /// <summary>
        /// Points evenly around a circle, alternating between two radii so that
        /// one call makes both a regular polygon and a star.
        /// </summary>
        /// <remarks>
        /// The ring starts at a quarter turn back so the first vertex points
        /// along negative y, matching the prototype's outlines. It only affects
        /// which way a puck faces at spawn, but the spawn angles were tuned
        /// against it.
        /// </remarks>
        private static Fix64Vector2[] BuildRing(int count, Fix64 outerRadius, Fix64 innerRadius)
        {
            var points = new Fix64Vector2[count];
            var quarterTurn = Fix64Trig.HalfPi;

            for (var index = 0; index < count; index++)
            {
                var angle = (Fix64Trig.TwoPi * Fix64.FromInt(index) / Fix64.FromInt(count))
                    - quarterTurn;

                var radius = (index % 2) == 0 ? outerRadius : innerRadius;

                points[index] = new Fix64Vector2(
                    Fix64Trig.Cos(angle) * radius,
                    Fix64Trig.Sin(angle) * radius);
            }

            return points;
        }
    }
}
