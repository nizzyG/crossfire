#nullable enable

namespace Crossfire.Sim.Lockstep
{
    /// <summary>
    /// Where a match is in its life, from one peer's point of view.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lifecycle falls into two regimes, and keeping them apart is what
    /// makes the whole thing tractable.
    /// </para>
    /// <para>
    /// <b>Before tick zero, time is wall-clock time.</b> Two phones connect and
    /// exchange opening intent at moments that have nothing to do with each
    /// other. Nothing here can be deterministic, and nothing needs to be — the
    /// only job is to get both sides holding each other's intent for tick zero.
    /// </para>
    /// <para>
    /// <b>From tick zero, time is sim time.</b> Every transition after that —
    /// a goal, a third goal, a player leaving — is a function of simulation
    /// state at a tick, which both peers compute identically because they run
    /// the same simulation over the same inputs. That is what spec story 3 means
    /// by both screens showing the same winner at the same sim tick: not that
    /// the two phones are told at the same instant, but that they are told about
    /// the same instant.
    /// </para>
    /// <para>
    /// The values are ordered by how far a match has got, and a match only ever
    /// moves forward through them.
    /// </para>
    /// </remarks>
    public enum MatchPhase
    {
        /// <summary>
        /// This peer has put its opening intent on the wire and is waiting for
        /// the opponent's.
        /// </summary>
        /// <remarks>
        /// This is where the opening exchange is paid for. The first packets
        /// take a full latency to cross whatever the input delay is — sending
        /// ahead buys time for packets already in flight, not for the first one
        /// — so a pause here is the network working correctly, not a stall to be
        /// tuned away. It is also the only moment in a match where a player
        /// should ever see a wait, which is why it belongs to the start rather
        /// than to the middle.
        /// </remarks>
        AwaitingOpponent = 0,

        /// <summary>Both sides are holding each other's intent and the match is running.</summary>
        Playing = 1,

        /// <summary>Somebody reached three goals.</summary>
        Complete = 2,

        /// <summary>Somebody left.</summary>
        Abandoned = 3,
    }
}
