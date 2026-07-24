# Lockstep feel — what "good" means for Crossfire (Ticket 4)

> Light prep, not a design guide. Ticket 4's failures are *visible* — a laggy
> game feels laggy in playtest — so the Senior Codesmith can find them by feel
> rather than by reasoning. This note surfaces one Crossfire-specific insight
> worth not having to rediscover, then gets out of the way.

## The insight: the reload rhythm hides latency for free

Most lockstep games (RTS unit commands, fighting-game inputs) have to hide
input delay on *every* player action — every click, every frame of movement.
That's brutal, because input delay is the core cost of lockstep, and there's no
place to absorb it.

**Crossfire is different, and the difference is the reload economy.** Per
ADR-0001/ADR-0003 and the canon, you are *never firing every frame* — you fire a
burst, then you reload (shake the phone), then you fire again. The reload gaps
are dead time from the input-delay perspective: a few ticks of latency absorbed
during a reload is invisible, because nothing the player is doing during that
window is input-critical. The canonical one-hand bottleneck (the thing motion
controls embody) is, almost for free, the project's latency buffer.

This means:

- **Aim is the input where delay is felt most.** Aim is *continuous* — the player
  tilts and expects the cannon to track. This is where local prediction (ADR-0002)
  earns its keep: show local aim immediately, reconcile to the authoritative sim.
  The aim angle arrives in the input stream (Ticket 2 settled aim-as-input), so
  local prediction is showing the player's own tilt before the sim confirms it —
  cheap, because the local aim and the authoritative aim can't disagree for long.
- **Fire is discrete and forgivable.** A tap registering one or two ticks late is
  barely perceptible against a real-time physics sim where the ball's trajectory
  plays out over many ticks anyway. Don't over-tune fire latency.
- **Reload is the place latency is *invisible*.** Effort-scaled shake reloads take
  real time by design; network latency inside that window is free.

## What this means for input-delay tuning

The tunable input-delay buffer (the "wait N ticks for both peers' inputs before
advancing the sim") should be sized to the *worst reasonable* mobile latency, but
the player's *perception* of that delay is mediated by where it lands:

- A delay that hits during aim → feels like sluggish tilt. Bad. This is the one
  to spend local-prediction budget on.
- A delay that hits during a reload gap → invisible.
- A delay that hits on a fire → barely noticeable.

So the tuning goal isn't "minimize delay everywhere" (the classic lockstep trap
that makes games feel heavy). It's "minimize *perceived* delay," and Crossfire's
rhythm gives generous room on two of the three input types. The playtest signal
to watch: does the cannon track the tilt responsively? If yes, the delay is
acceptable, even if it's larger than a twitch-game could tolerate.

## The one thing to build for, even though it's Ticket 6's problem

Real network latency (Ticket 6) will include jitter and occasional gaps, not just
steady delay. The input-delay buffer in Ticket 4 should be designed to *tolerate*
jitter (absorb a late packet by holding a tick), not just steady delay — because
retrofitting jitter tolerance later is harder than building it in now. But the
*reconnect/pause-on-gap* logic is Ticket 6's scope (spec story 19); don't build it
in Ticket 4. Just don't build the buffer in a way that *precludes* it.

## What "done" looks like for feel

Ticket 4's definition of done (two local instances, simulated latency/jitter,
zero divergence) is a *determinism* bar, already met by the keystone for the sim
itself. The *feel* bar is separate and softer: at a representative input-delay
value (say, 2–4 ticks), does the aim still track responsively in a headless
logged replay? That's a judgment call, verified in playtest once there's a screen
(Ticket 7+). Don't over-invest in feel-tuning in Ticket 4 — get the plumbing
working and *roughly* responsive, defer fine feel to when there's presentation.

The keystone proved the math. Tickets 4–6 are where the math meets the network
and the network meets the thumb. Feel is re-earned in playtest; don't try to
prove it headless.
