#nullable enable

using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>
    /// Folds an entire match state into one number, so two peers can be
    /// compared by exchanging eight bytes instead of a board.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the seam Ticket 3's desync harness is built on. Hashing every
    /// tick and comparing turns "the two phones disagree" from something noticed
    /// eventually, as a puck drifting apart on two screens, into something
    /// caught on the exact tick it began — which is the difference between a
    /// bug that can be bisected and one that cannot.
    /// </para>
    /// <para>
    /// Everything is mixed byte by byte through shifts, so the result does not
    /// depend on how a machine orders bytes in memory. Only live projectile
    /// slots are read: the spare capacity is cleared on release, but hashing
    /// what is not in play would make the number depend on the array's size.
    /// </para>
    /// </remarks>
    public static class MatchStateHash
    {
        private const ulong OffsetBasis = 14695981039346656037UL;

        private const ulong Prime = 1099511628211UL;

        public static ulong Compute(MatchState state)
        {
            var hash = Mix(OffsetBasis, state.Tick);

            hash = Mix(hash, (long)state.Outcome);

            for (var index = 0; index < state.Players.Length; index++)
            {
                var player = state.Players[index];

                hash = Mix(hash, player.AimRadians.RawValue);
                hash = Mix(hash, player.Magazine);
                hash = Mix(hash, player.Reserve);
                hash = Mix(hash, player.Score);
                hash = Mix(hash, player.FireCooldownTicks);
            }

            for (var index = 0; index < state.Pucks.Length; index++)
            {
                var puck = state.Pucks[index];

                hash = Mix(hash, (long)puck.Shape);
                hash = Mix(hash, puck.Position);
                hash = Mix(hash, puck.Velocity);
                hash = Mix(hash, puck.Angle.RawValue);
                hash = Mix(hash, puck.AngularVelocity.RawValue);
                hash = Mix(hash, puck.InPlay ? 1L : 0L);
                hash = Mix(hash, (long)puck.ScoredFor);

                // The cached shape properties are hashed too: if two peers ever
                // derived a different moment of inertia at spawn, every later
                // spin would diverge and the cause would be a tick nobody was
                // looking at.
                hash = Mix(hash, puck.BoundingRadius.RawValue);
                hash = Mix(hash, puck.Mass.RawValue);
                hash = Mix(hash, puck.MomentOfInertia.RawValue);
            }

            hash = Mix(hash, state.ProjectileCount);

            for (var index = 0; index < state.ProjectileCount; index++)
            {
                var projectile = state.Projectiles[index];

                hash = Mix(hash, projectile.Position);
                hash = Mix(hash, projectile.Velocity);
                hash = Mix(hash, (long)projectile.FiredBy);
                hash = Mix(hash, projectile.AgeTicks);
                hash = Mix(hash, projectile.Bounces);
            }

            return hash;
        }

        /// <summary>
        /// The starting value for folding a run of hashes together.
        /// </summary>
        /// <remarks>
        /// Exposed so that a replay comparing a whole match — every tick, not
        /// just where it ended — folds with the same mixing this hashes state
        /// with, rather than a second implementation that could drift from it.
        /// </remarks>
        public static ulong Seed
        {
            get { return OffsetBasis; }
        }

        /// <summary>Folds one more value into a running hash.</summary>
        public static ulong Fold(ulong hash, ulong value)
        {
            unchecked
            {
                for (var shift = 0; shift < 64; shift += 8)
                {
                    hash ^= (value >> shift) & 0xFFUL;
                    hash *= Prime;
                }
            }

            return hash;
        }

        private static ulong Mix(ulong hash, Fix64Vector2 value)
        {
            return Mix(Mix(hash, value.X.RawValue), value.Y.RawValue);
        }

        private static ulong Mix(ulong hash, long value)
        {
            return Fold(hash, unchecked((ulong)value));
        }
    }
}
