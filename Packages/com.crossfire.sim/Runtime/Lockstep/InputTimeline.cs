#nullable enable

using System;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Lockstep
{
    /// <summary>
    /// One player's inputs, filed by the tick they belong to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Lockstep sends intent stamped with the tick it applies to, not the tick
    /// it happened to arrive on, which is what lets the network be late,
    /// jittery, and out of order without changing the match. This is where that
    /// stamping is honoured: a packet is filed under its own tick number and
    /// waits there to be used.
    /// </para>
    /// <para>
    /// Deliberately an array indexed by tick rather than a dictionary. The
    /// desync design guide names dictionary enumeration as the likeliest real
    /// source of divergence in a "deterministic" C# simulation, and the way to
    /// not have that problem is to not have the dictionary. Ticks are dense and
    /// monotonic, so an array is also the simpler structure.
    /// </para>
    /// <para>
    /// It grows without bound over a match. That is acceptable here — a match is
    /// first to three goals and a tick costs a couple of dozen bytes — but a
    /// real transport running long sessions wants this bounded to a window
    /// around the current tick. Bounding it raises a question this ticket cannot
    /// answer honestly: what should happen to a packet that arrives from outside
    /// the window. That is reconnection behaviour, and it belongs with Ticket 6,
    /// which owns it.
    /// </para>
    /// </remarks>
    public sealed class InputTimeline
    {
        private const int InitialCapacity = 256;

        private PlayerInput[] _inputs = new PlayerInput[InitialCapacity];
        private bool[] _present = new bool[InitialCapacity];

        public bool Has(long tick)
        {
            if (tick < 0L || tick >= _present.Length)
            {
                return false;
            }

            return _present[(int)tick];
        }

        /// <summary>
        /// Files an input against its tick.
        /// </summary>
        /// <remarks>
        /// Filing the same tick twice with different intent would mean the two
        /// peers could disagree about what a player did, which is a desync
        /// dressed up as a duplicate packet. A repeat of identical intent is
        /// harmless and expected — transports retry.
        /// </remarks>
        public void Set(long tick, PlayerInput input)
        {
            if (tick < 0L)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tick), tick, "Ticks are not negative.");
            }

            EnsureCapacity(tick);

            var index = (int)tick;

            if (_present[index] && !SameIntent(_inputs[index], input))
            {
                throw new InvalidOperationException(
                    "Tick " + tick + " already holds a different input. Two peers "
                    + "disagreeing about what a player did is a desync, not a duplicate.");
            }

            _inputs[index] = input;
            _present[index] = true;
        }

        public PlayerInput Get(long tick)
        {
            if (!Has(tick))
            {
                throw new InvalidOperationException(
                    "No input is on file for tick " + tick + ". A peer must stall "
                    + "until one arrives rather than guess — guessing is what "
                    + "rollback netcode does, and this is not that.");
            }

            return _inputs[(int)tick];
        }

        private static bool SameIntent(PlayerInput left, PlayerInput right)
        {
            return left.AimRadians == right.AimRadians
                && left.Fire == right.Fire
                && left.ReloadYield == right.ReloadYield
                && left.Quit == right.Quit;
        }

        private void EnsureCapacity(long tick)
        {
            if (tick < _inputs.Length)
            {
                return;
            }

            var capacity = _inputs.Length;

            while (capacity <= tick)
            {
                capacity *= 2;
            }

            Array.Resize(ref _inputs, capacity);
            Array.Resize(ref _present, capacity);
        }
    }
}
