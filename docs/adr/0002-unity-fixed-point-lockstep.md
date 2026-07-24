# ADR-0002: Unity (C#, IL2CPP) with a fixed-point hand-written sim, deterministic lockstep

- **Status:** Accepted
- **Date:** 2026-07-24
- **Decider:** Creative Director (with Coordinator synthesis)

## Context

This is a netcode-first real-time deterministic physics multiplayer game for
**both iOS and Android from v1** (ADR-grade constraint; see CONTEXT.md North
Star). The plan is deterministic lockstep: each peer runs an identical
simulation from a shared input stream, so both phones must compute byte-for-byte
identical physics.

The prototype ("Octofire Arena", Godot) already established the right
foundation: a *hand-written* deterministic 2D sim (`match_simulation.gd`),
position/velocity integration with explicit collision response — deliberately
NOT an engine physics-body system. That separation of sim from presentation is
the prerequisite for lockstep, and it carries forward.

## Decision

**Engine: Unity (C#, IL2CPP).** **Simulation: hand-written in fixed-point
(integer) math.** **Netcode: deterministic lockstep over a reliable-ordered input
channel**, with a tunable input-delay buffer and local prediction for aim feel.

## Reasoning

The load-bearing insight from the research: **the determinism problem is a math
problem, not an engine problem.**

- Cross-platform float determinism on mobile is effectively unsolvable in
  practice. FMA (fused multiply-add) contraction breaks byte-exactness between
  iOS (Apple Silicon) and Android (Snapdragon/Exynos) on ARM — the compiler
  decides whether to emit FMA, and the result rounds differently. Add
  transcendental functions (sin/cos in collision normals, undefined precisely by
  IEEE) and per-vendor denormal/FTZ handling, and you're on a treadmill of
  compiler-flag policing across two toolchains.
- **Integer/fixed-point arithmetic is deterministic on every CPU by
  construction.** No rounding, no FMA, no FTZ. If the hot sim path is
  fixed-point, the entire cross-platform float problem evaporates. iOS and
  Android agree bit-for-bit.
- This is not theory. The closest real-world analogue — *Rapture: World
  Conquest*, a shipped mobile lockstep RTS on iOS + Android — abandoned floats
  mid-project ("Achieving flexible cross platform play like this just would not
  have been possible with floating point maths") and rewrote in fixed-point.
  Following documented success on this exact architecture and these exact
  platforms beats theorizing.

Given the sim is fixed-point (engine-agnostic determinism), engine selection
reduces to: which engine lets us write and ship a fixed-point sim to mobile most
reliably? **Unity wins on mobile maturity** — IL2CPP AOT is mandatory and battle-
tested on iOS across thousands of titles, with the strongest build pipeline,
App Store/Play readiness, and mid-range ARM performance — **and inherits none of
its float weakness** once the sim is fixed-point. The C# fixed-point ecosystem
(FixedMathSharp, FixedMath.Net) makes fixed-point idiomatic, not a crusade.

## Alternatives considered

- **Godot (GDExtension/C++).** Viable — control compiler flags
  (`-ffp-contract=off`), write fixed-point natively, full determinism control.
  Rejected because: (a) weaker iOS mobile maturity than Unity; (b) once you're
  writing a C++ native module with your own fixed-point math you've taken on
  nearly all the determinism engineering burden yourself regardless of engine,
  so you might as well be in the engine with the more proven mobile pipeline.
  The right pick only if there's a strong values/operational reason to avoid
  Unity. The Creative Director noted a preference to "escape the big players"
  but accepted Unity on the merits of shipping risk.
- **Photon Quantum (buy-don't-build).** A commercial deterministic ECS with
  predict-rollback and managed relay (powers *Stumble Guys*, ships iOS/Android).
  Rejected as a *competing architecture*, not a layer: Quantum is a full
  deterministic ECS that would replace the hand-written sim, plus depends on
  Photon Cloud. The plan is hand-written; Quantum is the fallback if that proves
  too costly. Pick one consciously — don't drift into it by default.
- **Flutter / Flame.** Wrong tool class — no determinism story, weak game
  maturity, documented App Store friction. Out.

## Consequences

- **What this makes easy:** perfect consistency by construction (lockstep peers
  run identical sims → no desync to reconcile, only input delay to manage);
  trivial bandwidth (2 players, handful of inputs/tick); a clean competitive-
  game property ("the puck was in the same place on both screens, provably").
- **What this forecloses:** any float math in the deterministic hot path.
  Fixed-point is unforgiving — one stray `float` or `Mathf.Sin` reintroduces the
  cross-arch desync risk. The entire sim (positions, velocities, collision
  response, restitution, friction) must be fixed-point.
- **What we accept:** the reload-on-touch translation, the feel of the cannons,
  and all *presentation* (rendering, particles, camera, UI) remain in floats /
  engine space — they're not part of the deterministic sim and are free to use
  normal Unity math. The seam between the fixed-point sim and the float
  presentation is a designed boundary, not an accident.
- **Mandatory engineering discipline (non-negotiable):** a CI desync-detection
  harness — replay recorded input streams through the sim and assert byte-
  identical state hashes between an x86 host and an ARM device/emulator. This is
  how we *know* we're deterministic instead of hoping. The Rapture team enforced
  it with a floating-point-inexact hardware exception; our equivalent is the
  replay-hash CI step. Not optional.
- **The prototype is a reference, not a base.** Its *design* (the game) and its
  *architecture insight* (sim/presentation separation) carry over. Its *code*
  (GDScript, Godot) does not — it's a port target, rewritten in C#/fixed-point.
- **Nakama (the prototype's backend) is not presumed.** Lockstep over a reliable
  input channel can run over a minimal relay; the backend choice is a separate,
  later decision (matchmaking, accounts, relay vs P2P/TURN). Left open.

## Open questions this creates

- Fixed-point precision/format (Q48.16 like Photon, Q20.12 like Rapture, or
  custom) — a sim-design decision, settled when the sim is written.
- Lockstep input-delay tuning vs. local aim prediction — a feel/tuning decision,
  settled in playtest.
- Transport/relay architecture for mobile NAT — open until we have a network to
  test on.
