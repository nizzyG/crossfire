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
