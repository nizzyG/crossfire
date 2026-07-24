#nullable enable

using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.FixedPoint;

namespace Crossfire.Sim.Tests.Simulation
{
    /// <summary>
    /// A fixed recording of a match: the same inputs, in the same order, every
    /// time it is played.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the recorded input stream Ticket 2 is measured against, and the
    /// shape Ticket 3's harness will replay on a device. Two players sweeping
    /// their cannons, firing constantly and reloading whenever they can — busy
    /// enough that balls collide with balls, pucks with balls, pucks with pucks
    /// and everything with the walls, and long enough that goals land and
    /// rounds reset.
    /// </para>
    /// <para>
    /// The inputs are pseudo-random, but the simulation is not: the sequence
    /// comes from a seeded generator that produces the same numbers on any
    /// machine, so the whole match is a pure function of the seed.
    /// </para>
    /// </remarks>
    internal static class ScriptedMatch
    {
        /// <summary>Fifty seconds at the simulation's tick rate.</summary>
        internal const int Ticks = 3000;

        /// <summary>
        /// What the match hashes to on every platform.
        /// </summary>
        /// <remarks>
        /// The x86 and ARM continuous-integration legs both compute this. Two
        /// green legs would not prove they agree; matching a number written down
        /// in advance does.
        /// </remarks>
        internal const ulong ExpectedHash = 0x78E73C3CE2423473UL;

        private const ulong Seed = 0x6A09E667F3BCC908UL;

        /// <summary>Plays the recording and returns the state hash after each tick.</summary>
        internal static ulong[] PlayTickHashes()
        {
            var simulation = MatchSimulation.CreateInitial();
            var sampler = new DeterministicSampler(Seed);
            var hashes = new ulong[Ticks];

            for (var tick = 0; tick < Ticks; tick++)
            {
                simulation.Advance(NextInput(sampler, tick));
                hashes[tick] = MatchStateHash.Compute(simulation.State);
            }

            return hashes;
        }

        /// <summary>Plays the recording and returns the final state.</summary>
        internal static MatchState PlayToEnd()
        {
            var simulation = MatchSimulation.CreateInitial();
            var sampler = new DeterministicSampler(Seed);

            for (var tick = 0; tick < Ticks; tick++)
            {
                simulation.Advance(NextInput(sampler, tick));
            }

            return simulation.State;
        }

        /// <summary>
        /// Every tick's hash folded into one number — the whole history, not
        /// just where it ended up.
        /// </summary>
        /// <remarks>
        /// Comparing final states would miss a divergence that opened up and
        /// closed again, which is exactly the kind a fixed-point rounding
        /// difference produces.
        /// </remarks>
        internal static ulong FoldedHash()
        {
            var hash = MatchStateHash.Seed;

            foreach (var tickHash in PlayTickHashes())
            {
                hash = MatchStateHash.Fold(hash, tickHash);
            }

            return hash;
        }

        private static TickInput NextInput(DeterministicSampler sampler, int tick)
        {
            return new TickInput(
                NextPlayerInput(sampler, tick),
                NextPlayerInput(sampler, tick + 1));
        }

        private static PlayerInput NextPlayerInput(DeterministicSampler sampler, int tick)
        {
            // Aim wanders across most of the cannon's swing.
            var aim = Fix64.FromRaw(sampler.NextSigned(16));

            // Hold the trigger most of the time, and scoop up whatever has come
            // back every so often — the two things that compete for one hand.
            var fire = (sampler.NextUInt64() & 3UL) != 0UL;
            var reload = (tick % 23) == 0 ? 2 : 0;

            return new PlayerInput(aim, fire, reload);
        }
    }
}
