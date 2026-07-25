#nullable enable

using System;
using System.Collections.Generic;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Lockstep
{
    /// <summary>
    /// A match from the opening exchange to somebody winning or leaving, and the
    /// requirement that both peers agree about <em>when</em> each of those
    /// happened.
    /// </summary>
    /// <remarks>
    /// Agreeing on the outcome is not the hard part — both peers run the same
    /// simulation, so of course they reach the same result. The property worth
    /// testing is that they reach it on the same <em>tick</em>. A lifecycle
    /// driven by arrival of packets rather than by simulation state would give
    /// two phones the same winner at different moments, and that difference is
    /// exactly what a player sees as the other screen celebrating first.
    /// </remarks>
    [TestFixture]
    public sealed class MatchLifecycleTests
    {
        /// <summary>Comfortably longer than the recording needs to be decided.</summary>
        private const int StepBudget = 40000;

        private const ulong LifecycleSeed = 0x2545F4914F6CDD1DUL;

        /// <summary>
        /// Spec stories 2 and 3, end to end: connect, play, and finish with the
        /// same winner on the same tick.
        /// </summary>
        [Test]
        public void AFullMatchIsPlayedOutAndDecidedIdenticallyOnBothPeers()
        {
            var session = LockstepTestSessions.Create(new LinkProfile(1, 9), inputDelay: 4, seed: LifecycleSeed);

            RunToDecision(session);

            Assert.That(session.Bottom.Phase, Is.EqualTo(MatchPhase.Complete));
            Assert.That(session.Top.Phase, Is.EqualTo(MatchPhase.Complete));

            Assert.That(session.Top.Outcome, Is.EqualTo(session.Bottom.Outcome), "same result");
            Assert.That(session.Bottom.Tick, Is.EqualTo(session.Top.Tick), "on the same tick");

            Assert.That(
                MatchStateHash.Compute(session.Top.Simulation.State),
                Is.EqualTo(MatchStateHash.Compute(session.Bottom.Simulation.State)),
                "holding identical state");

            // The recording is decided rather than merely running out of tape.
            var winner = session.Bottom.Outcome == MatchOutcome.BottomWins
                ? PlayerSlot.Bottom
                : PlayerSlot.Top;

            Assert.That(
                session.Bottom.Simulation.State.Player(winner).Score,
                Is.EqualTo(SimulationSettings.GoalsToWin));
        }

        /// <summary>
        /// The transition is what has to line up, not just the destination.
        /// </summary>
        [Test]
        public void EveryPhaseChangeHappensOnTheSameTickForBothPeers()
        {
            var session = LockstepTestSessions.Create(new LinkProfile(0, 11), inputDelay: 5);

            var bottom = new List<PhaseChange> { Current(session.Bottom) };
            var top = new List<PhaseChange> { Current(session.Top) };

            for (var step = 0; step < StepBudget; step++)
            {
                session.Step();

                Record(bottom, session.Bottom);
                Record(top, session.Top);

                if (LockstepTestSessions.Decided(session.Bottom) && session.Top.Phase == session.Bottom.Phase)
                {
                    break;
                }
            }

            Assert.That(LockstepTestSessions.Decided(session.Bottom), Is.True, "the match reached a decision");

            Assert.That(bottom.Count, Is.GreaterThan(1), "the match actually moved through phases");
            Assert.That(top.Count, Is.EqualTo(bottom.Count), "both peers saw the same number of changes");

            for (var index = 0; index < bottom.Count; index++)
            {
                Assert.That(top[index].Phase, Is.EqualTo(bottom[index].Phase),
                    "change " + index + " was to the same phase");

                // The opening handshake is the one transition that is not a
                // simulation event: it happens when a packet lands, which is a
                // wall-clock moment and differs by design. Everything after it
                // is a function of state at a tick and must line up exactly.
                if (bottom[index].Phase == MatchPhase.Playing)
                {
                    continue;
                }

                Assert.That(top[index].Tick, Is.EqualTo(bottom[index].Tick),
                    "change " + index + " to " + bottom[index].Phase + " was on the same tick");
            }
        }

        /// <summary>
        /// Spec story 3 says the match ends the instant the third goal lands —
        /// not on the next tick, and not when a message about it arrives.
        /// </summary>
        [Test]
        public void TheMatchEndsOnExactlyTheTickTheThirdGoalLands()
        {
            var session = LockstepTestSessions.Create(LinkProfile.Steady(3), inputDelay: 3);

            var scoreBefore = -1;
            var endedAtTick = -1L;

            while (session.Bottom.Phase != MatchPhase.Complete)
            {
                var beforeStep = HighestScore(session.Bottom);

                session.Step();

                if (session.Bottom.Phase == MatchPhase.Complete && endedAtTick < 0L)
                {
                    endedAtTick = session.Bottom.Tick;
                    scoreBefore = beforeStep;
                }

                Assert.That(session.Steps, Is.LessThan(StepBudget), "the match reached a decision");
            }

            var winner = session.Bottom.Outcome == MatchOutcome.BottomWins
                ? PlayerSlot.Bottom
                : PlayerSlot.Top;

            Assert.That(
                session.Bottom.Simulation.State.Player(winner).Score,
                Is.EqualTo(SimulationSettings.GoalsToWin),
                "the winner has exactly three");

            Assert.That(scoreBefore, Is.LessThan(SimulationSettings.GoalsToWin),
                "and had fewer than three immediately before — the match ended on the goal, "
                + "not some ticks after it");

            Assert.That(endedAtTick, Is.GreaterThan(0L));
        }

        /// <summary>
        /// Spec story 14: when a puck goes in, both screens register it at the
        /// same sim tick.
        /// </summary>
        /// <remarks>
        /// A goal is not a phase — the match carries on — but it is a transition
        /// both players see, and it is the one they see most often. Because it
        /// falls out of simulation state rather than out of a message, the two
        /// peers announce it on the same tick without anything being sent about
        /// it at all. This walks the whole match comparing when each side
        /// announced each goal, which also covers the round resets in between.
        /// </remarks>
        [Test]
        public void EveryGoalIsAnnouncedOnTheSameTickByBothPeers()
        {
            var session = LockstepTestSessions.Create(new LinkProfile(1, 10), inputDelay: 4);

            var bottom = new GoalWatcher(session.Bottom);
            var top = new GoalWatcher(session.Top);

            for (var step = 0; step < StepBudget; step++)
            {
                session.Step();

                bottom.Observe();
                top.Observe();

                if (LockstepTestSessions.Decided(session.Bottom)
                    && session.Top.Phase == session.Bottom.Phase)
                {
                    break;
                }
            }

            Assert.That(bottom.Ticks.Count, Is.EqualTo(SimulationSettings.GoalsToWin + 1),
                "the recording ends three to one, so four goals were scored");

            Assert.That(top.Ticks, Is.EqualTo(bottom.Ticks).AsCollection,
                "both peers announced every goal on exactly the same tick");
        }

        /// <summary>
        /// Spec story 2's shared "Go": neither peer starts on a board the other
        /// does not have.
        /// </summary>
        [Test]
        public void BothPeersBeginFromAnIdenticalBoard()
        {
            var session = LockstepTestSessions.Create(LinkProfile.Steady(2), inputDelay: 2);

            Assert.That(session.Bottom.Phase, Is.EqualTo(MatchPhase.AwaitingOpponent));
            Assert.That(session.Top.Phase, Is.EqualTo(MatchPhase.AwaitingOpponent));

            Assert.That(
                MatchStateHash.Compute(session.Top.Simulation.State),
                Is.EqualTo(MatchStateHash.Compute(session.Bottom.Simulation.State)),
                "puck positions, ball counts and everything else start identical");

            Assert.That(session.Bottom.Tick, Is.EqualTo(0L));
            Assert.That(session.Top.Tick, Is.EqualTo(0L));
        }

        /// <summary>
        /// The opening pause is a phase with a reason, not a stall to tune away.
        /// </summary>
        [Test]
        public void TheOpeningExchangeIsTheOnlyTimeAPlayerWaits()
        {
            const int Latency = 4;

            var session = LockstepTestSessions.Create(LinkProfile.Steady(Latency), inputDelay: Latency);

            var steps = 0;

            while (session.Bottom.Phase == MatchPhase.AwaitingOpponent)
            {
                session.Step();
                steps++;

                Assert.That(steps, Is.LessThan(100), "the opponent turned up");
            }

            // Steps spent with nothing to do, rather than steps taken: the last
            // one is the step the opening packet landed on, which is progress
            // rather than waiting.
            Assert.That(session.Bottom.StalledSteps, Is.EqualTo(Latency),
                "waiting cost exactly one latency — the first packet cannot be hurried");

            // And from here on, with the delay covering the latency, nobody waits.
            var stalledAtStart = session.Bottom.StalledSteps;
            session.RunUntilTick(500L, StepBudget);

            Assert.That(session.Bottom.StalledSteps, Is.EqualTo(stalledAtStart),
                "not a single wait once the match is flowing");
            Assert.That(session.Bottom.Phase, Is.EqualTo(MatchPhase.Playing));
        }

        // ── Leaving ─────────────────────────────────────────────────────────

        /// <summary>
        /// Spec story 4. A quit is intent, so it lands on a tick, so both peers
        /// end the match at the same moment.
        /// </summary>
        [Test]
        public void QuittingEndsTheMatchOnTheSameTickForBothPeers()
        {
            const long QuitTick = 250L;

            var session = LockstepTestSessions.Create(
                new LinkProfile(2, 10),
                inputDelay: 4,
                quitBy: PlayerSlot.Bottom,
                quitTick: QuitTick);

            RunToDecision(session);

            Assert.That(session.Bottom.Phase, Is.EqualTo(MatchPhase.Abandoned));
            Assert.That(session.Top.Phase, Is.EqualTo(MatchPhase.Abandoned));

            Assert.That(session.Bottom.Outcome, Is.EqualTo(MatchOutcome.AbandonedByBottom));
            Assert.That(session.Top.Outcome, Is.EqualTo(MatchOutcome.AbandonedByBottom),
                "the opponent knows who left, not merely that somebody did");

            // The tick after the one the quit applied to: the simulation records
            // the abandonment during that tick and then advances past it.
            Assert.That(session.Bottom.Tick, Is.EqualTo(QuitTick + 1L));
            Assert.That(session.Top.Tick, Is.EqualTo(QuitTick + 1L));

            Assert.That(
                MatchStateHash.Compute(session.Top.Simulation.State),
                Is.EqualTo(MatchStateHash.Compute(session.Bottom.Simulation.State)));
        }

        /// <summary>
        /// Either player leaving is recorded as that player leaving.
        /// </summary>
        [Test]
        public void TheMatchRecordsWhichPlayerLeft()
        {
            var topLeaves = LockstepTestSessions.Create(
                LinkProfile.Steady(2),
                inputDelay: 3,
                quitBy: PlayerSlot.Top,
                quitTick: 120L);

            RunToDecision(topLeaves);

            Assert.That(topLeaves.Bottom.Outcome, Is.EqualTo(MatchOutcome.AbandonedByTop));
            Assert.That(topLeaves.Top.Outcome, Is.EqualTo(MatchOutcome.AbandonedByTop));
        }

        /// <summary>
        /// A match already won stays won. Somebody closing the app afterwards is
        /// not a result.
        /// </summary>
        [Test]
        public void LeavingAfterTheMatchIsDecidedChangesNothing()
        {
            var simulation = MatchSimulation.CreateInitial();

            simulation.State.SetOutcome(MatchOutcome.TopWins);

            simulation.Advance(new TickInput(
                PlayerInput.Idle.WithQuit(true),
                PlayerInput.Idle));

            Assert.That(simulation.State.Outcome, Is.EqualTo(MatchOutcome.TopWins));
        }

        /// <summary>
        /// Nothing else happens on the tick a player leaves — a parting shot is
        /// physics nobody is left to care about and one more thing to keep
        /// identical for no gain.
        /// </summary>
        [Test]
        public void TheTickAPlayerLeavesRunsNoPhysics()
        {
            var simulation = MatchSimulation.CreateInitial();

            simulation.Advance(new TickInput(
                PlayerInput.Idle.WithFire(true).WithQuit(true),
                PlayerInput.Idle.WithFire(true)));

            Assert.That(simulation.State.ProjectileCount, Is.EqualTo(0), "no shot was fired");
            Assert.That(simulation.State.Player(PlayerSlot.Top).Magazine,
                Is.EqualTo(SimulationSettings.StartingBalls), "nor by the other player");
            Assert.That(simulation.State.Outcome, Is.EqualTo(MatchOutcome.AbandonedByBottom));
            Assert.That(simulation.State.Tick, Is.EqualTo(1L), "but the tick still advanced");
        }

        /// <summary>
        /// Both leaving at once has to resolve the same way on both phones. The
        /// tie-break is arbitrary; being identical is not.
        /// </summary>
        [Test]
        public void BothPlayersLeavingAtOnceResolvesTheSameWayEverywhere()
        {
            var first = MatchSimulation.CreateInitial();
            var second = MatchSimulation.CreateInitial();

            var bothQuit = new TickInput(
                PlayerInput.Idle.WithQuit(true),
                PlayerInput.Idle.WithQuit(true));

            first.Advance(bothQuit);
            second.Advance(bothQuit);

            Assert.That(first.State.Outcome, Is.EqualTo(MatchOutcome.AbandonedByBottom));
            Assert.That(second.State.Outcome, Is.EqualTo(first.State.Outcome));
        }

        /// <summary>
        /// The quit reaches the opponent as tick-stamped intent like any other,
        /// so a slow link delays when they are told, never which tick they are
        /// told about.
        /// </summary>
        [Test]
        public void ASlowLinkChangesWhenTheOpponentLearnsNotWhatTheyLearn()
        {
            const long QuitTick = 90L;

            var quick = LockstepTestSessions.Create(
                LinkProfile.Steady(1), inputDelay: 4, quitBy: PlayerSlot.Top, quitTick: QuitTick);
            var slow = LockstepTestSessions.Create(
                LinkProfile.Steady(9), inputDelay: 4, quitBy: PlayerSlot.Top, quitTick: QuitTick);

            RunToDecision(quick);
            RunToDecision(slow);

            Assert.That(slow.Steps, Is.GreaterThan(quick.Steps), "the slow link took longer");

            Assert.That(
                MatchStateHash.Compute(slow.Bottom.Simulation.State),
                Is.EqualTo(MatchStateHash.Compute(quick.Bottom.Simulation.State)),
                "and arrived at exactly the same ending");
        }

        // ── Helpers ─────────────────────────────────────────────────────────

        private readonly struct PhaseChange
        {
            internal PhaseChange(MatchPhase phase, long tick)
            {
                Phase = phase;
                Tick = tick;
            }

            internal MatchPhase Phase { get; }

            internal long Tick { get; }
        }

        private static PhaseChange Current(LockstepPeer peer)
        {
            return new PhaseChange(peer.Phase, peer.Tick);
        }

        /// <summary>Appends the peer's phase if it has just changed.</summary>
        private static void Record(List<PhaseChange> changes, LockstepPeer peer)
        {
            if (peer.Phase != changes[changes.Count - 1].Phase)
            {
                changes.Add(Current(peer));
            }
        }


        /// <summary>
        /// Watches one peer and notes the tick of every goal it announces.
        /// </summary>
        /// <remarks>
        /// Events belong to the tick that produced them and are cleared when the
        /// next one runs — so on a step where the peer stalled, the previous
        /// tick's events are still sitting there. Reading them again would count
        /// the same goal twice, and would do so on both peers equally, which is
        /// the sort of wrong that passes a comparison. Tracking the tick is what
        /// makes each event get counted once.
        /// </remarks>
        private sealed class GoalWatcher
        {
            private readonly LockstepPeer _peer;

            private long _lastObservedTick;

            internal GoalWatcher(LockstepPeer peer)
            {
                _peer = peer;
                _lastObservedTick = peer.Tick;
            }

            internal List<long> Ticks { get; } = new List<long>();

            internal void Observe()
            {
                if (_peer.Tick == _lastObservedTick)
                {
                    return;
                }

                _lastObservedTick = _peer.Tick;

                foreach (var simulationEvent in _peer.Simulation.Events)
                {
                    if (simulationEvent.Kind == SimulationEventKind.Goal)
                    {
                        // The tick that produced them; the peer has moved past it.
                        Ticks.Add(_peer.Tick - 1L);
                    }
                }
            }
        }

        private static int HighestScore(LockstepPeer peer)
        {
            var state = peer.Simulation.State;

            return Math.Max(
                state.Player(PlayerSlot.Bottom).Score,
                state.Player(PlayerSlot.Top).Score);
        }

        private static void RunToDecision(LockstepSession session)
        {
            for (var step = 0; step < StepBudget; step++)
            {
                // Both have to arrive, not just the one being watched.
                if (LockstepTestSessions.Decided(session.Bottom) && session.Top.Phase == session.Bottom.Phase)
                {
                    return;
                }

                session.Step();
            }

            Assert.Fail(
                "the match never reached a decision within " + StepBudget + " steps "
                + "(bottom " + session.Bottom.Phase + " at tick " + session.Bottom.Tick
                + ", top " + session.Top.Phase + " at tick " + session.Top.Tick + ")");
        }

    }
}
