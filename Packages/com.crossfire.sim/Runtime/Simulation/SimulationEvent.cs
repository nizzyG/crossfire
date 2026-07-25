#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>What happened.</summary>
    public enum SimulationEventKind
    {
        WallImpact = 0,
        ProjectilePairImpact = 1,
        PuckImpact = 2,
        PuckWallImpact = 3,
        PuckPairImpact = 4,
        BallCollected = 5,
        Goal = 6,
        MatchComplete = 7,
        MatchAbandoned = 8,
    }

    /// <summary>
    /// Something the simulation did on a tick, for presentation to react to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// These are derived from state, not part of it, but they are still
    /// simulation output rather than presentation guesswork: both peers produce
    /// the same events on the same tick, which is what spec story 14 asks for
    /// when it says both screens register a goal at the same moment.
    /// </para>
    /// <para>
    /// Hit-stop and camera shake are deliberately <em>not</em> here. The
    /// translation notes place them on the presentation side, and they belong
    /// there: a freeze frame that skipped simulation steps would make feel a
    /// thing both peers had to agree about. Presentation reads these events and
    /// stops its own clock however it likes.
    /// </para>
    /// </remarks>
    public readonly struct SimulationEvent
    {
        public SimulationEvent(
            SimulationEventKind kind,
            Fix64Vector2 position,
            Fix64 speed,
            PlayerSlot slot,
            PuckShape shape)
        {
            Kind = kind;
            Position = position;
            Speed = speed;
            Slot = slot;
            Shape = shape;
        }

        public SimulationEventKind Kind { get; }

        /// <summary>Where it happened, in board space.</summary>
        public Fix64Vector2 Position { get; }

        /// <summary>How hard, for impacts. Zero for everything else.</summary>
        public Fix64 Speed { get; }

        /// <summary>The player it concerns: who scored, whose tray, who fired.</summary>
        public PlayerSlot Slot { get; }

        /// <summary>The puck it concerns, where one is involved.</summary>
        public PuckShape Shape { get; }

        internal static SimulationEvent Impact(
            SimulationEventKind kind,
            Fix64Vector2 position,
            Fix64 speed)
        {
            return new SimulationEvent(kind, position, speed, PlayerSlot.Bottom, PuckShape.Triangle);
        }

        internal static SimulationEvent PuckImpact(
            SimulationEventKind kind,
            Fix64Vector2 position,
            Fix64 speed,
            PuckShape shape)
        {
            return new SimulationEvent(kind, position, speed, PlayerSlot.Bottom, shape);
        }

        internal static SimulationEvent ForPlayer(
            SimulationEventKind kind,
            Fix64Vector2 position,
            PlayerSlot slot)
        {
            return new SimulationEvent(kind, position, Fix64.Zero, slot, PuckShape.Triangle);
        }

        internal static SimulationEvent Goal(Fix64Vector2 position, PlayerSlot scorer, PuckShape shape)
        {
            return new SimulationEvent(SimulationEventKind.Goal, position, Fix64.Zero, scorer, shape);
        }
    }
}
