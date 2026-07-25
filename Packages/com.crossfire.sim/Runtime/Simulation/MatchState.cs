#nullable enable

using System;
using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>How a match stands.</summary>
    /// <remarks>
    /// An abandonment records who left, and deliberately does not name a winner.
    /// The tabletop has no forfeit rule, and v1 has no rating for a forfeit to
    /// feed (ADR-0001's scope). Stating the fact is the complete answer;
    /// deciding what it means for a scoreline would be inventing a rule the game
    /// does not have.
    /// </remarks>
    public enum MatchOutcome
    {
        InProgress = 0,
        BottomWins = 1,
        TopWins = 2,
        AbandonedByBottom = 3,
        AbandonedByTop = 4,
    }

    /// <summary>
    /// A puck: position, motion, spin, and the cached properties of its shape.
    /// </summary>
    /// <remarks>
    /// A mutable struct held in an array, written through in place. That is
    /// unusual C# and deliberate here — the simulation advances state rather
    /// than producing new state, an array of values clones with one call for
    /// snapshots and rollback, and value semantics mean no two parts of the
    /// simulation can end up sharing a puck by accident.
    /// </remarks>
    public struct PuckState
    {
        public PuckShape Shape;

        public Fix64Vector2 Position;

        public Fix64Vector2 Velocity;

        public Fix64 Angle;

        public Fix64 AngularVelocity;

        /// <summary>False once it has been driven into a goal.</summary>
        public bool InPlay;

        /// <summary>Who scored it, once it is out of play.</summary>
        public PlayerSlot ScoredFor;

        /// <summary>
        /// The outline in the puck's own frame. Shared and never written to, so
        /// cloning a state may share the reference.
        /// </summary>
        public Fix64Vector2[] Outline;

        /// <summary>Reach of the furthest vertex — the broad-phase radius.</summary>
        public Fix64 BoundingRadius;

        public Fix64 Mass;

        /// <summary>
        /// Resistance to spin, computed once at spawn.
        /// </summary>
        /// <remarks>
        /// The translation notes call this out specifically: the prototype
        /// recomputed it inside every collision, and it depends on nothing that
        /// changes.
        /// </remarks>
        public Fix64 MomentOfInertia;

        public static PuckState Spawn(PuckShape shape)
        {
            var outline = PuckShapes.Outline(shape);

            return new PuckState
            {
                Shape = shape,
                Position = PuckShapes.SpawnPosition(shape),
                Velocity = Fix64Vector2.Zero,
                Angle = PuckShapes.SpawnAngle(shape),
                AngularVelocity = Fix64.Zero,
                InPlay = true,
                ScoredFor = PlayerSlot.Bottom,
                Outline = outline,
                BoundingRadius = Fix64Polygon.BoundingRadius(outline),
                Mass = SimulationSettings.PuckMass,
                MomentOfInertia = Fix64Polygon.MomentOfInertia(
                    outline,
                    SimulationSettings.PuckMass,
                    SimulationSettings.ContactEpsilon),
            };
        }
    }

    /// <summary>A steel ball in flight.</summary>
    public struct ProjectileState
    {
        public Fix64Vector2 Position;

        public Fix64Vector2 Velocity;

        /// <summary>Who fired it. Decides nothing about physics, only bookkeeping.</summary>
        public PlayerSlot FiredBy;

        /// <summary>Ticks since it left the cannon.</summary>
        public int AgeTicks;

        /// <summary>Walls and pucks struck so far.</summary>
        public int Bounces;
    }

    /// <summary>A player's cannon, ammunition and score.</summary>
    public struct PlayerState
    {
        /// <summary>
        /// Where the cannon points, already clamped to its swing.
        /// </summary>
        /// <remarks>
        /// This is state rather than a per-tick input because the cannon holds
        /// its angle between shots; the input says where the player wants it,
        /// and the simulation decides where it can be.
        /// </remarks>
        public Fix64 AimRadians;

        /// <summary>Balls in the chamber, ready to fire.</summary>
        public int Magazine;

        /// <summary>
        /// Balls returned by the board and waiting to be scooped back in.
        /// </summary>
        /// <remarks>
        /// The canonical bottleneck. The board brings spent balls back to your
        /// side, but they do not feed themselves into the chamber — that is the
        /// free hand's job, and doing it costs you your aim.
        /// </remarks>
        public int Reserve;

        public int Score;

        /// <summary>Ticks remaining before the cannon can fire again.</summary>
        public int FireCooldownTicks;

        public static PlayerState Spawn()
        {
            return new PlayerState
            {
                AimRadians = Fix64.Zero,
                Magazine = SimulationSettings.StartingBalls,
                Reserve = 0,
                Score = 0,
                FireCooldownTicks = 0,
            };
        }
    }

    /// <summary>
    /// Everything the simulation knows. Two peers agreeing means agreeing about
    /// this, field for field.
    /// </summary>
    public sealed class MatchState
    {
        public const int PuckCount = 2;

        public const int PlayerCount = 2;

        private MatchState()
        {
            Pucks = new PuckState[PuckCount];
            Players = new PlayerState[PlayerCount];
            Projectiles = new ProjectileState[SimulationSettings.MaxProjectilesInFlight];
        }

        /// <summary>Ticks advanced since the match began.</summary>
        public long Tick { get; private set; }

        public PuckState[] Pucks { get; private set; }

        public PlayerState[] Players { get; private set; }

        /// <summary>
        /// The balls in flight, in the first <see cref="ProjectileCount"/> slots.
        /// </summary>
        /// <remarks>
        /// A fixed array with a live count rather than a growable list: no
        /// allocation during a match, and — the part that matters — removal is a
        /// swap with the last live slot, which is order-dependent and therefore
        /// something both peers must do identically. They do, because they run
        /// the same code over the same sequence.
        /// </remarks>
        public ProjectileState[] Projectiles { get; private set; }

        public int ProjectileCount { get; private set; }

        public MatchOutcome Outcome { get; private set; }

        /// <summary>The opening position: pucks placed, cannons loaded, nothing in flight.</summary>
        public static MatchState CreateInitial()
        {
            var state = new MatchState();

            state.Pucks[0] = PuckState.Spawn(PuckShape.Triangle);
            state.Pucks[1] = PuckState.Spawn(PuckShape.Star);

            for (var slot = 0; slot < PlayerCount; slot++)
            {
                state.Players[slot] = PlayerState.Spawn();
            }

            return state;
        }

        /// <summary>
        /// An independent copy. Shares the puck outlines, which are constant.
        /// </summary>
        public MatchState Clone()
        {
            return new MatchState
            {
                Tick = Tick,
                Pucks = (PuckState[])Pucks.Clone(),
                Players = (PlayerState[])Players.Clone(),
                Projectiles = (ProjectileState[])Projectiles.Clone(),
                ProjectileCount = ProjectileCount,
                Outcome = Outcome,
            };
        }

        public ref PlayerState Player(PlayerSlot slot)
        {
            return ref Players[(int)slot];
        }

        public ref ProjectileState Projectile(int index)
        {
            if (index < 0 || index >= ProjectileCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(index),
                    index,
                    "Only the first ProjectileCount slots hold live projectiles.");
            }

            return ref Projectiles[index];
        }

        internal void AdvanceTick()
        {
            Tick = checked(Tick + 1L);
        }

        internal void SetOutcome(MatchOutcome outcome)
        {
            Outcome = outcome;
        }

        /// <summary>
        /// Adds a ball to the flight list, or reports that there is no room.
        /// </summary>
        internal bool TryAddProjectile(ProjectileState projectile)
        {
            if (ProjectileCount >= Projectiles.Length)
            {
                return false;
            }

            Projectiles[ProjectileCount] = projectile;
            ProjectileCount++;
            return true;
        }

        /// <summary>
        /// Removes a ball by swapping the last live one into its place.
        /// </summary>
        /// <remarks>
        /// Callers must iterate backwards when removing during a sweep, or the
        /// ball swapped down into the freed slot goes unvisited.
        /// </remarks>
        internal void RemoveProjectileAt(int index)
        {
            if (index < 0 || index >= ProjectileCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(index),
                    index,
                    "Only live projectile slots can be released.");
            }

            ProjectileCount--;
            Projectiles[index] = Projectiles[ProjectileCount];
            Projectiles[ProjectileCount] = default;
        }
    }
}
