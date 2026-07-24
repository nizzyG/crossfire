#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>
    /// Motion helpers the physics needs and a general fixed-point library does
    /// not owe it.
    /// </summary>
    /// <remarks>
    /// These live on the simulation side of the seam rather than in
    /// <c>Crossfire.Sim.FixedPoint</c> because they encode decisions about
    /// motion — that friction removes a fixed amount of speed per second rather
    /// than a proportion of it, that exceeding a speed limit rescales rather
    /// than clips per axis — which are physics choices, not arithmetic.
    /// </remarks>
    public static class SimulationMath
    {
        /// <summary>
        /// Moves a value toward a target by at most <paramref name="maxDelta"/>,
        /// landing exactly on it rather than overshooting.
        /// </summary>
        public static Fix64 MoveToward(Fix64 current, Fix64 target, Fix64 maxDelta)
        {
            var difference = target - current;

            if (Fix64Math.Abs(difference) <= maxDelta)
            {
                return target;
            }

            return current + (difference.RawValue < 0L ? -maxDelta : maxDelta);
        }

        /// <summary>
        /// Shortens a vector toward zero by at most <paramref name="maxDelta"/>,
        /// keeping its direction.
        /// </summary>
        /// <remarks>
        /// This is how the prototype models friction, and it is the right model
        /// for a puck on a board: sliding contact takes a roughly constant bite
        /// out of speed regardless of how fast the puck is going, so a puck
        /// slows evenly and then stops, rather than approaching rest forever.
        /// </remarks>
        public static Fix64Vector2 MoveTowardZero(Fix64Vector2 value, Fix64 maxDelta)
        {
            var length = value.Length();

            if (length <= maxDelta || length == Fix64.Zero)
            {
                return Fix64Vector2.Zero;
            }

            return value * ((length - maxDelta) / length);
        }

        /// <summary>
        /// Caps a vector's magnitude, leaving shorter ones untouched.
        /// </summary>
        public static Fix64Vector2 LimitLength(Fix64Vector2 value, Fix64 maximum)
        {
            var length = value.Length();

            if (length <= maximum || length == Fix64.Zero)
            {
                return value;
            }

            return value * (maximum / length);
        }

        /// <summary>
        /// Folds an angle back into one turn around zero.
        /// </summary>
        /// <remarks>
        /// <see cref="Fix64Trig"/> reduces any angle on its own, so this is not
        /// needed for correctness. It is needed because a puck's angle
        /// accumulates every tick of every match, and an unbounded value would
        /// eventually leave the format — and because a bounded angle makes the
        /// state hash readable when a desync has to be chased.
        /// </remarks>
        public static Fix64 WrapAngle(Fix64 radians)
        {
            if (Fix64Math.Abs(radians) <= Fix64Trig.Pi)
            {
                return radians;
            }

            var turns = Fix64Math.Round(radians / Fix64Trig.TwoPi);

            return radians - (Fix64Trig.TwoPi * turns);
        }

        /// <summary>
        /// A unit vector along <paramref name="value"/>, or zero if it has no
        /// meaningful direction.
        /// </summary>
        /// <remarks>
        /// The explicit floor matters more than it looks. Two bodies at very
        /// nearly the same place produce a tiny offset whose normalisation is
        /// dominated by the last bit or two of each component — a direction
        /// that is deterministic but arbitrary. Refusing to answer below a
        /// threshold keeps the physics from acting on noise.
        /// </remarks>
        public static bool TryDirection(Fix64Vector2 value, out Fix64Vector2 direction, out Fix64 length)
        {
            length = value.Length();

            if (length <= SimulationSettings.ContactEpsilon)
            {
                direction = Fix64Vector2.Zero;
                return false;
            }

            direction = value / length;
            return true;
        }

        /// <summary>Rotates a vector about the origin.</summary>
        public static Fix64Vector2 Rotate(Fix64Vector2 value, Fix64 radians)
        {
            var cos = Fix64Trig.Cos(radians);
            var sin = Fix64Trig.Sin(radians);

            return new Fix64Vector2(
                (value.X * cos) - (value.Y * sin),
                (value.X * sin) + (value.Y * cos));
        }
    }
}
