#nullable enable

using System;
using System.Collections.Generic;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Determinism
{
    /// <summary>
    /// The keystone. Replays a recorded input stream through the simulation and
    /// records what happened, so that two machines can be asked whether they
    /// played the same match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ADR-0002 calls this non-negotiable, and the reason is that determinism is
    /// not something a design can have — only something a build can be measured
    /// for. Lockstep sends intent, not outcomes: if the two phones compute even
    /// one bit differently, nothing corrects it and the match silently becomes
    /// two different matches. This is how we find out on the commit that caused
    /// it rather than in a playtest three weeks later.
    /// </para>
    /// <para>
    /// <b>What it proves:</b> given the same inputs, two runs reach byte-identical
    /// state at every tick.
    /// </para>
    /// <para>
    /// <b>What it cannot prove, and a green check must not be read as:</b>
    /// fairness. Two runs can agree perfectly about a board that treats its two
    /// halves differently — Ticket 2 shipped exactly that bug for an afternoon,
    /// and this harness would have been green throughout. Fairness is structural
    /// and is asserted separately by the symmetry tests. The two are
    /// complementary; neither substitutes for the other.
    /// </para>
    /// <para>
    /// <b>If this goes red, it is the most important signal in the project.</b>
    /// A divergence means the simulation is no longer a function of its inputs,
    /// and everything built on lockstep is unsound until it is found. The trace
    /// names the first tick that differs — start there. Do not weaken the
    /// assertion, do not re-record the expected digest to match the new
    /// behaviour, and do not carry on past it. If the cause cannot be found,
    /// that is a reason to stop and say so.
    /// </para>
    /// </remarks>
    public static class DeterminismHarness
    {
        /// <summary>
        /// Replays a recorded input stream and returns what the simulation did.
        /// </summary>
        public static DeterminismTrace Replay(IReadOnlyList<TickInput> tape)
        {
            return Replay(tape, null);
        }

        /// <summary>
        /// Replays a recording, optionally disturbing the state after each tick.
        /// </summary>
        /// <param name="perturbation">
        /// Invoked after each tick is advanced and before its hash is taken.
        /// </param>
        /// <remarks>
        /// <para>
        /// The hook exists so that this harness can be caught failing to catch.
        /// A comparison mechanism that always reports agreement looks exactly
        /// like one that works, and the only way to tell them apart is to hand
        /// it two runs that genuinely differ and require it to say so.
        /// </para>
        /// <para>
        /// It is deliberately not public. Nothing outside the tests has any
        /// business reaching into a replay, and an entry point that can quietly
        /// alter simulation state is not one to leave lying in the open.
        /// </para>
        /// </remarks>
        internal static DeterminismTrace Replay(
            IReadOnlyList<TickInput> tape,
            Action<MatchState, long>? perturbation)
        {
            if (tape == null)
            {
                throw new ArgumentNullException(nameof(tape));
            }

            if (tape.Count == 0)
            {
                throw new ArgumentException(
                    "An empty recording proves nothing; the harness would report agreement "
                    + "without having simulated anything.",
                    nameof(tape));
            }

            var simulation = MatchSimulation.CreateInitial();
            var hashes = new ulong[tape.Count];
            var digest = MatchStateHash.Seed;

            for (var tick = 0; tick < tape.Count; tick++)
            {
                simulation.Advance(tape[tick]);

                if (perturbation != null)
                {
                    perturbation(simulation.State, tick);
                }

                var hash = MatchStateHash.Compute(simulation.State);

                hashes[tick] = hash;
                digest = MatchStateHash.Fold(digest, hash);
            }

            return new DeterminismTrace(hashes, digest);
        }
    }
}
