#nullable enable

using Crossfire.Sim.Determinism;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Lockstep
{
    /// <summary>
    /// What happens when the opponent's phone falls off the wifi.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <em>gap</em> is not a <em>quit</em>, and the difference is the whole
    /// design. A player who leaves deliberately sends intent saying so, and the
    /// match ends on a tick both peers agree about. A device that drops sends
    /// nothing at all — there is no tick to agree about, because nothing
    /// happened. Anything the surviving peer invented to fill the silence would
    /// be a guess, and a guess is a desync that looks like smoothness.
    /// </para>
    /// <para>
    /// So the answer is to hold. Nothing advances, nothing is invented, and the
    /// player is told. That has the property that matters above all others: it
    /// cannot desync, because a simulation that does not advance cannot advance
    /// differently.
    /// </para>
    /// <para>
    /// None of this needs a socket. Silence is prolonged stalling, and stalling
    /// is already how a peer behaves when intent has not arrived — so the whole
    /// behaviour is exercised here with the in-process link, no phones and
    /// nobody to unplug one.
    /// </para>
    /// </remarks>
    [TestFixture]
    public sealed class OpponentSilenceTests
    {
        private const int Threshold = 30;

        /// <summary>
        /// A dropped opponent is noticed a threshold's worth of silence after
        /// the peer runs out of intent — not after the drop.
        /// </summary>
        /// <remarks>
        /// The gap between those two moments is real and correct. Intent is sent
        /// several ticks ahead, so when a connection dies the survivor is still
        /// holding perfectly good intent for the next few ticks and plays them
        /// out. Only once that runs dry is there anything to wait for.
        /// </remarks>
        [Test]
        public void ADroppedOpponentIsNoticedAfterTheThreshold()
        {
            var session = Playing(out var link);

            link.Sever();
            Assert.That(link.Severed, Is.True, "the link is genuinely cut");

            var tickWhenIntentRanOut = DrainUntilStalled(session);

            // Counted from the peer's own tally rather than from loop
            // iterations: the two peers run dry at different moments, so by the
            // time both have stalled this one may already have been waiting a
            // while.
            while (session.Bottom.ConsecutiveStalledSteps < Threshold)
            {
                Assert.That(session.Bottom.OpponentSilent, Is.False,
                    "a brief gap is not yet a disconnection");

                session.Step();
            }

            Assert.That(session.Bottom.OpponentSilent, Is.True, "but a long one is");
            Assert.That(session.Bottom.Tick, Is.EqualTo(tickWhenIntentRanOut),
                "and nothing advanced once the intent ran out");
        }

        /// <summary>
        /// Nothing is invented to fill the silence.
        /// </summary>
        /// <remarks>
        /// Checked against the canonical match rather than against the other
        /// peer. Two peers can legitimately stop at slightly different ticks —
        /// they held different amounts of intent when the link died — so
        /// comparing them to each other would either fail for a good reason or
        /// pass for a weak one. Comparing each to what a single simulation
        /// produces at that same tick asks the question that matters: is every
        /// tick either the real one or not played at all?
        /// </remarks>
        [Test]
        public void NothingIsInventedToFillTheSilence()
        {
            var session = Playing(out var link);

            link.Sever();
            DrainUntilStalled(session);

            var bottomAtRest = MatchStateHash.Compute(session.Bottom.Simulation.State);
            var topAtRest = MatchStateHash.Compute(session.Top.Simulation.State);

            for (var step = 0; step < Threshold * 4; step++)
            {
                session.Step();
            }

            Assert.That(session.Bottom.OpponentSilent, Is.True);
            Assert.That(session.Top.OpponentSilent, Is.True);

            Assert.That(
                MatchStateHash.Compute(session.Bottom.Simulation.State),
                Is.EqualTo(bottomAtRest),
                "waiting moved nothing");

            Assert.That(
                MatchStateHash.Compute(session.Top.Simulation.State),
                Is.EqualTo(topAtRest));

            // And what each peer did play is exactly the real match, tick for
            // tick — no invention anywhere, not even in the last few ticks it
            // played out of its buffer after the link died.
            var canonical = DeterminismHarness.Replay(Simulation.ScriptedMatch.Tape());

            Assert.That(bottomAtRest, Is.EqualTo(canonical.HashAt((int)session.Bottom.Tick - 1)),
                "the bottom peer's last played tick is the canonical one");
            Assert.That(topAtRest, Is.EqualTo(canonical.HashAt((int)session.Top.Tick - 1)),
                "and so is the top peer's");
        }

        /// <summary>
        /// The match is paused, not over. Ticket 6 does not reconnect, but it
        /// must not pretend the match ended either — that would be inventing an
        /// outcome nobody played for.
        /// </summary>
        [Test]
        public void ADroppedOpponentDoesNotEndTheMatch()
        {
            var session = Playing(out var link);

            link.Sever();

            for (var step = 0; step < Threshold * 2; step++)
            {
                session.Step();
            }

            Assert.That(session.Bottom.Phase, Is.EqualTo(MatchPhase.Playing),
                "still playing, just waiting");
            Assert.That(session.Bottom.Outcome, Is.EqualTo(MatchOutcome.InProgress));
        }

        /// <summary>
        /// Ordinary latency must never be mistaken for a dropped opponent, or a
        /// slow connection would report itself as a broken one.
        /// </summary>
        [Test]
        public void SlowIsNotTheSameAsGone()
        {
            var session = LockstepTestSessions.Create(
                LinkProfile.Steady(Threshold / 3), inputDelay: 1);

            SetThreshold(session);
            session.RunUntilTick(200L, stepBudget: 20000);

            Assert.That(session.Bottom.StalledSteps, Is.GreaterThan(0),
                "the link was slow enough to stall on");
            Assert.That(session.Bottom.OpponentSilent, Is.False,
                "but never long enough in a row to look like a disconnection");
        }

        /// <summary>
        /// A gap that closes leaves no trace. This is the case Ticket 6 gets for
        /// free from holding rather than guessing — although the transport does
        /// not yet reconnect, so nothing depends on it yet.
        /// </summary>
        [Test]
        public void TheCountResetsWhenIntentArrivesAgain()
        {
            var session = Playing(out _);

            for (var step = 0; step < 40; step++)
            {
                session.Step();
            }

            Assert.That(session.Bottom.ConsecutiveStalledSteps, Is.LessThan(Threshold));
            Assert.That(session.Bottom.OpponentSilent, Is.False);
        }

        /// <summary>
        /// A finished match is quiet for the best of reasons, and must not be
        /// reported as a lost opponent.
        /// </summary>
        [Test]
        public void AFinishedMatchIsNotALostOpponent()
        {
            var session = LockstepTestSessions.Create(
                LinkProfile.Steady(1), inputDelay: 3, quitBy: PlayerSlot.Top, quitTick: 60L);

            SetThreshold(session);

            for (var step = 0; step < 4000; step++)
            {
                session.Step();

                if (session.Bottom.Phase == MatchPhase.Abandoned
                    && session.Top.Phase == MatchPhase.Abandoned)
                {
                    break;
                }
            }

            Assert.That(session.Bottom.Phase, Is.EqualTo(MatchPhase.Abandoned));

            for (var step = 0; step < Threshold * 3; step++)
            {
                session.Step();
            }

            Assert.That(session.Bottom.OpponentSilent, Is.False,
                "the match is over, not broken");
        }

        /// <summary>A session mid-match, with a short threshold so tests stay quick.</summary>
        private static LockstepSession Playing(out SimulatedLink link)
        {
            var session = LockstepTestSessions.Create(LinkProfile.Steady(1), inputDelay: 3);

            SetThreshold(session);
            session.RunUntilTick(100L, stepBudget: 4000);

            Assert.That(session.Bottom.Phase, Is.EqualTo(MatchPhase.Playing));

            link = session.Link!;
            return session;
        }

        /// <summary>
        /// Steps until both peers have played out the intent they were already
        /// holding when the link died, and returns the tick they came to rest on.
        /// </summary>
        private static long DrainUntilStalled(LockstepSession session)
        {
            for (var step = 0; step < 200; step++)
            {
                session.Step();

                if (session.Bottom.ConsecutiveStalledSteps >= 1
                    && session.Top.ConsecutiveStalledSteps >= 1)
                {
                    return session.Bottom.Tick;
                }
            }

            Assert.Fail("the peers never ran out of intent after the link was cut");
            return -1L;
        }

        private static void SetThreshold(LockstepSession session)
        {
            session.Bottom.SilenceThresholdSteps = Threshold;
            session.Top.SilenceThresholdSteps = Threshold;
        }
    }
}
