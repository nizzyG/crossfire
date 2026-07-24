# ADR-0004: Fixed-point format is Q48.16 (revisitable on evidence)

- **Status:** Accepted (revisitable on tuning evidence)
- **Date:** 2026-07-24
- **Decider:** Creative Director (with Coordinator synthesis)

## Context

ADR-0002 committed the project to a hand-written **fixed-point** simulation for
cross-platform determinism. The fixed-point **format** — how many integer bits,
how many fractional bits — was deliberately left open as a "settle at the ticket"
decision (Ticket 1). This ADR retires it now, before the math library is written,
because the format is hard to reverse: changing it later means re-tuning every
constant in the sim, and a wrong choice can introduce a whole class of desync
risk at the source.

## Decision

**Q48.16** — 48 integer bits, 16 fractional bits, in a signed 64-bit integer.

Revisitable: if re-tuning the prototype's physics (ported from floats) reveals a
precision problem that Q48.16 can't represent cleanly, re-open this ADR with the
evidence and pick a different format. Decided now, re-openable on evidence — the
same shape as ADR-0001 (Overdrive).

## Reasoning

The single property this project cannot afford is **silent overflow in the
deterministic sim.** A silent overflow is a desync source that Ticket 3's harness
catches only *after* state is corrupted — and only on the platform where the
overflow happens to occur. Q48.16 makes overflow essentially impossible for
board-game-scale physics:

- **Range:** 48 integer bits → ±140 trillion. A Crossfire board is ~30 units
  across with velocities in the tens. There is no realistic impulse or
  accumulation that overflows this. The headroom removes a whole class of desync
  risk at the source.
- **Precision:** 16 fractional bits → ~4–5 decimal places of sub-unit precision.
  Smooth sub-pixel physics without per-constant tuning. More than the sim likely
  needs, which is harmless.
- **Precedent — Photon Quantum.** The only commercial deterministic multiplayer
  engine uses Q48.16, described as "a good balance between precision and
  performance, with a bias towards the latter." They ship it at scale (e.g.,
  *Stumble Guys*). Following proven success on this architecture beats theorizing.
- **Cost is negligible on target hardware.** 64-bit integer math is native on the
  ARM64 / Apple-Silicon / Snapdragon targets we ship to. The 32-bit formats
  (Rapture's Q20.12 lineage) were partly a 2014-era mobile performance choice;
  that constraint is weaker now.

## Alternatives considered

- **Q24.8 / Q20.12 (32-bit, Rapture lineage).** Faster, less memory. Range is
  constrained (Q24.8 tops out at ±8M; Q20.12 at ±500K) — *probably* enough for
  Crossfire, but the kind of thing that bites silently when a future mechanic
  adds a large impulse. Rapture shipped it for a similar domain, so it's proven —
  but the 2026 performance case for 32-bit is weaker than 2014's was. Rejected in
  favor of Q48.16's overflow headroom.
- **Custom format.** Maximum control, maximum cost. Only earns its keep if
  neither standard fits — premature here.

## Consequences

- **The entire sim uses signed 64-bit integers with a 16-bit fractional part.**
  Every position, velocity, acceleration, restitution, friction, and trig result
  is a Q48.16 value. No floats in the deterministic hot path (already mandated by
  ADR-0002's discipline; this makes it concrete).
- **Constants ported from the float prototype must be re-expressed in Q48.16.**
  E.g., a restitution of 0.82 becomes a fixed-point constant. This is the
  translation work where a precision problem would surface — hence revisitable.
- **The "no floats in this module" guard (Ticket 1) enforces the boundary.** A
  CI step fails the build if `float`/`double` appears in the fixed-point module.
- **If re-tuning reveals a problem,** the re-open path is: file the evidence
  (which constant, what precision failure), pick a new format, update this ADR
  as Superseded. Don't silently switch formats mid-build — the format is a
  cross-cutting invariant.

## What this resolves

The open "fixed-point precision/format" question (ADR-0002's open sub-questions,
Ticket 1's "decide fixed-point format" line) is now **decided: Q48.16.** Removed
from the open list.
