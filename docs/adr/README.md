# Architecture Decision Records

> Each ADR records one **hard-to-reverse, surprising-without-context, real
> trade-off** decision. Most choices are reversible and never earn an ADR. The
> discipline is sparing — rubber-stamping reversible choices is a failure mode.

Format (one file per ADR, numbered):

```
# ADR-NNNN: Title

- Status: Proposed | Accepted | Superseded by ADR-XXXX
- Date: YYYY-MM-DD
- Decider: Creative Director (with Coordinator synthesis)

## Context
Why this decision is being made, and why now.

## Decision
The choice, stated plainly.

## Consequences
What this makes easy, what it forecloses, and what we accept by choosing it.
```

## Index

- **[ADR-0001: No Overdrive endgame in v1](0001-no-overdrive-in-v1.md)** —
  Accepted 2026-07-24. Overdrive is a non-canonical Octofire addition; cut for
  v1 to keep netcode simpler and the identity faithful. It was conceived as a
  networking-stall safeguard, so it's parked behind a real problem we haven't
  hit — re-open if playtest demands.
- **[ADR-0002: Unity (C#, IL2CPP) + fixed-point hand-written sim + deterministic
  lockstep](0002-unity-fixed-point-lockstep.md)** — Accepted 2026-07-24. The
  determinism problem is a math problem, not an engine problem; fixed-point
  integer math is deterministic on every CPU. Unity chosen for mobile maturity
  (IL2CPP AOT battle-tested on iOS); Godot viable but weaker on mobile; Photon
  Quantum is a competing architecture, not a layer. Mandatory: CI desync-
  detection harness (replay inputs, assert byte-identical state hashes x86↔ARM).
- **[ADR-0003: Motion controls — tilt to aim, tap to fire, shake to reload](0003-motion-controls-tilt-tap-shake.md)** —
  Accepted 2026-07-24. The Creative Director's modern/mobile translation of the
  canonical reload economy AND the brand's chaotic 90s-commercial intensity.
  Shake-to-reload embodies the one-hand bottleneck (shaking destabilizes aim =
  reloading makes you vulnerable, by input physics not cooldown). Effort-scaled
  yield. Caveats: aim/shake signal separation is real engineering (prototype-
  first); a first-class touch-fallback scheme is mandatory for context &
  accessibility.
- **[ADR-0004: Fixed-point format is Q48.16 (revisitable on evidence)](0004-fixed-point-format-q48-16.md)** —
  Accepted 2026-07-24 (revisitable). 48 integer + 16 fractional bits in a signed
  64-bit int. Chosen for overflow headroom (±140T makes silent overflow — a
  desync source — essentially impossible at board-game scale) and Photon Quantum
  precedent (the only commercial deterministic engine ships Q48.16 at scale).
  32-bit formats (Rapture's Q20.12 lineage) rejected: weaker 2026 case for 32-bit
  than 2014. Re-open only if re-tuning the prototype's physics from floats
  reveals a precision problem Q48.16 can't represent.
- **[ADR-0005: Art strategy — procedural now, intensity pass later (Ticket 12)](0005-art-strategy-procedural-then-intensity-pass.md)** —
  Accepted 2026-07-24. v1 (Tickets 0–11) uses procedural/code-generated art
  (matches the prototype, keeps visuals deterministic-friendly, no asset
  pipeline). A dedicated art/intensity pass is Ticket 12, after the v1-proof,
  before any release framing — because the brand's core asset is the 90s-
  commercial intensity, but chasing it before netcode is proven is the beautiful-
  desync trap. Pucks (triangle + star) are canonical identity, not placeholders.
  The "who makes the art" sub-decision (procedural-minimalist / commission / AI)
  is deferred to when Ticket 12 is in range.
