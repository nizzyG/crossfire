#nullable enable

using System;
using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>
    /// Polygon geometry in Q48.16 — the shapes the simulation collides against.
    /// </summary>
    /// <remarks>
    /// Both the board and the pucks are convex-ish polygons rather than circles,
    /// which is what lets a puck spin when struck off-centre. Everything here is
    /// integer arithmetic, so a polygon may be built at run time — the outlines
    /// and the board's edge normals are computed once at startup rather than
    /// generated offline, because <see cref="Fix64Trig"/> and
    /// <see cref="Fix64Vector2.Normalized"/> already give the same answer on
    /// every machine.
    /// </remarks>
    public static class Fix64Polygon
    {
        /// <summary>
        /// Twice the signed area. Positive when the vertices wind
        /// counter-clockwise.
        /// </summary>
        /// <remarks>
        /// The doubling is kept rather than halved away because the callers that
        /// want an area halve it themselves and the ones that want a winding
        /// direction only need the sign — halving here would throw away a bit of
        /// precision for nobody's benefit.
        /// </remarks>
        public static Fix64 DoubleSignedArea(Fix64Vector2[] polygon)
        {
            var total = Fix64.Zero;

            for (var index = 0; index < polygon.Length; index++)
            {
                var start = polygon[index];
                var end = polygon[(index + 1) % polygon.Length];

                total += Fix64Vector2.Cross(start, end);
            }

            return total;
        }

        /// <summary>The distance from the origin to the furthest vertex.</summary>
        public static Fix64 BoundingRadius(Fix64Vector2[] polygon)
        {
            var radius = Fix64.Zero;

            for (var index = 0; index < polygon.Length; index++)
            {
                radius = Fix64Math.Max(radius, polygon[index].Length());
            }

            return radius;
        }

        /// <summary>
        /// How far the shape reaches along an axis, either way from its centre.
        /// </summary>
        /// <remarks>
        /// This is what turns "where on the puck did the ball land" into a
        /// number between nothing and everything: the offset of the contact
        /// along the axis across the puck, divided by this, is how far out
        /// toward the rim the hit was.
        /// </remarks>
        public static Fix64 SupportExtent(Fix64Vector2[] polygon, Fix64Vector2 axis, Fix64 minimum)
        {
            var extent = Fix64.Zero;

            for (var index = 0; index < polygon.Length; index++)
            {
                extent = Fix64Math.Max(extent, Fix64Math.Abs(Fix64Vector2.Dot(polygon[index], axis)));
            }

            return Fix64Math.Max(extent, minimum);
        }

        /// <summary>
        /// Resistance to being spun, for a uniform plate of the given mass.
        /// </summary>
        /// <remarks>
        /// The standard polygon result: the second moment of area, scaled by
        /// density. Computed once per puck at spawn and cached — it depends only
        /// on the outline, and the translation notes single it out as something
        /// the prototype recomputed per collision that we should not.
        /// </remarks>
        public static Fix64 MomentOfInertia(Fix64Vector2[] polygon, Fix64 mass, Fix64 minimum)
        {
            var doubleArea = Fix64.Zero;
            var polarSum = Fix64.Zero;

            for (var index = 0; index < polygon.Length; index++)
            {
                var start = polygon[index];
                var end = polygon[(index + 1) % polygon.Length];
                var cross = Fix64Vector2.Cross(start, end);

                var term = start.LengthSquared()
                    + Fix64Vector2.Dot(start, end)
                    + end.LengthSquared();

                doubleArea += cross;
                polarSum += cross * term;
            }

            var area = Fix64Math.Abs(doubleArea) / Fix64.FromInt(2);

            if (area <= minimum)
            {
                // Degenerate outline: fall back to a disc of the same reach,
                // which is wrong but bounded, rather than dividing by nothing.
                var radius = BoundingRadius(polygon);
                return Fix64Math.Max(mass * radius * radius / Fix64.FromInt(2), minimum);
            }

            var density = mass / area;

            return Fix64Math.Max(
                Fix64Math.Abs(polarSum) * density / Fix64.FromInt(12),
                minimum);
        }

        /// <summary>
        /// Whether a point lies inside, by counting edge crossings along a ray.
        /// </summary>
        public static bool Contains(Fix64Vector2[] polygon, Fix64Vector2 point)
        {
            var inside = false;
            var previous = polygon.Length - 1;

            for (var index = 0; index < polygon.Length; index++)
            {
                var current = polygon[index];
                var last = polygon[previous];

                if ((current.Y > point.Y) != (last.Y > point.Y))
                {
                    var span = last.Y - current.Y;

                    // The straddle test above already rules out a zero span, so
                    // this division is safe without a guard.
                    var crossingX = current.X
                        + ((last.X - current.X) * (point.Y - current.Y) / span);

                    if (point.X < crossingX)
                    {
                        inside = !inside;
                    }
                }

                previous = index;
            }

            return inside;
        }

        /// <summary>The point on a segment closest to the given point.</summary>
        public static Fix64Vector2 NearestPointOnSegment(
            Fix64Vector2 point,
            Fix64Vector2 start,
            Fix64Vector2 end,
            Fix64 minimumLengthSquared)
        {
            var along = end - start;
            var lengthSquared = along.LengthSquared();

            if (lengthSquared <= minimumLengthSquared)
            {
                return start;
            }

            var travel = Fix64Math.Clamp(
                Fix64Vector2.Dot(point - start, along) / lengthSquared,
                Fix64.Zero,
                Fix64.One);

            return start + (along * travel);
        }

        /// <summary>
        /// The closest point on the outline, the outward normal of the edge it
        /// sits on, and how far away it is.
        /// </summary>
        public static PolygonProjection NearestPointOnPolygon(
            Fix64Vector2[] polygon,
            Fix64Vector2 point,
            Fix64 minimumLengthSquared)
        {
            if (polygon.Length == 0)
            {
                throw new ArgumentException(
                    "A polygon needs at least one vertex to project onto.",
                    nameof(polygon));
            }

            var counterClockwise = DoubleSignedArea(polygon) >= Fix64.Zero;
            var bestPoint = Fix64Vector2.Zero;
            var bestNormal = Fix64Vector2.Zero;
            var bestDistanceSquared = Fix64.MaxValue;

            for (var index = 0; index < polygon.Length; index++)
            {
                var start = polygon[index];
                var end = polygon[(index + 1) % polygon.Length];

                var candidate = NearestPointOnSegment(point, start, end, minimumLengthSquared);
                var distanceSquared = Fix64Vector2.DistanceSquared(point, candidate);

                if (distanceSquared >= bestDistanceSquared)
                {
                    continue;
                }

                var edge = end - start;
                var normal = new Fix64Vector2(edge.Y, -edge.X).Normalized();

                bestDistanceSquared = distanceSquared;
                bestPoint = candidate;
                bestNormal = counterClockwise ? normal : -normal;
            }

            return new PolygonProjection(
                bestPoint,
                bestNormal,
                Fix64Vector2.Distance(point, bestPoint));
        }

        /// <summary>
        /// The inward unit normal of every edge, in vertex order.
        /// </summary>
        /// <remarks>
        /// Precomputed for the board, whose shape never changes. Wall collision
        /// runs on every projectile and puck every tick against every edge, and
        /// normalising is the one operation there that costs a square root.
        /// </remarks>
        public static Fix64Vector2[] InwardEdgeNormals(Fix64Vector2[] polygon)
        {
            var normals = new Fix64Vector2[polygon.Length];

            for (var index = 0; index < polygon.Length; index++)
            {
                var start = polygon[index];
                var end = polygon[(index + 1) % polygon.Length];
                var edge = end - start;

                normals[index] = new Fix64Vector2(-edge.Y, edge.X).Normalized();
            }

            return normals;
        }
    }

    /// <summary>
    /// Where a point lands against a polygon's outline.
    /// </summary>
    public readonly struct PolygonProjection
    {
        public PolygonProjection(Fix64Vector2 point, Fix64Vector2 normal, Fix64 distance)
        {
            Point = point;
            Normal = normal;
            Distance = distance;
        }

        /// <summary>The closest point on the outline.</summary>
        public Fix64Vector2 Point { get; }

        /// <summary>The outward unit normal of the edge that point sits on.</summary>
        public Fix64Vector2 Normal { get; }

        /// <summary>Distance from the queried point to <see cref="Point"/>.</summary>
        public Fix64 Distance { get; }
    }
}
