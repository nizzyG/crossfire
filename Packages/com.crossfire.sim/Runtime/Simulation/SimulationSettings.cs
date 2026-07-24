#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>
    /// Every tuning value the simulation runs on, in Q48.16.
    /// </summary>
    /// <remarks>
    /// <para>
    /// These are compile-time constants rather than a configuration object that
    /// travels with a match, and that is a determinism decision rather than a
    /// convenience one. Two peers running identical code but different
    /// restitution values would diverge on the first bounce, with no bad input
    /// and no bad arithmetic to find — the hardest possible desync to chase.
    /// Baking them in removes the failure mode entirely: the build is the
    /// agreement. Tuning means editing here and shipping both sides.
    /// </para>
    /// <para>
    /// The values come from the Godot prototype's <c>PhysicsConfig</c> and
    /// <c>MatchRulesData</c>, with its global projectile scaling already folded
    /// in — it exported a radius of 0.075 and a scale of 1.6, and what the
    /// physics actually saw was 0.12. Carrying the two separately would preserve
    /// an accident of how the prototype's inspector was organised.
    /// </para>
    /// <para>
    /// They are written as ratios because that is exact: <c>FromFraction(55,
    /// 100)</c> says 0.55 and truncates once, where a decimal literal would have
    /// to be a float first. Expect the feel constants to move in playtest — the
    /// translation notes flag roughly six of them as tuned against float physics
    /// and not guaranteed to survive the format change feeling the same.
    /// </para>
    /// </remarks>
    public static class SimulationSettings
    {
        /// <summary>
        /// Simulation ticks per second. The rate the whole match is defined in:
        /// durations below are tick counts, not seconds, so that time advances
        /// by counting rather than by accumulating a fraction.
        /// </summary>
        public const int TicksPerSecond = 60;

        /// <summary>The timestep, as the fraction it exactly is.</summary>
        public static readonly Fix64 SecondsPerTick = Fix64.FromFraction(1, TicksPerSecond);

        // ── Match ───────────────────────────────────────────────────────────

        /// <summary>Goals to win. Canon, and the only win condition (ADR-0001).</summary>
        public const int GoalsToWin = 3;

        /// <summary>Steel balls each player starts with. Canon: 40 in the box, 20 each.</summary>
        public const int StartingBalls = 20;

        /// <summary>Ticks between shots — the cannon's mechanical rate.</summary>
        public const int FireIntervalTicks = 7;

        /// <summary>
        /// How wide the cannon can swing either side of straight ahead.
        /// </summary>
        public static readonly Fix64 MaxAimRadians = Fix64Trig.Pi * Fix64.FromFraction(42, 180);

        // ── Projectiles ─────────────────────────────────────────────────────

        public static readonly Fix64 ProjectileRadius = Fix64.FromFraction(12, 100);

        public static readonly Fix64 ProjectileSpeed = Fix64.FromFraction(1323, 100);

        public static readonly Fix64 ProjectileMass = Fix64.FromFraction(544, 1000);

        public static readonly Fix64 ProjectileRestitution = Fix64.FromFraction(55, 100);

        /// <summary>Restitution when two balls in flight strike each other.</summary>
        public static readonly Fix64 ProjectilePairRestitution = Fix64.FromFraction(82, 100);

        /// <summary>Ticks a ball lives before it is treated as spent.</summary>
        public const int ProjectileLifetimeTicks = 4 * TicksPerSecond;

        /// <summary>Wall bounces before a ball is treated as spent.</summary>
        public const int ProjectileMaxBounces = 10;

        /// <summary>A ball must be at least this old before stalling can retire it.</summary>
        public const int ProjectileStallMinAgeTicks = TicksPerSecond;

        /// <summary>Below this speed, an old ball has stopped being in play.</summary>
        public static readonly Fix64 ProjectileStallSpeed = Fix64.FromFraction(45, 100);

        /// <summary>
        /// Ticks before a freshly fired ball can drop into a basin.
        /// </summary>
        /// <remarks>
        /// The cannon sits behind its own goal, so without this a ball would be
        /// collected on the tick it was fired, having travelled nowhere.
        /// </remarks>
        public const int BasinArmTicks = 11;

        /// <summary>The most balls that can be in flight at once, both players combined.</summary>
        public const int MaxProjectilesInFlight = 64;

        // ── Pucks ───────────────────────────────────────────────────────────

        public static readonly Fix64 PuckMass = Fix64.One;

        public static readonly Fix64 PuckFriction = Fix64.FromFraction(35, 10);

        public static readonly Fix64 PuckAngularFriction = Fix64.FromFraction(54, 10);

        public static readonly Fix64 PuckMaxSpeed = Fix64.FromFraction(72, 10);

        public static readonly Fix64 PuckMaxAngularSpeed = Fix64.FromInt(34);

        public static readonly Fix64 PuckWallRestitution = Fix64.FromFraction(82, 100);

        /// <summary>Spin lost to a wall scrape, as a fraction retained.</summary>
        public static readonly Fix64 PuckWallSpinRetention = Fix64.FromFraction(82, 100);

        /// <summary>Restitution when a ball strikes a puck.</summary>
        public static readonly Fix64 PuckImpactRestitution = Fix64.FromFraction(72, 100);

        /// <summary>
        /// How much of a ball's impulse goes into moving a puck rather than
        /// spinning it, at a dead-centre hit and at a rim hit.
        /// </summary>
        /// <remarks>
        /// A centre hit shoves; a rim hit spins. Interpolating between these by
        /// how far out the contact landed is what makes a struck puck behave
        /// like an object rather than a ball. Feel constants — expect movement.
        /// </remarks>
        public static readonly Fix64 CentreHitLinearShare = Fix64.One;

        public static readonly Fix64 RimHitLinearShare = Fix64.FromFraction(18, 100);

        public static readonly Fix64 CentreHitAngularShare = Fix64.FromFraction(15, 100);

        public static readonly Fix64 RimHitAngularShare = Fix64.FromFraction(31, 10);

        /// <summary>Speed a ball keeps after glancing off a puck, and after a head-on stop.</summary>
        public static readonly Fix64 ProjectileGlanceRetention = Fix64.FromFraction(84, 100);

        public static readonly Fix64 ProjectileReboundRetention = Fix64.FromFraction(42, 100);

        // ── The dome ────────────────────────────────────────────────────────

        /// <summary>
        /// Outward acceleration from the board's centre.
        /// </summary>
        /// <remarks>
        /// The 1987 edition domes the playfield so that spent balls return to
        /// the players on their own; the same slope makes a resting puck drift
        /// off the crown. This is that slope. It is <em>not</em> the Overdrive
        /// escalation, which ramped this multiplier over the match and is cut
        /// from v1 by ADR-0001.
        /// </remarks>
        public static readonly Fix64 PuckDomeAcceleration = Fix64.FromFraction(8, 10);

        public static readonly Fix64 ProjectileDomeAcceleration = Fix64.Zero;

        // ── Tolerances ──────────────────────────────────────────────────────

        /// <summary>
        /// The distance below which two positions count as the same place.
        /// </summary>
        /// <remarks>
        /// Every geometric routine needs a floor to divide by, and picking one
        /// per site is how a simulation ends up with several slightly different
        /// definitions of "touching". One value, used everywhere.
        /// </remarks>
        public static readonly Fix64 ContactEpsilon = Fix64.FromFraction(1, 1000);

        public static readonly Fix64 ContactEpsilonSquared = ContactEpsilon * ContactEpsilon;

        /// <summary>How far a body is pushed clear of a wall it has penetrated.</summary>
        public static readonly Fix64 WallSeparation = Fix64.FromFraction(2, 1000);

        /// <summary>How far a ball is pushed clear of a puck it has struck.</summary>
        public static readonly Fix64 PuckSeparation = Fix64.FromFraction(25, 1000);

        /// <summary>
        /// A contact closer to the puck's centre than this fraction of the
        /// ball's radius imparts no spin at all.
        /// </summary>
        public static readonly Fix64 CentreHitDeadZone = Fix64.FromFraction(35, 100);
    }
}
