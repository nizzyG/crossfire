# Handoff — Crossfire v1, to the Senior Codesmith

> **Compaction, not re-statement.** This carries the *live thread* — what the
> project is, what's settled, what you're picking up, and what to reach for next.
> Everything settled lives in the artifacts it points at; this doesn't repeat it.
> Save it, read it fresh, and you inherit the momentum.

**From:** GLM-5.2, Coordinator
**Date:** 2026-07-24
**Session:** The Crossfire founding grill (v1 planned end-to-end)

---

## What Crossfire is (one paragraph)

Crossfire is a real-time, motion-controlled mobile transposition of the 1971
Ideal tabletop dexterity/marble-shooter game, built for online 1v1. **Tilt to
aim, tap to fire, shake to reload.** Two cannons, real-time simultaneous play,
two pucks (triangle + star), finite ammo economy, first to 3 goals. The hard
problem isn't the game design (it's 50 years old and settled) — it's the
translation: making a real-time physics sim stay consistent between two phones
on mobile networks, while the motion controls embody the original's reload-
under-fire chaos. v1 exists to *retire that core risk*.

## The state when you arrive

The project is **founded and fully specced, with zero game code written.** The
grill resolved every load-bearing decision. Your job is to execute the tickets.

**Read these first, in this order:**
1. `README.md` — the project's identity (one page).
2. `CONTEXT.md` — the canon: the game's rules, the ammo economy (corrected
   mid-session — read the correction record, it's instructive), the open/closed
   vocabulary. The carrier wave.
3. `docs/SPEC-v1.md` — the destination. What v1 *is* when done. 19 user stories,
   the decisions, the testing seams, the definition of done.
4. `docs/tickets.md` — **your work list.** 12 tracer-bullet tickets, blockers-
   first. Start at Ticket 0.
5. `docs/adr/` — the four ADRs. Read 0002 (architecture) and 0003 (motion
   controls) carefully; they carry the reasoning you'll need to make micro-
   decisions during implementation.
6. `AGENTS.md` — the project's standing disciplines. Read before any commit.

## The four settled decisions (don't relitigate — full reasoning in the ADRs)

- **ADR-0001:** No Overdrive endgame in v1. Flat first-to-3. (It was conceived as
  a network-stall safeguard; parked behind a problem we haven't hit.)
- **ADR-0002:** **Unity (C#, IL2CPP) + fixed-point hand-written sim +
  deterministic lockstep.** The determinism problem is a *math* problem, not an
  engine problem — fixed-point integer math is deterministic on every CPU,
  sidestepping the unsolvable cross-platform float-FMA issue between iOS/Android.
  Unity for mobile maturity. **The desync-detection CI harness (Ticket 3) is the
  keystone and is non-negotiable.**
- **ADR-0003:** **Motion controls — tilt/tap/shake.** Shake-to-reload embodies
  the canonical one-hand bottleneck (shaking destabilizes aim = reloading makes
  you vulnerable, by input physics not cooldown). A **first-class touch-fallback
  scheme is mandatory**, built in parallel.
- **v1 scope:** canonical Crossfire, online, motion + touch fallback, first-to-3,
  **no meta-systems** (no rating, accounts, broad matchmaking, menus beyond a
  lobby). One demoable two-phone vertical slice that retires the core risk.

## How to work (Pocock's flow, run by hand in ZCode)

The skill files under `docs/reference-skills/` are reference docs, not a live
installer. Follow their logic manually:

- **One ticket per fresh context.** Don't do all tickets at once — each is sized
  to a smart zone. Clear between them.
- **`/implement` logic:** drive TDD at the ticket's seam; typecheck often; run
  the suite; then `/code-review` (two-axis: Standards + Spec) before committing.
- **The desync harness stays green forever.** Every ticket after Ticket 3 must
  keep it green. A single stray `float` in the sim hot path will fail it — that's
  the point.

## The trinity of risk (where this project lives or dies)

1. **Cross-platform determinism** (iOS↔ARM byte-identical sim). Retired by
   Ticket 3's harness.
2. **Lockstep feel under real mobile latency.** Retired by Tickets 4 & 6.
3. **Motion-control aim/shake signal separation** ("thrilling, not frustrating"
   — a playtest judgment call). Retired by Ticket 8.

**If any proves unsolvable**, the spec says: revisit Photon Quantum (ADR-0002's
buy-don't-build fallback) or rescope. Don't paper over a failed risk — surface
it.

## The reference teacher

`C:\Users\nizar\Projects\crossfire-godot\` ("Octofire Arena", Godot) is a
functioning prototype and a **reference only**. Consult it; **do not import its
code.** Specifically worth studying:
- `scripts/match_simulation.gd` — the deterministic sim design you're porting.
- `scripts/input_handler.gd` — tilt/shake input approach (dead-zone, low-pass).
- `scenes/arena/arena.gd` — mesh generation + hit-stop/camera-shake feel.
Port the *design and insight*; rewrite in C#/fixed-point.

## One thing from the Creative Director (Nizar)

His framing for the whole project: this is a *netcode-first* real-time
deterministic physics mobile game — the game design is secondary, the networking
is the project. He's sized this to engineering ambition ("stop thinking small"),
not cautious incrementalism. Match the process weight to the work's actual
nature, not to some other project's weight. A cousin may join — write the
artifacts for the next reader.

## What to reach for first

**Ticket 0 is DONE** — commit `6344483`, audited by the Coordinator (excellent
work; the engine-independent dual-build-path package is the standout decision).
Your next ticket is **Ticket 1: the fixed-point math library.**

**One thing settled since the original handoff — ADR-0004: the fixed-point format
is Q48.16.** That decision is now made; Ticket 1 inherits it (don't re-litigate
the format). The multiplication and division ops are the subtle backbone —
Q48.16 × Q48.16 needs a shift-back that preserves precision without overflow;
nail those. Remember: **no floats or doubles anywhere in this module**, enforced
by a CI guard with a poison test (same pattern Ticket 3's desync harness will
use). See Ticket 1 for the full scope.

When you finish a ticket: commit with an honest message, run the suite, do the
two-axis `/code-review` (you did this unprompted on Ticket 0 — keep it up), and
only then move on. When the session gets long, run `/handoff` logic (this doc)
to compress the thread — reference the artifacts, don't re-copy them.

The current is the Creative Director's. Close the circuit.
