#nullable enable

using System;
using System.Collections.Generic;
using Crossfire.Sim.Determinism;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.Simulation;
using Crossfire.Sim.Transport;
using NUnit.Framework;

namespace Crossfire.Sim.Tests.Transport
{
    /// <summary>
    /// A match played through real sockets and a real relay.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Everything below the <see cref="IInputChannel"/> seam is genuinely
    /// exercised here: TCP connections, the relay's slot assignment, the wire
    /// codec, partial reads, and a stream that has to stay aligned across
    /// thousands of packets. Only the wire is loopback rather than wifi.
    /// </para>
    /// <para>
    /// These live outside the shared test folder deliberately. They open
    /// sockets and start threads, which is fine in a continuous-integration
    /// process and unkind inside the Unity Editor, where a hung listener takes
    /// the editor with it — the same reasoning that keeps the float guard here.
    /// </para>
    /// <para>
    /// <b>What this does not prove.</b> Loopback is not wifi and neither is a
    /// carrier network. There is no NAT here, no cellular jitter, no packet
    /// loss, no radio going to sleep. This establishes that two processes
    /// exchange lockstep inputs over real sockets and reach the same match —
    /// Ticket 6's actual bar — and nothing at all about how this behaves on a
    /// train.
    /// </para>
    /// </remarks>
    [TestFixture]
    public sealed class RelayTransportTests
    {
        /// <summary>Long enough to be a real match, short enough to stay a quick test.</summary>
        private const int Ticks = 900;

        private static readonly TimeSpan Greeting = TimeSpan.FromSeconds(5);

        /// <summary>
        /// The claim Ticket 6 exists to cash: swapping the in-process link for a
        /// socket changes nothing about the match.
        /// </summary>
        [Test]
        public void AMatchOverRealSocketsIsTheSameMatch()
        {
            using (var relay = RelayServer.ListenOnLoopback())
            using (var first = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting))
            using (var second = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting))
            {
                Assert.That(first.Slot, Is.EqualTo(PlayerSlot.Bottom), "the relay assigns slots");
                Assert.That(second.Slot, Is.EqualTo(PlayerSlot.Top), "and does not assign twice");

                var session = Session(first, second, inputDelay: 4);
                var trace = PlayAndTrace(session, Ticks);
                var canonical = DeterminismHarness.Replay(ScriptedMatch.Tape());

                for (var tick = 0; tick < Ticks; tick++)
                {
                    Assert.That(trace[tick], Is.EqualTo(canonical.HashAt(tick)),
                        "the socket match diverged from the canonical one at tick " + tick);
                }
            }
        }

        /// <summary>
        /// Both ends must hold the same match, not merely each hold a plausible
        /// one.
        /// </summary>
        [Test]
        public void BothEndsOfTheSocketHoldTheSameState()
        {
            using (var relay = RelayServer.ListenOnLoopback())
            using (var first = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting))
            using (var second = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting))
            {
                var session = Session(first, second, inputDelay: 3);

                Drive(session, 300);

                Assert.That(session.AgreedTick, Is.GreaterThan(200L), "the match made real progress");

                // Comparing two peers is only meaningful once they are on the
                // same tick. Over a real socket one is routinely a tick or two
                // ahead — which is not a disagreement, just a peer that has
                // received something the other has not yet. Comparing without
                // waiting for them to line up would fail on a fast machine and
                // pass on a slow one, which is the worst kind of test to own.
                DriveUntilLevel(session);

                Assert.That(
                    MatchStateHash.Compute(session.Top.Simulation.State),
                    Is.EqualTo(MatchStateHash.Compute(session.Bottom.Simulation.State)),
                    "both ends of the socket hold the same match at tick " + session.Bottom.Tick);
            }
        }

        /// <summary>
        /// The relay seats exactly two players. A third would be a match nobody
        /// designed, arriving silently.
        /// </summary>
        [Test]
        public void AThirdPlayerIsTurnedAway()
        {
            using (var relay = RelayServer.ListenOnLoopback())
            using (var first = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting))
            using (var second = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting))
            {
                Assert.That(first.Slot, Is.Not.EqualTo(second.Slot));

                Assert.That(
                    () => NetworkInputChannel.Connect(
                        "127.0.0.1", relay.Port, TimeSpan.FromMilliseconds(500)),
                    Throws.InstanceOf<Exception>(),
                    "the third connection is refused rather than quietly seated");
            }
        }

        /// <summary>
        /// A closed socket is a definite answer, and worth distinguishing from
        /// silence — though the peer treats both the same way, by waiting.
        /// </summary>
        [Test]
        public void AClosedSocketIsNoticed()
        {
            using (var relay = RelayServer.ListenOnLoopback())
            {
                var first = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting);

                using (var second = NetworkInputChannel.Connect("127.0.0.1", relay.Port, Greeting))
                {
                    var session = Session(first, second, inputDelay: 3);

                    Drive(session, 100);
                    Assert.That(second.IsConnected, Is.True);

                    var tickBeforeTheDrop = session.Top.Tick;

                    first.Dispose();
                    Drive(session, 400);

                    Assert.That(session.Top.OpponentSilent, Is.True,
                        "the surviving peer notices it is alone");

                    Assert.That(session.Top.Tick, Is.LessThanOrEqualTo(
                        tickBeforeTheDrop + session.Top.InputDelayTicks + 1L),
                        "and advanced only through the intent it already held");
                }
            }
        }

        // ── Helpers ─────────────────────────────────────────────────────────

        private static LockstepSession Session(
            NetworkInputChannel first,
            NetworkInputChannel second,
            int inputDelay)
        {
            var tape = ScriptedMatch.Tape();

            Func<long, PlayerInput> IntentOf(PlayerSlot slot) => tick =>
                tick < tape.Length ? tape[(int)tick].For(slot) : PlayerInput.Idle;

            var bottomChannel = first.Slot == PlayerSlot.Bottom ? first : second;
            var topChannel = first.Slot == PlayerSlot.Bottom ? second : first;

            return new LockstepSession(
                new LockstepPeer(
                    PlayerSlot.Bottom,
                    bottomChannel,
                    IntentOf(PlayerSlot.Bottom),
                    inputDelay,
                    maxTicksPerStep: 1),
                new LockstepPeer(
                    PlayerSlot.Top,
                    topChannel,
                    IntentOf(PlayerSlot.Top),
                    inputDelay,
                    maxTicksPerStep: 1));
        }

        private static void Drive(LockstepSession session, int steps)
        {
            for (var step = 0; step < steps; step++)
            {
                session.Step();
            }
        }

        /// <summary>
        /// Steps until both peers are on the same tick, which they reach because
        /// the one in front runs out of intent and waits.
        /// </summary>
        private static void DriveUntilLevel(LockstepSession session)
        {
            for (var step = 0; step < 20000; step++)
            {
                if (session.Bottom.Tick == session.Top.Tick)
                {
                    return;
                }

                session.Step();
            }

            Assert.Fail(
                "the two peers never came level (bottom " + session.Bottom.Tick
                + ", top " + session.Top.Tick + ")");
        }

        /// <summary>
        /// Plays until the bottom peer has recorded the requested ticks, hashing
        /// each as it lands.
        /// </summary>
        private static List<ulong> PlayAndTrace(LockstepSession session, int ticks)
        {
            var hashes = new List<ulong>(ticks);
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);

            while (hashes.Count < ticks)
            {
                session.Step();

                while (hashes.Count < ticks && session.Bottom.Tick > hashes.Count)
                {
                    hashes.Add(MatchStateHash.Compute(session.Bottom.Simulation.State));
                }

                if (DateTime.UtcNow > deadline)
                {
                    Assert.Fail(
                        "the socket match reached only tick " + hashes.Count + " of " + ticks
                        + " in sixty seconds (bottom " + session.Bottom.Tick
                        + ", top " + session.Top.Tick
                        + ", stalled " + session.Bottom.StalledSteps + ")");
                }
            }

            return hashes;
        }
    }
}
