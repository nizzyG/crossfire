#nullable enable

using System;
using System.Collections.Generic;
using Crossfire.Sim.Determinism;
using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.Simulation;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Lockstep
{
    /// <summary>
    /// Two peers playing one match over a link that misbehaves.
    /// </summary>
    /// <remarks>
    /// The claim these tests exist to establish is stronger than "the two peers
    /// agree with each other." Two peers could agree on a match that is not the
    /// one the recording describes. What is asserted instead is that a match
    /// played across a delayed, jittery, out-of-order link folds to the
    /// <em>keystone's own committed digest</em> — the same number a single
    /// simulation replaying the same tape produces with no network at all. The
    /// network is proven to make no difference, rather than merely to make the
    /// same difference twice.
    /// </remarks>
    [TestFixture]
    public sealed class LockstepSessionTests
    {
        private const ulong LinkSeed = 0x9E3779B97F4A7C15UL;

        /// <summary>Long enough for goals, round resets and plenty of traffic.</summary>
        private const int MatchTicks = ScriptedMatch.Ticks;

        /// <summary>
        /// The headline. Whatever the network does, the match is the same match.
        /// </summary>
        [Test]
        public void AMatchPlayedOverTheNetworkFoldsToTheKeystoneDigest()
        {
            var cases = new[]
            {
                new NetworkCase("no network at all", LinkProfile.Instant, 2),
                new NetworkCase("steady 2 steps, delay covers it", LinkProfile.Steady(2), 2),
                new NetworkCase("steady 6 steps, delay does not", LinkProfile.Steady(6), 2),
                new NetworkCase("jitter 0-8 steps", new LinkProfile(0, 8), 4),
                new NetworkCase("jitter 3-12 steps, generous delay", new LinkProfile(3, 12), 8),
            };

            foreach (var testCase in cases)
            {
                var session = CreateSession(testCase.Profile, testCase.InputDelay, maxTicksPerStep: 1);
                var trace = PlayAndTrace(session, MatchTicks);

                Assert.That(
                    trace.Digest,
                    Is.EqualTo(ScriptedMatch.ExpectedDigest),
                    "Under " + testCase.Name + ", lockstep produced a different match "
                    + "from the one the keystone recorded. The network is supposed to be "
                    + "unable to change the match at all.");
            }
        }

        /// <summary>
        /// And the two peers hold the same state at every tick, not merely at the
        /// end — a divergence that opened and closed would still be two phones
        /// showing different things in between.
        /// </summary>
        [Test]
        public void BothPeersAgreeAtEveryTick()
        {
            var session = CreateSession(new LinkProfile(0, 7), inputDelay: 3, maxTicksPerStep: 1);

            var bottom = new List<ulong>();
            var top = new List<ulong>();

            var lastBottomTick = 0L;
            var lastTopTick = 0L;

            while (session.AgreedTick < 900L)
            {
                session.Step();

                if (session.Bottom.Tick > lastBottomTick)
                {
                    lastBottomTick = session.Bottom.Tick;
                    bottom.Add(MatchStateHash.Compute(session.Bottom.Simulation.State));
                }

                if (session.Top.Tick > lastTopTick)
                {
                    lastTopTick = session.Top.Tick;
                    top.Add(MatchStateHash.Compute(session.Top.Simulation.State));
                }
            }

            var shared = Math.Min(bottom.Count, top.Count);

            Assert.That(shared, Is.GreaterThan(0));

            for (var tick = 0; tick < shared; tick++)
            {
                Assert.That(top[tick], Is.EqualTo(bottom[tick]), "peers diverged at tick " + tick);
            }
        }

        /// <summary>
        /// The whole point of sending intent ahead: once the match is flowing, a
        /// delay that covers the latency means nobody ever waits again.
        /// </summary>
        /// <remarks>
        /// There is a cost at the very start that no input delay can remove. The
        /// first packets still take a full latency to cross, and until they land
        /// neither peer holds the other's opening intent, so the match cannot
        /// begin. Sending ahead buys time for packets already in flight; it
        /// cannot make the first one arrive sooner. That startup pause is real
        /// and belongs to the connect-and-start handshake — Ticket 5's problem,
        /// which is the right place for it, because a player expects a moment
        /// between "connected" and "go" and expects nothing of the sort mid-rally.
        /// </remarks>
        [Test]
        public void OnceFlowingAnAdequateInputDelayRemovesStallingEntirely()
        {
            const int Latency = 3;

            var session = CreateSession(LinkProfile.Steady(Latency), inputDelay: 3, maxTicksPerStep: 1);
            session.RunUntilTick(600L, stepBudget: 4000);

            Assert.That(session.Bottom.StalledSteps, Is.EqualTo(Latency),
                "bottom waited only for the opening exchange");
            Assert.That(session.Top.StalledSteps, Is.EqualTo(Latency),
                "and so did top");

            // After that, a step is a tick: six hundred ticks in six hundred
            // steps, plus the three spent getting started.
            Assert.That(session.Steps, Is.EqualTo(600L + Latency));
        }

        /// <summary>
        /// And when it does not cover the latency, the match is slower but not
        /// different. Stalling is a cost in time, never in correctness.
        /// </summary>
        [Test]
        public void InputDelayBelowTheLatencyCostsTimeButNotCorrectness()
        {
            var session = CreateSession(LinkProfile.Steady(8), inputDelay: 1, maxTicksPerStep: 1);
            var trace = PlayAndTrace(session, 600);

            Assert.That(session.Bottom.StalledSteps, Is.GreaterThan(0), "somebody waited");
            Assert.That(session.Steps, Is.GreaterThan(600L), "and the match took longer than it should");

            var reference = DeterminismHarness.Replay(ScriptedMatch.Tape());

            Assert.That(trace.HashAt(599), Is.EqualTo(reference.HashAt(599)),
                "but arrived at exactly the state it would have anyway");
        }

        /// <summary>
        /// Jitter reorders packets. A lockstep implementation that quietly
        /// assumed ordering would pass every test written against a tidy channel
        /// and then fail on a real network.
        /// </summary>
        [Test]
        public void PacketsThatOvertakeEachOtherChangeNothing()
        {
            var session = CreateSession(new LinkProfile(1, 14), inputDelay: 6, maxTicksPerStep: 1);
            var trace = PlayAndTrace(session, 900);

            Assert.That(session.Link.PacketsSent, Is.GreaterThan(0), "the link carried traffic");

            Assert.That(
                session.Link.PacketsDeliveredOutOfOrder,
                Is.GreaterThan(0),
                "the link actually delivered packets out of order — otherwise this "
                + "test proved nothing about handling them");

            var reference = DeterminismHarness.Replay(ScriptedMatch.Tape());

            Assert.That(trace.HashAt(899), Is.EqualTo(reference.HashAt(899)));
        }

        /// <summary>
        /// A peer that has stalled must be able to make the time back, or a
        /// single late packet would cost the match a tick forever.
        /// </summary>
        [Test]
        public void APeerCatchesUpAfterWaiting()
        {
            var patient = CreateSession(LinkProfile.Steady(6), inputDelay: 1, maxTicksPerStep: 1);
            patient.RunUntilTick(400L, stepBudget: 8000);

            var catchingUp = CreateSession(LinkProfile.Steady(6), inputDelay: 1, maxTicksPerStep: 2);
            catchingUp.RunUntilTick(400L, stepBudget: 8000);

            Assert.That(
                catchingUp.Steps,
                Is.LessThan(patient.Steps),
                "a peer allowed to advance twice in a step recovers the time it lost");

            Assert.That(
                MatchStateHash.Compute(catchingUp.Bottom.Simulation.State),
                Is.EqualTo(MatchStateHash.Compute(patient.Bottom.Simulation.State)),
                "and reaches the same state, because catching up is a matter of when, not what");
        }

        // ── Local prediction ────────────────────────────────────────────────

        /// <summary>
        /// Aim is the one input where delay is felt, because it is continuous
        /// and the player is watching it. Prediction is what makes the cannon
        /// track the phone rather than the network.
        /// </summary>
        [Test]
        public void PredictedAimLeadsWhatTheSimulationHasConfirmed()
        {
            var session = CreateSession(LinkProfile.Steady(2), inputDelay: 4, maxTicksPerStep: 1);
            var tape = ScriptedMatch.Tape();

            session.RunUntilTick(300L, stepBudget: 3000);

            var confirmedTick = session.Bottom.Tick;

            // What the simulation has confirmed is the aim from the tick it just
            // played; what the player is being shown is where they are pointing
            // now, several ticks further on.
            Assert.That(
                session.Bottom.ConfirmedAim,
                Is.EqualTo(ClampedAim(tape[(int)confirmedTick - 1].Bottom)),
                "the confirmed aim is the one the simulation has actually played");

            var leadingTick = confirmedTick + session.Bottom.InputDelayTicks;

            Assert.That(
                session.Bottom.PredictedAim,
                Is.EqualTo(ClampedAim(tape[(int)leadingTick].Bottom)),
                "and the predicted aim is where the player is pointing right now");
        }

        /// <summary>
        /// Prediction is something presentation draws. If it could reach the
        /// simulation, the two peers would be predicting independently and the
        /// match would come apart.
        /// </summary>
        [Test]
        public void PredictionCannotReachTheSimulation()
        {
            var predicting = CreateSession(LinkProfile.Steady(2), inputDelay: 5, maxTicksPerStep: 1);
            var trace = PlayAndTrace(predicting, 400);

            // The prediction has been running and diverging from the confirmed
            // aim the entire time...
            Assert.That(
                predicting.Bottom.PredictedAim,
                Is.Not.EqualTo(predicting.Bottom.ConfirmedAim),
                "prediction is genuinely ahead of the simulation");

            // ...and the simulation is bit-for-bit what it would have been with
            // no prediction anywhere near it.
            var reference = DeterminismHarness.Replay(ScriptedMatch.Tape());

            Assert.That(trace.HashAt(399), Is.EqualTo(reference.HashAt(399)));
        }

        // ── The discipline ──────────────────────────────────────────────────

        /// <summary>
        /// The rule the whole architecture rests on: no intent, no tick.
        /// </summary>
        [Test]
        public void APeerNeverAdvancesOnIntentItDoesNotHave()
        {
            var peer = new LockstepPeer(
                PlayerSlot.Bottom,
                new SilentChannel(),
                tick => PlayerInput.Idle,
                inputDelayTicks: 3);

            for (var step = 0; step < 200; step++)
            {
                peer.Send();
                peer.ReceiveAndAdvance();
            }

            Assert.That(peer.Tick, Is.EqualTo(0L),
                "with the other player silent, the match does not move at all");
            Assert.That(peer.StalledSteps, Is.EqualTo(200));
        }

        /// <summary>
        /// A session that cannot progress must say so rather than spin.
        /// </summary>
        [Test]
        public void ADeadlockedSessionReportsRatherThanHangs()
        {
            var session = CreateSession(LinkProfile.Steady(50), inputDelay: 0, maxTicksPerStep: 1);

            var failure = Assert.Throws<InvalidOperationException>(
                () => session.RunUntilTick(100L, stepBudget: 20));

            Assert.That(failure!.Message, Does.Contain("budget"));
            Assert.That(failure.Message, Does.Contain("stalled steps"));
        }

        /// <summary>
        /// A link wired to itself would make a peer agree with its own intent
        /// and report a perfectly healthy match with nobody on the other end.
        /// </summary>
        [Test]
        public void APeerRefusesItsOwnIntentComingBack()
        {
            var peer = new LockstepPeer(
                PlayerSlot.Bottom,
                new EchoChannel(),
                tick => PlayerInput.Idle,
                inputDelayTicks: 1);

            peer.Send();

            Assert.Throws<InvalidOperationException>(() => peer.ReceiveAndAdvance());
        }

        [Test]
        public void ConflictingIntentForTheSameTickIsRefused()
        {
            var timeline = new InputTimeline();
            var firing = PlayerInput.Idle.WithFire(true);

            timeline.Set(7L, firing);
            timeline.Set(7L, firing); // A retransmission is fine.

            Assert.Throws<InvalidOperationException>(
                () => timeline.Set(7L, PlayerInput.Idle));
        }

        [Test]
        public void AskingForIntentThatIsNotOnFileIsRefused()
        {
            var timeline = new InputTimeline();

            Assert.That(timeline.Has(3L), Is.False);
            Assert.Throws<InvalidOperationException>(() => timeline.Get(3L));
        }

        // ── Helpers ─────────────────────────────────────────────────────────

        /// <summary>Aim as the simulation would hold it, swing limit applied.</summary>
        private static Fix64 ClampedAim(PlayerInput input)
        {
            return Fix64Math.Clamp(
                input.AimRadians,
                -SimulationSettings.MaxAimRadians,
                SimulationSettings.MaxAimRadians);
        }

        /// <summary>One set of network conditions to play the recording under.</summary>
        private readonly struct NetworkCase
        {
            internal NetworkCase(string name, LinkProfile profile, int inputDelay)
            {
                Name = name;
                Profile = profile;
                InputDelay = inputDelay;
            }

            internal string Name { get; }

            internal LinkProfile Profile { get; }

            internal int InputDelay { get; }
        }

        private static LockstepSession CreateSession(
            LinkProfile profile,
            int inputDelay,
            int maxTicksPerStep)
        {
            var tape = ScriptedMatch.Tape();
            var link = new SimulatedLink(profile, LinkSeed);

            // Beyond the recording there is nothing left to intend. Those ticks
            // are scheduled past the end of the match and never simulated.
            Func<long, PlayerInput> IntentOf(PlayerSlot slot) =>
                tick => tick < tape.Length ? tape[(int)tick].For(slot) : PlayerInput.Idle;

            return new LockstepSession(
                new LockstepPeer(
                    PlayerSlot.Bottom,
                    link.EndpointFor(PlayerSlot.Bottom),
                    IntentOf(PlayerSlot.Bottom),
                    inputDelay,
                    maxTicksPerStep),
                new LockstepPeer(
                    PlayerSlot.Top,
                    link.EndpointFor(PlayerSlot.Top),
                    IntentOf(PlayerSlot.Top),
                    inputDelay,
                    maxTicksPerStep),
                link);
        }

        /// <summary>
        /// Plays the match and records the bottom peer's state after every tick,
        /// producing exactly the shape the keystone produces.
        /// </summary>
        private static DeterminismTrace PlayAndTrace(LockstepSession session, int ticks)
        {
            var hashes = new ulong[ticks];
            var digest = MatchStateHash.Seed;
            var recorded = 0;

            // Generous: even badly stalled, a step advances a tick eventually.
            var budget = (ticks * 64) + 1024;

            for (var step = 0; step < budget && recorded < ticks; step++)
            {
                session.Step();

                while (recorded < ticks && session.Bottom.Tick > recorded)
                {
                    var hash = MatchStateHash.Compute(session.Bottom.Simulation.State);

                    hashes[recorded] = hash;
                    digest = MatchStateHash.Fold(digest, hash);
                    recorded++;
                }
            }

            Assert.That(recorded, Is.EqualTo(ticks),
                "the session reached tick " + recorded + " of " + ticks + " within its budget");

            return new DeterminismTrace(hashes, digest);
        }

        private sealed class SilentChannel : IInputChannel
        {
            public void Send(InputPacket packet)
            {
            }

            public bool TryReceive(out InputPacket packet)
            {
                packet = default;
                return false;
            }
        }

        /// <summary>A link mistakenly wired back to the peer that sent on it.</summary>
        private sealed class EchoChannel : IInputChannel
        {
            private readonly Queue<InputPacket> _sent = new Queue<InputPacket>();

            public void Send(InputPacket packet)
            {
                _sent.Enqueue(packet);
            }

            public bool TryReceive(out InputPacket packet)
            {
                if (_sent.Count == 0)
                {
                    packet = default;
                    return false;
                }

                packet = _sent.Dequeue();
                return true;
            }
        }
    }
}
