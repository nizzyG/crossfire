#nullable enable

using System;
using Crossfire.Sim.Lockstep;
using Crossfire.Sim.Simulation;
using Crossfire.Sim.Tests.Simulation;

namespace Crossfire.Sim.Tests.Lockstep
{
    /// <summary>
    /// Builds two peers playing the recorded match over a link you describe.
    /// </summary>
    /// <remarks>
    /// Shared rather than written out per fixture, because the wiring is the
    /// part that must not drift: a copy that hands a peer the wrong endpoint, or
    /// the wrong slot's intent, produces a test that passes while measuring
    /// something else entirely.
    /// </remarks>
    internal static class LockstepTestSessions
    {
        private const ulong DefaultSeed = 0x9E3779B97F4A7C15UL;

        internal static LockstepSession Create(
            LinkProfile profile,
            int inputDelay,
            int maxTicksPerStep = 1,
            PlayerSlot? quitBy = null,
            long quitTick = -1L,
            ulong seed = DefaultSeed)
        {
            var tape = ScriptedMatch.Tape();
            var link = new SimulatedLink(profile, seed);

            // Beyond the recording there is nothing left to intend. Those ticks
            // are scheduled past the end of the match and never simulated.
            Func<long, PlayerInput> IntentOf(PlayerSlot slot) => tick =>
            {
                var input = tick < tape.Length ? tape[(int)tick].For(slot) : PlayerInput.Idle;

                return quitBy == slot && tick == quitTick ? input.WithQuit(true) : input;
            };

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

        internal static bool Decided(LockstepPeer peer)
        {
            return peer.Phase == MatchPhase.Complete || peer.Phase == MatchPhase.Abandoned;
        }
    }
}
