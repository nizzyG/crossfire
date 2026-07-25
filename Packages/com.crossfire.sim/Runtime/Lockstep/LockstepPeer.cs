#nullable enable

using System;
using Crossfire.Sim.FixedPoint;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Lockstep
{
    /// <summary>
    /// One side of a lockstep match: a simulation, a link to the other player,
    /// and the discipline of never advancing on a guess.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The whole of lockstep is here. Each peer sends its own intent stamped a
    /// fixed number of ticks into the future, and advances a tick only once it
    /// holds both players' intent for that tick. Because both peers run the same
    /// simulation over the same inputs, there is no state to reconcile and
    /// nothing to correct — which is why the arithmetic had to be exact, and why
    /// Tickets 1 through 3 came first.
    /// </para>
    /// <para>
    /// <b>The peer never invents a missing input.</b> When intent has not
    /// arrived it stalls, and the match waits. Substituting a guess and fixing
    /// it up afterwards is rollback netcode — a legitimate architecture, and a
    /// different one from the one ADR-0002 chose. Filling a gap here would not
    /// look like a bug; it would look like smoothness, right up until the two
    /// phones were playing different matches.
    /// </para>
    /// <para>
    /// <b>Input delay is what buys the network time.</b> Intent for tick T is
    /// sent when the simulation is at tick T minus the delay, so the packet has
    /// that many ticks to arrive before anyone waits on it. A delay at or above
    /// the round trip means no stalling at all; below it, the peer holds a tick
    /// and catches up when the packet lands. The cost is that the player's own
    /// actions take effect that many ticks later — which is what
    /// <see cref="PredictedAim"/> exists to hide.
    /// </para>
    /// </remarks>
    public sealed class LockstepPeer
    {
        /// <summary>
        /// How many ticks a peer may advance in one step while catching up.
        /// </summary>
        /// <remarks>
        /// Bounded on purpose. A peer that stalled for a while and then ran every
        /// owed tick at once would lurch, and on a screen that reads worse than
        /// the pause did. Two ticks recovers from ordinary jitter within a few
        /// steps without the match visibly speeding up.
        /// </remarks>
        public const int DefaultMaxTicksPerStep = 2;

        private readonly IInputChannel _channel;
        private readonly Func<long, PlayerInput> _localInput;
        private readonly InputTimeline _local = new InputTimeline();
        private readonly InputTimeline _remote = new InputTimeline();

        private long _scheduledThrough;
        private bool _heardFromOpponent;

        public LockstepPeer(
            PlayerSlot slot,
            IInputChannel channel,
            Func<long, PlayerInput> localInput,
            int inputDelayTicks,
            int maxTicksPerStep = DefaultMaxTicksPerStep)
        {
            if (channel == null)
            {
                throw new ArgumentNullException(nameof(channel));
            }

            if (localInput == null)
            {
                throw new ArgumentNullException(nameof(localInput));
            }

            if (inputDelayTicks < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(inputDelayTicks),
                    inputDelayTicks,
                    "Input delay is a number of ticks to send ahead; it cannot be negative.");
            }

            if (maxTicksPerStep < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxTicksPerStep),
                    maxTicksPerStep,
                    "A peer that may never advance a tick cannot play a match.");
            }

            Slot = slot;
            _channel = channel;
            _localInput = localInput;
            InputDelayTicks = inputDelayTicks;
            MaxTicksPerStep = maxTicksPerStep;
            Simulation = MatchSimulation.CreateInitial();
        }

        /// <summary>Which player this peer is.</summary>
        public PlayerSlot Slot { get; }

        /// <summary>This peer's copy of the match. Identical to the other's, tick for tick.</summary>
        public MatchSimulation Simulation { get; }

        /// <summary>How many ticks ahead this peer stamps its own intent.</summary>
        public int InputDelayTicks { get; }

        public int MaxTicksPerStep { get; }

        /// <summary>The tick the simulation will advance next.</summary>
        public long Tick
        {
            get { return Simulation.State.Tick; }
        }

        /// <summary>
        /// How many steps of silence before the opponent is presumed gone.
        /// </summary>
        /// <remarks>
        /// Two seconds at the simulation's tick rate. Long enough that ordinary
        /// jitter, a wifi hiccup or a backgrounded app never trips it; short
        /// enough that a player staring at a frozen board is told what is
        /// happening while they still care.
        /// </remarks>
        public const int DefaultSilenceThresholdSteps = 2 * SimulationSettings.TicksPerSecond;

        /// <summary>Steps spent waiting for intent that had not arrived.</summary>
        public int StalledSteps { get; private set; }

        /// <summary>
        /// Steps spent waiting <em>in a row</em>, which is the number that says
        /// something is wrong rather than merely slow.
        /// </summary>
        public int ConsecutiveStalledSteps { get; private set; }

        /// <summary>
        /// Whether the opponent has been quiet long enough to presume they are
        /// gone.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A <em>gap</em> — a connection dropping — is not the same thing as a
        /// <em>quit</em>. A player who leaves deliberately sends intent saying
        /// so, and the match ends on a tick both peers agree about. A phone that
        /// falls off the wifi sends nothing at all, and there is no tick to
        /// agree about because nothing happened. The honest response is to hold:
        /// the peer keeps waiting, the simulation does not advance, and this
        /// says the wait has gone on long enough to tell the player about.
        /// </para>
        /// <para>
        /// Notice this needs nothing from the transport. Silence is prolonged
        /// stalling, and stalling is already how a peer behaves when intent has
        /// not arrived — so this works identically over a socket and over the
        /// in-process link, which is what makes it testable without two phones
        /// and somebody to unplug one.
        /// </para>
        /// <para>
        /// Nothing here recovers. Reconnecting and resuming is a later concern
        /// (spec story 19); pausing and saying so is Ticket 6's honest answer,
        /// and it has the property that matters — it cannot desync, because
        /// nothing advances.
        /// </para>
        /// </remarks>
        public bool OpponentSilent
        {
            get { return ConsecutiveStalledSteps >= SilenceThresholdSteps; }
        }

        /// <summary>Steps of silence tolerated before <see cref="OpponentSilent"/>.</summary>
        public int SilenceThresholdSteps { get; set; } = DefaultSilenceThresholdSteps;

        /// <summary>
        /// Where the match is, as this peer sees it.
        /// </summary>
        /// <remarks>
        /// Derived rather than stored. A phase that were tracked separately
        /// could disagree with the simulation it is supposed to describe, and
        /// then two peers could report different phases while holding identical
        /// state — a lifecycle desync with no simulation desync underneath it,
        /// which is the sort of thing that is very hard to see. Computing it
        /// from state means it cannot drift.
        /// </remarks>
        public MatchPhase Phase
        {
            get
            {
                switch (Simulation.State.Outcome)
                {
                    case MatchOutcome.BottomWins:
                    case MatchOutcome.TopWins:
                        return MatchPhase.Complete;

                    case MatchOutcome.AbandonedByBottom:
                    case MatchOutcome.AbandonedByTop:
                        return MatchPhase.Abandoned;

                    default:
                        return _heardFromOpponent ? MatchPhase.Playing : MatchPhase.AwaitingOpponent;
                }
            }
        }

        /// <summary>Who won, or who left, once there is an answer.</summary>
        public MatchOutcome Outcome
        {
            get { return Simulation.State.Outcome; }
        }

        /// <summary>
        /// Where this player's cannon should be drawn right now, before the
        /// simulation has caught up to it.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The one place input delay is genuinely felt. Aim is continuous — a
        /// player tilts and expects the cannon to follow — so waiting for the
        /// simulation to confirm it would read as a sluggish phone. Firing is
        /// discrete and forgiving, and reloading is dead time by design, so
        /// neither needs this.
        /// </para>
        /// <para>
        /// <b>This flows one way only.</b> It is what presentation draws; it is
        /// never read back into the simulation, and it cannot be — the peer's
        /// only route into the simulation is a filed, tick-stamped input. It is
        /// clamped exactly as the simulation clamps, so the cannon is never drawn
        /// somewhere the simulation will refuse to confirm.
        /// </para>
        /// </remarks>
        public Fix64 PredictedAim { get; private set; }

        /// <summary>What the simulation has actually confirmed for this player.</summary>
        public Fix64 ConfirmedAim
        {
            get { return Simulation.State.Player(Slot).AimRadians; }
        }

        /// <summary>
        /// Stamps this peer's intent for every tick out to the delay horizon and
        /// puts it on the wire.
        /// </summary>
        public void Send()
        {
            var horizon = Tick + InputDelayTicks;

            while (_scheduledThrough <= horizon)
            {
                var input = _localInput(_scheduledThrough);

                _local.Set(_scheduledThrough, input);
                _channel.Send(new InputPacket(Slot, _scheduledThrough, input));

                PredictedAim = Fix64Math.Clamp(
                    input.AimRadians,
                    -SimulationSettings.MaxAimRadians,
                    SimulationSettings.MaxAimRadians);

                _scheduledThrough++;
            }
        }

        /// <summary>
        /// Takes whatever has arrived and advances as far as the inputs allow.
        /// </summary>
        /// <returns>How many ticks were advanced, possibly none.</returns>
        public int ReceiveAndAdvance()
        {
            while (_channel.TryReceive(out var packet))
            {
                if (packet.Slot == Slot)
                {
                    throw new InvalidOperationException(
                        "A peer received its own intent back. The link is wired to "
                        + "itself, and both peers would appear to agree no matter what.");
                }

                _remote.Set(packet.Tick, packet.Input);
                _heardFromOpponent = true;
            }

            var advanced = 0;

            while (advanced < MaxTicksPerStep && TryAdvanceOnce())
            {
                advanced++;
            }

            // A finished match is not a peer waiting on anything. Counting these
            // as stalls would make the diagnostic that says "the network is
            // struggling" climb steadily on a post-match screen, and would
            // eventually report the opponent as lost when the match is simply
            // over.
            if (Phase == MatchPhase.Complete || Phase == MatchPhase.Abandoned)
            {
                ConsecutiveStalledSteps = 0;
                return advanced;
            }

            if (advanced == 0)
            {
                StalledSteps++;
                ConsecutiveStalledSteps++;
            }
            else
            {
                ConsecutiveStalledSteps = 0;
            }

            return advanced;
        }

        private bool TryAdvanceOnce()
        {
            if (Simulation.State.Outcome != MatchOutcome.InProgress)
            {
                return false;
            }

            var tick = Tick;

            if (!_local.Has(tick) || !_remote.Has(tick))
            {
                return false;
            }

            var local = _local.Get(tick);
            var remote = _remote.Get(tick);

            Simulation.Advance(Slot == PlayerSlot.Bottom
                ? new TickInput(local, remote)
                : new TickInput(remote, local));

            return true;
        }
    }
}
