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

- **Tickets 0–2 complete.** The repository contains the Unity project, the
  engine-independent simulation package, the **Q48.16 fixed-point math library**
  (scalar, vector, trigonometry), and the **deterministic simulation core**: the
  board, two cannons, two pucks, projectiles, all four collision responses, the
  ammunition economy, and first-to-3 scoring — headless, on a fixed timestep,
  advanced purely by a stream of per-tick inputs. A CI guard fails the build if
  floating-point arithmetic reaches any of it.
- **Ticket 3 complete — the keystone stands.** The desync harness replays a
  recorded input stream on both architectures and proves they simulate the same
  match tick for tick. See [the keystone](#the-keystone--if-ci-goes-red-here-read-this-first)
  below before touching the simulation.
- **Ticket 4 complete — lockstep works.** Two peers exchange tick-stamped intent
  over a link with dial-able latency and jitter, and play a match that folds to
  the keystone's own digest. The network is proven unable to change the match,
  rather than merely to change it the same way twice.
- **Ticket 5 complete — a whole match, start to finish.** Two peers connect,
  play out a real 3–1 result, and agree on every transition at the same sim
  tick; either player can quit and both end cleanly. Quitting travels as a
  tick-stamped input, because leaving deliberately is intent and intent is what
  lockstep already carries.
- **Ticket 6 — transport built, two-device run outstanding.** The LAN relay, the
  socket channel and the gap handling are done and tested: a full match plays
  over real TCP through the real relay and matches the canonical match tick for
  tick. What has *not* happened is two phones — that needs a build on a device,
  which is a hands-on step. See [playing on two devices](#playing-on-two-devices).
- **Next: Ticket 7, motion controls** — tilt to aim, tap to fire, on a real
  device.

## Playing on two devices

Both phones and the PC on the same wifi. On the PC:

```bash
dotnet run --project tools/Crossfire.Tools.Relay
```

It prints the addresses a phone can reach and the firewall command if it cannot.
Point both devices at one of those — **not** `127.0.0.1`, which on a phone means
the phone. The relay seats exactly two players and tells each which end of the
board it is, so there is nothing to configure per device.

**What LAN testing proves, and what it does not.** It proves two devices exchange
lockstep inputs over real sockets and reach the same match. It says nothing about
carrier NAT, cellular jitter, or a radio going to sleep in a pocket — those are
real mobile conditions and this relay never sees them. Trinity risk #2 is not
retired by a green LAN run.
- **No rendering yet.** The simulation is real and playable by a program; it is
  not yet visible to a person. That is Ticket 10.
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
  the foundational sim seam testable without an Editor license in CI. The one
  exception is the float-free guard under `dotnet/Crossfire.Sim.Tests/Guards/`,
  which reads compiled IL through an API that .NET 8 has and Unity's .NET
  Standard 2.1 profile does not — it is a CI gate, not something the Editor
  needs to run.
- **Mobile builds:** Unity exposes `Crossfire > Build > Android` and
  `Crossfire > Build > iOS`. Both build entry points enforce IL2CPP and share
  the committed bootstrap scene. iOS player generation must run on macOS.

## The keystone — if CI goes red here, read this first

CI runs on every push and pull request, on **both an x86_64 and an arm64
runner**. Beyond the usual build-and-test, it runs the **desync harness**: both
legs replay one recorded input stream through the simulation, hash the state
after every tick, and are checked two ways.

| Check | Catches |
|---|---|
| Each leg's digest matches a committed constant | Either architecture drifting from known-good — including both drifting *together*, which comparing them to each other would miss |
| The two legs' per-tick traces are byte-identical | The architectures disagreeing, and **on which tick** |

**A red keystone is the most important signal in this project.** It means the
simulation is no longer a function of its inputs, so two phones can play
different matches from the same moves and nothing will correct it. The failure
names the first divergent tick — start there.

Do not weaken the assertion, do not re-record the expected digest to make it
pass, and do not carry on past it. If the digest changed on *both* legs
identically, the physics changed: re-derive it deliberately and say so in the
commit. If the legs disagree with *each other*, that is a genuine desync. If you
cannot find the cause, that is a reason to stop and surface it.

**What a green keystone does not tell you:** that the game is *fair*. Two runs
can agree perfectly about a board that treats its two halves differently —
Ticket 2 shipped exactly that bug, and the harness was green throughout. Fairness
is guarded separately by the symmetry tests in `MatchDeterminismTests`. The two
are complementary; neither substitutes for the other. See
[the harness design guide](docs/notes/desync-harness-design.md).
