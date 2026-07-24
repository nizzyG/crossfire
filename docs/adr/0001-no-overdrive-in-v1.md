# ADR-0001: No Overdrive endgame in v1

- **Status:** Accepted
- **Date:** 2026-07-24
- **Decider:** Creative Director (with Coordinator synthesis)

## Context

Octofire Arena (the prototype clone) includes an "Overdrive" endgame: after
~180 seconds of match time, the dome's inward gravity ramps up and puck
friction ramps toward zero, forcing convergence. It is a genuine mechanical
escalation phase.

The canonical tabletop Crossfire has **no escalation mechanic.** No clock ships
in the box; no device escalates anything; the object is simply first to 3 goals,
flat. Overdrive is therefore a non-canonical addition, not a translation of any
real system.

During the founding grill, the Creative Director clarified Overdrive's actual
origin: *"I was considering it as a way to mitigate networking issues, but
that's for much later."* It was conceived as a **networking-stall safeguard**,
not a design feature — a backstop against matches that drag when latency or
desync makes natural scoring grind. That reframes it: not a discarded invention,
but an idea parked behind a real problem we have not yet encountered.

## Decision

**Do not implement Overdrive in v1.** The v1 game ends the way the tabletop does:
flat, at first to 3 goals, with no escalation phase.

## Consequences

- **What this makes easy:** no escalating physics parameters to synchronize
  across the network (the hardest layer stays simpler); a cleaner, more
  faithful identity ("Crossfire, faithfully, for online play"); one fewer
  balancing axis to tune before ship.
- **What this forecloses (for now):** a built-in answer to matches that stall
  under network conditions. We accept that v1 has no engineered backstop.
- **What we accept by choosing it:** if networking-induced stalls turn out to be
  a real problem in playtest, Overdrive (or some other convergence mechanic)
  becomes a legitimate v2 proposal — backed by data, not assumption. The idea is
  parked, not killed. Re-open via a new ADR if playtest evidence demands it.
- **Netcode implication:** the simulation stays time-invariant in its rules —
  gravity, friction, restitution are constants for a match. This is friendlier
  to deterministic lockstep / replay, should we go that route (see: netcode,
  still open).
