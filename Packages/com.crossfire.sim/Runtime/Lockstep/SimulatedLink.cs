#nullable enable

using System;
using System.Collections.Generic;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Lockstep
{
    /// <summary>
    /// How badly the network is behaving.
    /// </summary>
    /// <remarks>
    /// Latency is expressed in steps rather than milliseconds because a step is
    /// a tick is a sixtieth of a second, and the number that matters is how it
    /// compares to the input delay. Four steps is about 65ms one way — an
    /// ordinary mobile connection. Jitter is the spread: when the range is wide,
    /// packets overtake each other, which is the case worth building for because
    /// it is the one that is easy to get wrong.
    /// </remarks>
    public readonly struct LinkProfile
    {
        public LinkProfile(int minimumLatencySteps, int maximumLatencySteps)
        {
            if (minimumLatencySteps < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minimumLatencySteps),
                    minimumLatencySteps,
                    "Latency cannot be negative; a packet does not arrive before it is sent.");
            }

            if (maximumLatencySteps < minimumLatencySteps)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximumLatencySteps),
                    maximumLatencySteps,
                    "The maximum latency cannot be below the minimum.");
            }

            MinimumLatencySteps = minimumLatencySteps;
            MaximumLatencySteps = maximumLatencySteps;
        }

        public int MinimumLatencySteps { get; }

        public int MaximumLatencySteps { get; }

        /// <summary>Delivery in the same step it was sent. The control case.</summary>
        public static LinkProfile Instant
        {
            get { return new LinkProfile(0, 0); }
        }

        /// <summary>The same delay every time — latency without jitter.</summary>
        public static LinkProfile Steady(int steps)
        {
            return new LinkProfile(steps, steps);
        }

        public bool HasJitter
        {
            get { return MaximumLatencySteps > MinimumLatencySteps; }
        }
    }

    /// <summary>
    /// An in-process link between two peers, with latency and jitter you can
    /// dial.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A real socket is Ticket 6's problem. What this is for is asking the
    /// question that matters first, and asking it reproducibly: does the match
    /// come out the same when the network misbehaves? A seeded generator picks
    /// each packet's latency, so a failure can be replayed exactly rather than
    /// chased.
    /// </para>
    /// <para>
    /// It delivers out of order when the jitter range allows, because a packet
    /// given a short delay genuinely does overtake one given a long delay, and a
    /// lockstep implementation that quietly assumed ordering would pass every
    /// test written against an ordered channel and then fail on a real network.
    /// </para>
    /// <para>
    /// The generator here decides only <em>when</em> packets arrive. It never
    /// touches the simulation, and the fact that the match is identical whatever
    /// it chooses is precisely the property being tested.
    /// </para>
    /// </remarks>
    public sealed class SimulatedLink
    {
        private readonly LinkProfile _profile;
        private readonly Endpoint _bottom;
        private readonly Endpoint _top;

        private ulong _generator;
        private long _step;

        public SimulatedLink(LinkProfile profile, ulong seed)
        {
            if (seed == 0UL)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(seed), seed, "Xorshift is degenerate at zero.");
            }

            _profile = profile;
            _generator = seed;

            // Each endpoint holds what has been sent *to* the peer that owns it.
            _bottom = new Endpoint(this);
            _top = new Endpoint(this);
        }

        /// <summary>Packets sent by either peer since the link was created.</summary>
        public int PacketsSent { get; private set; }

        /// <summary>Packets that arrived after one sent later than them.</summary>
        public int PacketsDeliveredOutOfOrder { get; private set; }

        /// <summary>The end of the link belonging to the given player.</summary>
        public IInputChannel EndpointFor(PlayerSlot slot)
        {
            return slot == PlayerSlot.Bottom ? _bottom : _top;
        }

        /// <summary>Moves network time on by one step.</summary>
        public void Advance()
        {
            _step++;
        }

        /// <summary>
        /// Cuts the link. Nothing in flight arrives and nothing sent afterwards
        /// goes anywhere.
        /// </summary>
        /// <remarks>
        /// A device dropping off wifi, modelled. It is deliberately silent
        /// rather than an error: a real drop gives no notification to anybody,
        /// which is what makes it different from a player who says they are
        /// leaving, and it is the case the peer's silence detection exists for.
        /// </remarks>
        public void Sever()
        {
            Severed = true;
            _bottom.Discard();
            _top.Discard();
        }

        /// <summary>Whether the link has been cut.</summary>
        public bool Severed { get; private set; }

        private void Dispatch(PlayerSlot sender, InputPacket packet)
        {
            if (Severed)
            {
                return;
            }

            var destination = sender == PlayerSlot.Bottom ? _top : _bottom;
            var latency = NextLatency();

            destination.Enqueue(packet, _step + latency);
            PacketsSent++;
        }

        private int NextLatency()
        {
            if (!_profile.HasJitter)
            {
                return _profile.MinimumLatencySteps;
            }

            var span = (ulong)(_profile.MaximumLatencySteps - _profile.MinimumLatencySteps + 1);

            unchecked
            {
                _generator ^= _generator >> 12;
                _generator ^= _generator << 25;
                _generator ^= _generator >> 27;

                return _profile.MinimumLatencySteps
                    + (int)((_generator * 2685821657736338717UL) % span);
            }
        }

        private void NoteOutOfOrder()
        {
            PacketsDeliveredOutOfOrder++;
        }

        /// <summary>One peer's inbox.</summary>
        private sealed class Endpoint : IInputChannel
        {
            private readonly SimulatedLink _link;
            private readonly List<Pending> _inFlight = new List<Pending>();

            private long _lastDeliveredTick = -1L;

            internal Endpoint(SimulatedLink link)
            {
                _link = link;
            }

            public void Send(InputPacket packet)
            {
                _link.Dispatch(packet.Slot, packet);
            }

            public bool TryReceive(out InputPacket packet)
            {
                for (var index = 0; index < _inFlight.Count; index++)
                {
                    if (_inFlight[index].ArrivesAtStep > _link._step)
                    {
                        continue;
                    }

                    packet = _inFlight[index].Packet;
                    _inFlight.RemoveAt(index);

                    if (packet.Tick < _lastDeliveredTick)
                    {
                        _link.NoteOutOfOrder();
                    }
                    else
                    {
                        _lastDeliveredTick = packet.Tick;
                    }

                    return true;
                }

                packet = default;
                return false;
            }

            internal void Enqueue(InputPacket packet, long arrivesAtStep)
            {
                _inFlight.Add(new Pending(packet, arrivesAtStep));
            }

            internal void Discard()
            {
                _inFlight.Clear();
            }

            private readonly struct Pending
            {
                internal Pending(InputPacket packet, long arrivesAtStep)
                {
                    Packet = packet;
                    ArrivesAtStep = arrivesAtStep;
                }

                internal InputPacket Packet { get; }

                internal long ArrivesAtStep { get; }
            }
        }
    }
}
