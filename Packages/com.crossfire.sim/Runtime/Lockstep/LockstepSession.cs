#nullable enable

using System;
using Crossfire.Sim.Simulation;

namespace Crossfire.Sim.Lockstep
{
    /// <summary>
    /// Two peers and the link between them, driven step by step.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A step is one frame on both phones. Both peers put their intent on the
    /// wire before either reads what arrived, so neither gains an advantage from
    /// being driven first — the alternative would make the match depend on the
    /// order of two lines in this file, which is exactly the kind of dependence
    /// the keystone exists to forbid.
    /// </para>
    /// <para>
    /// This drives both sides of a match in one process, which no real
    /// deployment does. It stays useful anyway: it is how a networking change is
    /// tested against reproducible latency without two phones and a person to
    /// hold each one.
    /// </para>
    /// </remarks>
    public sealed class LockstepSession
    {
        /// <param name="link">
        /// The simulated link, when there is one. A real transport has no clock
        /// to advance — the network keeps its own time — so this is null there.
        /// </param>
        /// <remarks>
        /// Requiring a <see cref="SimulatedLink"/> unconditionally was wrong:
        /// peers on sockets had to be handed one purely to be ignored, which is
        /// a signature lying about what the type needs. If a third kind of
        /// transport ever needs stepping, that is the moment to introduce a
        /// clock abstraction rather than now, on one example.
        /// </remarks>
        public LockstepSession(LockstepPeer bottom, LockstepPeer top, SimulatedLink? link = null)
        {
            if (bottom == null)
            {
                throw new ArgumentNullException(nameof(bottom));
            }

            if (top == null)
            {
                throw new ArgumentNullException(nameof(top));
            }

            if (bottom.Slot == top.Slot)
            {
                throw new ArgumentException(
                    "Both peers were given the same slot; they would be playing themselves.",
                    nameof(top));
            }

            Bottom = bottom;
            Top = top;
            Link = link;
        }

        public LockstepPeer Bottom { get; }

        public LockstepPeer Top { get; }

        public SimulatedLink? Link { get; }

        /// <summary>Steps driven since the match began.</summary>
        public long Steps { get; private set; }

        /// <summary>The tick both peers have reached — the match's real progress.</summary>
        public long AgreedTick
        {
            get { return Math.Min(Bottom.Tick, Top.Tick); }
        }

        /// <summary>Drives one frame on both phones.</summary>
        public void Step()
        {
            Bottom.Send();
            Top.Send();

            Bottom.ReceiveAndAdvance();
            Top.ReceiveAndAdvance();

            // Only a simulated link has a clock here to advance; a socket's
            // time passes on its own.
            Link?.Advance();

            Steps++;
        }

        /// <summary>
        /// Drives the match until both peers have reached the given tick.
        /// </summary>
        /// <param name="stepBudget">
        /// How many steps to allow before giving up.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// The budget ran out. Either the latency is far beyond what the input
        /// delay can absorb, or a peer is waiting on intent that will never
        /// arrive — a deadlock, which must be reported rather than waited on.
        /// </exception>
        public void RunUntilTick(long targetTick, int stepBudget)
        {
            if (stepBudget <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(stepBudget), stepBudget, "A session needs at least one step.");
            }

            var spent = 0;

            while (AgreedTick < targetTick)
            {
                if (spent >= stepBudget)
                {
                    throw new InvalidOperationException(
                        "The session used its whole budget of " + stepBudget
                        + " steps and only reached tick " + AgreedTick + " of " + targetTick
                        + " (bottom at " + Bottom.Tick + ", top at " + Top.Tick
                        + "; stalled steps: " + Bottom.StalledSteps + " and " + Top.StalledSteps
                        + "). Either the latency exceeds what the input delay absorbs, "
                        + "or a peer is waiting on intent that is never coming.");
                }

                Step();
                spent++;
            }
        }
    }
}
