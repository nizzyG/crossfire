#nullable enable

using System;
using Crossfire.Sim.FixedPoint;

namespace Crossfire.Sim.Simulation
{
    /// <summary>
    /// What one player is doing on one tick.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the whole of what crosses the network. Lockstep exchanges intent,
    /// not outcomes: two aim angles, two flags and two small counts per tick,
    /// from which both peers derive identical physics. It is why the bandwidth
    /// is trivial and why the determinism has to be exact.
    /// </para>
    /// <para>
    /// <b>Aim is an input, not something the simulation computes.</b> The
    /// translation notes left this open — whether the simulation should turn a
    /// cannon toward a target itself — and it resolves here. The player's tilt
    /// produces an angle, the angle arrives as input, and the simulation only
    /// decides how far the cannon is allowed to swing. That keeps
    /// <c>Atan2</c> out of the deterministic path entirely, and it is what
    /// ADR-0003 describes: the phone's attitude <em>is</em> the aim.
    /// </para>
    /// </remarks>
    public readonly struct PlayerInput
    {
        public PlayerInput(Fix64 aimRadians, bool fire, int reloadYield, bool quit = false)
        {
            if (reloadYield < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(reloadYield),
                    reloadYield,
                    "A reload cannot move a negative number of balls.");
            }

            AimRadians = aimRadians;
            Fire = fire;
            ReloadYield = reloadYield;
            Quit = quit;
        }

        /// <summary>Where the player wants the cannon pointed, before clamping.</summary>
        public Fix64 AimRadians { get; }

        /// <summary>Whether the trigger is being pulled this tick.</summary>
        public bool Fire { get; }

        /// <summary>
        /// How many balls the player is scooping back into the chamber.
        /// </summary>
        /// <remarks>
        /// A count rather than a flag because reload yield scales with effort:
        /// a quick pump of the phone loads a couple, a hard sustained shake
        /// loads more (ADR-0003). How that number is arrived at from
        /// accelerometer data is the input layer's problem in Ticket 8; the
        /// simulation only sees the count, which is what keeps it testable now
        /// and unchanged then.
        /// </remarks>
        public int ReloadYield { get; }

        /// <summary>Whether the player is leaving the match this tick.</summary>
        /// <remarks>
        /// <para>
        /// Leaving deliberately is intent, and intent is exactly what lockstep
        /// carries — so it travels as an input, stamped with the tick it takes
        /// effect on, and both peers end the match on the same tick without
        /// having to agree about anything else. A quit sent as its own message
        /// would need a tick attached to be applied consistently, at which point
        /// it would be an input wearing a different name.
        /// </para>
        /// <para>
        /// This is not the same thing as a connection dropping. A player who
        /// walks away sends this; a phone that dies sends nothing at all, which
        /// is a gap in the input stream rather than a value in it. Gaps are
        /// Ticket 6's problem (spec story 19), and they need a different answer.
        /// </para>
        /// </remarks>
        public bool Quit { get; }

        public static PlayerInput Idle
        {
            get { return new PlayerInput(Fix64.Zero, false, 0); }
        }

        public PlayerInput WithAim(Fix64 aimRadians)
        {
            return new PlayerInput(aimRadians, Fire, ReloadYield, Quit);
        }

        public PlayerInput WithFire(bool fire)
        {
            return new PlayerInput(AimRadians, fire, ReloadYield, Quit);
        }

        public PlayerInput WithReload(int reloadYield)
        {
            return new PlayerInput(AimRadians, Fire, reloadYield, Quit);
        }

        public PlayerInput WithQuit(bool quit)
        {
            return new PlayerInput(AimRadians, Fire, ReloadYield, quit);
        }
    }

    /// <summary>Both players' intent for a single tick — the unit of lockstep.</summary>
    public readonly struct TickInput
    {
        public TickInput(PlayerInput bottom, PlayerInput top)
        {
            Bottom = bottom;
            Top = top;
        }

        public PlayerInput Bottom { get; }

        public PlayerInput Top { get; }

        public static TickInput Idle
        {
            get { return new TickInput(PlayerInput.Idle, PlayerInput.Idle); }
        }

        public PlayerInput For(PlayerSlot slot)
        {
            return slot == PlayerSlot.Bottom ? Bottom : Top;
        }
    }
}
