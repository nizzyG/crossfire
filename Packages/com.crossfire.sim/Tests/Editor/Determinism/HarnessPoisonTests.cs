#nullable enable

using System;
using Crossfire.Sim.Determinism;
using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Determinism
{
    /// <summary>
    /// The harness, handed two runs that genuinely differ, and required to say
    /// so.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A comparison mechanism that always reports agreement is indistinguishable
    /// from one that works, and the keystone reporting green is the single most
    /// load-bearing signal in the project. These are the tests that make the
    /// green mean something.
    /// </para>
    /// <para>
    /// <b>The poisons are deliberately not floats.</b> A float in the simulation
    /// would be stopped by the float guard long before this harness saw it, so
    /// poisoning with one would exercise the wrong layer while looking like it
    /// exercised the right one. What is left after the guard closes that door
    /// is the set of ways an integer-deterministic C# simulation can still
    /// disagree with itself: visiting a collection in a different order, and
    /// calling something whose answer depends on when or where it is called.
    /// Those are what these reproduce.
    /// </para>
    /// </remarks>
    [TestFixture]
    public sealed class HarnessPoisonTests
    {
        /// <summary>
        /// Late enough that the board is busy and several balls are in flight.
        /// </summary>
        private const int PoisonTick = 400;

        /// <summary>
        /// The likeliest real desync in a simulation like this one: two peers
        /// sweeping the same collection in different orders.
        /// </summary>
        /// <remarks>
        /// Modelled by exchanging two balls' slots. Ball-versus-ball resolution
        /// is symmetric for a single pair, but with three or more the outcome
        /// depends on the order the pairs are visited, because each resolution
        /// moves the bodies the next one measures. Swapping slots is therefore
        /// not a cosmetic reshuffle — it is precisely the state a differently
        /// ordered sweep would leave behind, and the divergence propagates from
        /// there.
        /// </remarks>
        [Test]
        public void TheHarnessCatchesIterationOrderDivergence()
        {
            var tape = ScriptedMatch.Tape();
            var clean = DeterminismHarness.Replay(tape);

            var swapped = false;

            var poisoned = DeterminismHarness.Replay(tape, (state, tick) =>
            {
                if (tick != PoisonTick || state.ProjectileCount < 2)
                {
                    return;
                }

                var first = state.Projectiles[0];
                state.Projectiles[0] = state.Projectiles[1];
                state.Projectiles[1] = first;
                swapped = true;
            });

            Assert.That(swapped, Is.True,
                "the poison never fired — there were fewer than two balls in flight at tick "
                + PoisonTick + ", so this test proved nothing about the harness");

            var comparison = TraceComparison.Compare(clean, poisoned);

            Assert.That(comparison.Agree, Is.False, "the harness missed a reordered sweep");
            Assert.That(comparison.FirstDivergentTick, Is.EqualTo(PoisonTick),
                "and it must say which tick, not merely that something is wrong");

            // A desync propagates. If it had healed by the end, the two runs
            // would still have played different matches in between.
            Assert.That(
                poisoned.HashAt(poisoned.TickCount - 1),
                Is.Not.EqualTo(clean.HashAt(clean.TickCount - 1)),
                "and the divergence carries to the end of the match");
        }

        /// <summary>
        /// The other class the float guard is blind to: something in the
        /// simulation path whose answer depends on when it is called.
        /// </summary>
        /// <remarks>
        /// <c>Guid.NewGuid</c> stands in for the family — <c>DateTime.Now</c>,
        /// <c>Environment.TickCount</c>, an unseeded <c>Random</c>. Sixty-four
        /// bits of it are folded into a puck's angle, so two runs agreeing would
        /// take a one-in-eighteen-quintillion collision; and because an angle is
        /// only ever added to, never reset, the difference is permanent from the
        /// tick it lands.
        /// </remarks>
        [Test]
        public void TheHarnessCatchesANonDeterministicLibraryCall()
        {
            var tape = ScriptedMatch.Tape();

            // Both runs call it, exactly as two peers running the same faulty
            // build would. Neither is the "correct" one; they simply disagree.
            void AskTheClock(MatchState state, long tick)
            {
                if (tick == PoisonTick)
                {
                    state.Pucks[0].Angle = Fix64.FromRaw(SomethingThatDiffersEveryCall());
                }
            }

            var comparison = TraceComparison.Compare(
                DeterminismHarness.Replay(tape, AskTheClock),
                DeterminismHarness.Replay(tape, AskTheClock));

            Assert.That(comparison.Agree, Is.False,
                "the harness missed a non-deterministic call in the simulation path");
            Assert.That(comparison.FirstDivergentTick, Is.EqualTo(PoisonTick));
            Assert.That(comparison.ExpectedHash, Is.Not.EqualTo(comparison.ActualHash),
                "and it reports both hashes, so the two can be told apart in a log");
        }

        [Test]
        public void ADivergenceOnTheVeryFirstTickIsLocated()
        {
            var tape = ScriptedMatch.Tape();

            var comparison = TraceComparison.Compare(
                DeterminismHarness.Replay(tape),
                DeterminismHarness.Replay(tape, (state, tick) =>
                {
                    if (tick == 0)
                    {
                        state.Players[0].Score++;
                    }
                }));

            Assert.That(comparison.Agree, Is.False);
            Assert.That(comparison.FirstDivergentTick, Is.EqualTo(0));
        }

        /// <summary>
        /// The tick most easily lost to an off-by-one in the comparison loop.
        /// </summary>
        [Test]
        public void ADivergenceOnTheVeryLastTickIsLocated()
        {
            var tape = ScriptedMatch.Tape();
            var lastTick = tape.Length - 1;

            var comparison = TraceComparison.Compare(
                DeterminismHarness.Replay(tape),
                DeterminismHarness.Replay(tape, (state, tick) =>
                {
                    if (tick == lastTick)
                    {
                        state.Players[1].Reserve++;
                    }
                }));

            Assert.That(comparison.Agree, Is.False, "a divergence on the final tick still counts");
            Assert.That(comparison.FirstDivergentTick, Is.EqualTo(lastTick));
        }

        /// <summary>
        /// Two runs that agree as far as they both got, but did not both get as
        /// far, have not played the same match.
        /// </summary>
        [Test]
        public void ARunThatStoppedEarlyIsNotAgreement()
        {
            var tape = ScriptedMatch.Tape();
            var truncated = new TickInput[tape.Length / 2];
            Array.Copy(tape, truncated, truncated.Length);

            var comparison = TraceComparison.Compare(
                DeterminismHarness.Replay(tape),
                DeterminismHarness.Replay(truncated));

            Assert.That(comparison.Agree, Is.False, comparison.Summary);
            Assert.That(comparison.Summary, Does.Contain("stopped early"));
        }

        [Test]
        public void TheVerdictReadsWellEnoughToActOn()
        {
            var tape = ScriptedMatch.Tape();

            var comparison = TraceComparison.Compare(
                DeterminismHarness.Replay(tape),
                DeterminismHarness.Replay(tape, (state, tick) =>
                {
                    if (tick == PoisonTick)
                    {
                        state.Players[0].Magazine++;
                    }
                }));

            // Whoever reads this in a failing build should learn the tick
            // without opening the source.
            Assert.That(comparison.Summary, Does.Contain(PoisonTick.ToString()));
            Assert.That(comparison.Summary, Does.Contain("diverged"));
        }

        /// <summary>
        /// Sixty-four bits that will not repeat, from a genuine library call of
        /// the kind that must never appear in the simulation.
        /// </summary>
        private static long SomethingThatDiffersEveryCall()
        {
            var bytes = Guid.NewGuid().ToByteArray();
            var value = BitConverter.ToInt64(bytes, 0);

            // Keep it positive and clear of the one raw value Fix64 reserves.
            return value & 0x0000FFFFFFFFFFFFL;
        }
    }
}
