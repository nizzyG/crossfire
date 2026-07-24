# Crossfire v1 — Specification

> The destination. This describes what v1 *is* when it's done — the shape of the
> thing, the behaviors it must support, the decisions already settled, and what
> it deliberately is not. The tickets (`docs/tickets.md`) describe *how to get
> there*; this describes *where we're going*.
>
> Authored during the founding grill, 2026-07-24. Built on the canon
> (`CONTEXT.md`) and the four ADRs. Inherits the Coordinator's disciplines.

---

## Problem statement

Crossfire is a 1971 real-time dexterity tabletop game — two cannons firing steel
balls at pucks, first to 3 goals, no turns — whose brand asset is *chaotic
intensity* (the 90s TV commercial) more than its rules. It has never existed as a
faithful, playable *online* experience. The hard problem is not the game design
(it's settled, 50+ years old) but the **translation**: making a real-time physics
simulation stay consistent and responsive between two players on mobile networks,
while capturing the kinetic feel of the original through the phone itself.

v1 exists to **retire the core risk**: to prove that a faithful Crossfire match
can actually be played end-to-end, online, between two phones, with both screens
agreeing on the final state, using motion controls that embody the original's
reload-under-fire tension. Everything in v1 serves that proof. Everything not
serving it is out of scope.

## Solution (high-level shape)

A **Unity (C#, IL2CPP)** mobile game for **iOS and Android**, built around a
**hand-written fixed-point 2D physics simulation** synchronized by **deterministic
lockstep** over a reliable-ordered input channel. The simulation is strictly
separated from presentation — the fixed-point authoritative sim runs on a fixed
timestep; the float-space rendering/particles/UI read from it but never feed it.

**Controls (primary): motion.** Tilt to aim (gyroscope), tap to fire, shake to
reload (accelerometer, effort-scaled yield). A **first-class touch-fallback
scheme** is built in parallel for accessibility and physical context (transit,
bed, motor limits).

**Match:** two players, real-time, simultaneous, no turns. First to 3 goals
wins. Finite ammo economy (20 balls/player), self-recycling via the board, manual
reload. No Overdrive, no rating, no account system, no broad matchmaking — v1
connects two specific players (e.g., a friend via a code or local network).

---

## User stories

Each is independently checkable. Numbered.

### Match lifecycle
1. As a player, I can start a match against a specific opponent (via a connect
   code or local network), so that two phones play each other directly.
2. As a player, once both players are connected, the match begins simultaneously
   for both with a shared "Go" (sim starts from identical initial state).
3. As a player, the match ends the instant one player scores their 3rd goal, and
   both screens show the same winner at the same sim tick.
4. As a player, I can quit / disconnect and the match terminates cleanly.

### Aiming & firing
5. As a player, I tilt my phone to aim my fixed cannon left/right, and the cannon
   responds continuously to my tilt (gyroscope), with a dead-zone so resting
   tremor doesn't move it.
6. As a player, I tap to fire one steel ball from my cannon toward where it's
   aimed.
7. As a player, my local aim feels responsive — my cannon follows my tilt with
   perceptible immediacy, even though the authoritative sim confirms my inputs
   over the network (local prediction for aim).

### Ammo & reload
8. As a player, I begin each match with 20 balls and cannot fire more than I have
   loaded.
9. As a player, fired balls are returned to my side by the board's shape and sit
   in my goal area until I reload them.
10. As a player, I shake my phone to reload: a quick pump loads a couple balls, an
    extended shake loads more — reload yield scales with shake effort.
11. As a player, shaking to reload destabilizes my aim (the conflict is the
    mechanic — reloading makes me vulnerable, mirroring the tabletop's one-hand
    bottleneck).
12. As a player, I can run out of fireable balls in my chamber if I fire faster
    than I reload (the dry state is reachable — the economy has teeth).

### Pucks & scoring
13. As a player, two pucks (triangle + star) are in play; knocking either into my
    opponent's goal scores one goal for me.
14. As a player, when a puck enters a goal, it is removed from play and both
    screens register the score at the same sim tick.
15. As a player, puck-projectile and puck-puck collisions transfer momentum
    believably — pucks spin, roll, and ricochet (the physics *feel* like the
    original, even though the math is fixed-point).

### Determinism & fairness
16. As a developer, both phones run identical simulations from identical input
    streams — the authoritative sim is byte-for-byte deterministic across iOS and
    Android (verified, not assumed — see testing decisions).
17. As a player, I never experience a desync: what I see matches what my opponent
    sees, because there is no "my physics vs. your physics" — one sim, one truth.

### Controls fallback
18. As a player who can't or won't use motion controls, I can switch to a
    first-class touch scheme (on-screen aim + fire + reload) that is fully
    playable — not a buried setting.

### Disconnection & robustness
19. As a player, if my network drops briefly, the match either tolerates the gap
    (input delay absorbs it) or pauses/reconnects deterministically — it does not
    silently desync.

---

## Implementation decisions (settled — do not relitigate)

These are the ADRs, summarized. Full reasoning in each ADR.

- **ADR-0001 — No Overdrive.** v1 ends flat at 3 goals. No escalation phase. The
  idea is parked (it was conceived as a network-stall safeguard) — re-open only
  if playtest proves stalls are a real problem.
- **ADR-0002 — Unity (C#, IL2CPP) + fixed-point hand-written sim + deterministic
  lockstep.** Fixed-point integer math = deterministic on every CPU (sidesteps
  the unsolvable cross-platform float-FMA problem). Unity for mobile maturity.
  Sim/presentation separation is a designed boundary. **Mandatory:** CI
  desync-detection harness.
- **ADR-0003 — Motion controls: tilt / tap / shake.** Primary scheme. Touch-
  fallback mandatory, built in parallel. Aim/shake signal separation is a
  prototype-first engineering problem.

Additional settled decisions (from the grill):
- **Fixed-point sim, float presentation.** The seam between them is explicit;
  only the sim must be deterministic.
- **No engine physics bodies.** The sim is hand-written (circle-circle,
  circle-polygon collision, explicit response). Unity's physics is for
  presentation only, or not used at all.
- **Target: iOS + Android, both from v1.** Cross-platform determinism in scope
  from day one (retrofitting it later is the trap).
- **The prototype ("Octofire Arena", Godot) is a reference teacher.** Its design
  and architecture insight carry forward; its GDScript/Godot code is a port
  target, rewritten in C#/fixed-point. Do not import the code; consult it.
- **Nakama is not presumed.** Backend/transport is a separate, later decision.
  v1's "connect two players" can use the simplest thing that works (a minimal
  relay / local network) — the relay architecture is out of scope for *proving*
  the core.

## Testing decisions (the seams — what "done" looks like)

- **Seam 1 — the deterministic sim, headless.** The sim is testable in isolation,
  headless, on a fixed timestep. Feed it a recorded input stream; assert the
  resulting state. This is the deepest, most stable seam — it must work before
  anything touches the network or a screen.
- **Seam 2 — cross-platform determinism (the CI harness, mandatory).** Replay a
  recorded input stream through the sim on (a) an x86 host and (b) an ARM
  device/emulator; assert byte-identical state hashes at every tick. This is the
  single most important test in the project — it's how we *know* we're
  deterministic. A single stray `float` in the hot path fails it. Build it early,
  not late.
- **Seam 3 — lockstep with two local instances.** Run two sim instances locally,
  exchange inputs over an in-process channel with simulated latency/jitter, and
  assert both arrive at identical state. Tests the lockstep plumbing without real
  networks.
- **Seam 4 — motion-control feel.** Tilt/tap/shake interaction is verified by
  playtest (human feel), not unit test. The aim/shake signal separation has an
  automated component (does a shake register as reload without moving the aim
  past the dead-zone?) but the *feel* is a judgment call.
- **Definition of done for v1:** two real phones (iOS + Android, mixed) play a
  full match — connect, play, score 3 goals, agree on the winner — over a real
  network, with motion controls, without desync. That's the proof.

## Out of scope (v1 deliberately does NOT cover)

- **Overdrive / any endgame escalation** (ADR-0001).
- **Rating / Elo / leaderboards.**
- **Account system / login / profiles.**
- **Broad matchmaking** (random opponents). v1 connects two *specific* players.
- **Rich menus / progression / cosmetics.** Minimal lobby only.
- **Backend/relay architecture beyond "simplest thing that connects two
  players."** Real relay/TURN/NAT-traversal design is a later decision.
- **Single-player vs. bot.** The prototype has a bot; v1 is 2-player online. (A
  bot could return as a practice mode later — not v1.)
- **Spectator mode, replays-UI, sharing.** (The sim's determinism *enables*
  replays later, but a replay UI is not v1.)
- **Art / visual intensity beyond a functional procedural baseline.** v1 uses
  code-generated "programmer art" *intentionally* (ADR-0005) — it is the sequenced
  plan, not a dropped ball. The dedicated art/intensity pass that chases the 90s-
  commercial chaos is **Ticket 12, post-v1**, because chasing art before the
  netcode is proven is the beautiful-desync trap. Pucks (triangle + star) remain
  canonical identity throughout, just visually baseline in v1.

## Further notes

- **The cousin onboarding lens.** A cousin may join this project. The artifact
  quality *is* the onboarding — this spec, `CONTEXT.md`, the ADRs, and
  `AGENTS.md` should let someone arriving cold understand the project and
  contribute. Write for the next reader.
- **Risk register.** The trinity of risk: (1) cross-platform determinism, (2)
  lockstep feel under real mobile latency, (3) motion-control aim/shake
  separation. v1's whole job is to retire these three. If any proves unsolvable,
  that's the signal to revisit Photon Quantum (ADR-0002's fallback) or scope.
- **Absorption premise.** This spec is a carrier wave — a sharper spec is a
  deeper absorption. It will be punched up as understanding deepens;
  Saint-Exupéry's razor applies (cut until only gold remains).
