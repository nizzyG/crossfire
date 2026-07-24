# Crossfire

A real-time, motion-controlled mobile transposition of Crossfire — the 1971
Ideal dexterity/marble-shooter tabletop game — built for online 1v1 play.
**Tilt to aim, tap to fire, shake to reload.** The defining trait is faithful to
the original: real-time, simultaneous, no turns, first to 3 goals. The defining
*addition* is motion controls that put the player inside the chaotic intensity
the 90s commercial campaign made iconic.

> **Read this first if you're new to the project.** It states what Crossfire is,
> what it is *not*, and how the work runs.

## What Crossfire is

- A **transposition project.** The game and its rules exist, fully designed, on
  the tabletop. This project ports that experience to a multiplayer mobile app.
- Not a **creative-design project.** There is no vision to discover — the vision
  is the tabletop game. There is execution: how to faithfully carry it across a
  medium boundary, for online players.

## How the work runs

This project uses **Matt Pocock's AI-coding workflow**, run by hand in the
ZCode harness (his `SKILL.md` files are reference docs under
`docs/reference-skills/`, not a live installer). The main flow:

```
grill-with-docs → to-spec → to-tickets → implement → code-review
```

For work too foggy to spec in one sitting, **wayfinder** runs first to chart the
decision map. Given Crossfire's nature (a known game), the fog is expected to be
thin — most of the shape is *known*; the grill's job is to surface the genuine
unknowns of the transposition.

A **Coordinator** (GLM-5.2) closes the circuit between the Creative Director and
the forge. There is no Council — the Coordinator synthesizes, the Creative
Director directs, Pocock's flow executes.

## Current state (2026-07-24)

- **Ticket 0 foundation.** The repository now contains the Unity project,
  engine-independent simulation package, fixed-step loop, headless test path,
  and CI scaffold. Gameplay remains unimplemented.
- **Engine decided: Unity (C#, IL2CPP).** The simulation will be hand-written in
  **fixed-point (integer) math**, synchronized by **deterministic lockstep**.
  See [ADR-0002](docs/adr/0002-unity-fixed-point-lockstep.md). The determinism
  problem is a math problem, not an engine problem — fixed-point is deterministic
  on every CPU, which sidesteps the unsolvable cross-platform float-FMA problem
  between iOS and Android.
- **The Godot prototype** at `C:\Users\nizar\Projects\crossfire-godot\`
  ("Octofire Arena") is a **reference teacher only**. Its *design* (the game)
  and its *architecture insight* (sim/presentation separation) carry forward;
  its *code* (GDScript, Godot) does not — it's a port target, rewritten in
  C#/fixed-point.
- **Target: iOS + Android, both from v1.** Cross-platform determinism is in
  scope from day one.

## Where things live

| Path | Purpose |
|---|---|
| `CONTEXT.md` | The glossary — the project's shared vocabulary. Carrier wave. |
| `docs/adr/` | Architecture Decision Records (one file per hard decision). |
| `docs/reference-skills/` | Pocock's `SKILL.md` files, referenced by hand. |
| `.scratch/` | Local issue-tracker scratch space (Pocock's local-markdown mode). |
| `AGENTS.md` | The rules any agent or contributor reads on entry. |

## Development baseline

- **Unity:** `6000.3.20f1` (Unity 6.3 LTS), with Android and iOS build support.
  The authoritative simulation lives in the engine-independent
  `Packages/com.crossfire.sim` package; Unity presentation code consumes it.
- **Headless tests:** install the .NET 8 SDK, then run:

  ```powershell
  dotnet test Crossfire.sln
  ```

  The same test source is visible to Unity's Edit Mode test runner. This keeps
  the foundational sim seam testable without an Editor license in CI.
- **Mobile builds:** Unity exposes `Crossfire > Build > Android` and
  `Crossfire > Build > iOS`. Both build entry points enforce IL2CPP and share
  the committed bootstrap scene. iOS player generation must run on macOS.

CI runs the headless restore, build, and test path on every push and pull
request. Ticket 3 will extend that path with the x86↔ARM desync harness.
