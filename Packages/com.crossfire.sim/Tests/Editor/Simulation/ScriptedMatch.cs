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
    /// This is the tape the desync harness replays — the recorded input stream
    /// the keystone is measured against. Two players sweeping their cannons,
    /// firing constantly and reloading whenever they can: busy enough that balls
    /// collide with balls, pucks with balls, pucks with pucks and everything with
    /// the walls, and long enough that goals land and rounds reset.
    /// </para>
    /// <para>
    /// The inputs are pseudo-random, but the match is not: the sequence comes
    /// from a seeded generator that produces the same numbers on any machine, so
    /// the whole recording is a pure function of the seed. When Ticket 5 can
    /// capture a real match, a recording of one belongs here beside this — a
    /// synthetic tape exercises the physics thoroughly but has never had a human
    /// deciding what to do next.
    /// </para>
    /// </remarks>
    internal static class ScriptedMatch
    {
        /// <summary>Fifty seconds at the simulation's tick rate.</summary>
        internal const int Ticks = 3000;

        /// <summary>
        /// What replaying this recording must fold to, on every platform.
        /// </summary>
        /// <remarks>
        /// The x86 and ARM continuous-integration legs both compute this. Two
        /// green legs would not prove they agree; matching a number written down
        /// in advance does — and it also catches both legs drifting together,
        /// which comparing them against each other would not.
        /// </remarks>
        /// <remarks>
        /// Re-derived deliberately in Ticket 5, when a decided match became
        /// frozen rather than merely quiet. This recording is decided at tick
        /// 2899 — the top player takes it 3-1 — and every tick after that is now
        /// the final state repeated, where it used to be a still board with a
        /// climbing tick counter. Changing on purpose is the supported path; the
        /// unsupported one is changing this number to make a red test go green.
        /// </remarks>
        internal const ulong ExpectedDigest = 0x3EF5FB95CE01A562UL;

        private const ulong Seed = 0x6A09E667F3BCC908UL;

        /// <summary>The recording, as the stream of inputs it is.</summary>
        internal static TickInput[] Tape()
        {
            var sampler = new DeterministicSampler(Seed);
            var tape = new TickInput[Ticks];

            for (var tick = 0; tick < Ticks; tick++)
            {
                tape[tick] = NextInput(sampler, tick);
            }

            return tape;
        }

        /// <summary>Plays the recording and returns the state it ended in.</summary>
        internal static MatchState PlayToEnd()
        {
            var simulation = MatchSimulation.CreateInitial();
            var tape = Tape();

            for (var tick = 0; tick < tape.Length; tick++)
            {
                simulation.Advance(tape[tick]);
            }

            return simulation.State;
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
