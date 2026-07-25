#nullable enable

using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Lockstep
{
    /// <summary>
    /// One player's intent for one tick, as it travels between peers.
    /// </summary>
    /// <remarks>
    /// The entire payload of the network layer. Two aim angles, two flags and
    /// two small counts per tick is all lockstep ever sends, which is why the
    /// bandwidth is negligible and why the determinism has to be exact — there
    /// is no state being reconciled, only intent being replayed.
    /// </remarks>
    public readonly struct InputPacket
    {
        public InputPacket(PlayerSlot slot, long tick, PlayerInput input)
        {
            Slot = slot;
            Tick = tick;
            Input = input;
        }

        /// <summary>Which player's intent this is.</summary>
        public PlayerSlot Slot { get; }

        /// <summary>
        /// The tick this applies to — not the tick it was sent on.
        /// </summary>
        /// <remarks>
        /// The stamp is what makes the network's behaviour irrelevant to the
        /// match. A packet that arrives late, early, or out of order still lands
        /// on the tick it was always meant for.
        /// </remarks>
        public long Tick { get; }

        public PlayerInput Input { get; }
    }

    /// <summary>
    /// One peer's end of the link to the other.
    /// </summary>
    /// <remarks>
    /// The seam Ticket 6 replaces. Everything above this interface — the
    /// scheduling, the gate, the stalling — is transport-agnostic and will not
    /// change when a real socket appears beneath it. Keeping the simulated link
    /// alongside the real one afterwards is worth doing: a reproducible channel
    /// with dial-able latency is how a networking regression gets diagnosed
    /// without a phone in each hand.
    /// </remarks>
    public interface IInputChannel
    {
        /// <summary>Sends this peer's intent to the other.</summary>
        void Send(InputPacket packet);

        /// <summary>
        /// Takes the next packet that has arrived, if any.
        /// </summary>
        /// <returns>False when nothing has arrived yet.</returns>
        bool TryReceive(out InputPacket packet);
    }
}
