# Crossfire — Domain Context

> The glossary. Pure vocabulary, no implementation detail, no spec. Each term
> lands here the moment the grill resolves it, in this project's own words.
> A sharper glossary is a deeper absorption — the next session (or contributor,
> or cousin) thinks in the same language without re-deriving it.

This file is the **carrier wave**. Built one term at a time, during the grill,
never batched at the end.

---

## The canon (settled — this is the source of truth)

**Crossfire** is a **real-time dexterity / marble-shooter tabletop game**, first
published by **Ideal Toy Company in 1971**, later reissued by Milton Bradley
(dome edition, 1987) and Hasbro (sloped edition, 2016). Two players, 1v1,
**first to 3 goals wins.** The defining trait is **real-time simultaneous play —
there are no turns.** (Canonical reference: BoardGameGeek item 2816; the Hasbro
rulebook PDF "Crossfire (1987)"; Wikipedia "Crossfire (board game)".)

---

## North Star — the center of gravity of this project

**This is a netcode-first real-time deterministic physics multiplayer game for
mobile. Crossfire is the game; the networking is the project.**

The game design is settled (it's a 1971 tabletop) and secondary. The open
frontier, the main risk, and where all the interesting engineering lives is:
making a real-time physics simulation stay consistent and responsive between two
players on mobile networks. Every architectural decision — engine, sim model,
scope, what v1 means — is made in service of that.

Strategic context (2026-07-24): the Creative Director's instinct to treat this
seriously comes from momentum across his other work — the DD call the day prior
(offering AI skills at scale) and the "generate as much code as possible" /
"stop thinking small" disposition. The expectation is engineering ambition
matched to the problem's actual difficulty, not cautious incrementalism. The
project is sized to that.

> **Name-collision guard.** Three *unrelated* games are also called "Crossfire":
> the Plaid Hat social-deduction game, the Shadowrun deck-builder, and a 1996
> WWII wargame. None of them are this game. When we say "Crossfire," we mean
> the 1971 Ideal dexterity/marble-shooter, BGG 2816.

### Players & roles
- **Player** — one of exactly two. Each operates a single cannon. No teams, no
  spectators-as-players. 1v1 head-to-head only.
- **Cannon** (a.k.a. gun / shooter) — the spring-loaded launcher mounted at a
  player's end of the board, behind their goal. It **rotates** (to aim) and
  **fires** a single steel ball per trigger pull. One per player.

### The board / play space
- **Board** — the playfield, soccer-field-shaped, with a goal at each end. Board
  shape varies by edition (flat / dome / sloped) but the function is constant:
  it **channels fired balls back to each player's collection tray** so ammo
  self-recycles. (The dome/slope editions exist precisely to make this recycling
  automatic and reliable.)
- **Goal** (a.k.a. basin) — the wire frame / tray at each player's end. A puck
  entering the opponent's goal scores one point.

### Core mechanics
- **Puck** — the scoring object. **Two** of them: one **triangle-shaped**, one
  **star-shaped** (Milton Bradley / Hasbro editions). They rest on a central
  metal ball bearing so they spin and roll freely. Either puck scoring in the
  opponent's goal counts as one goal.
- **Steel ball** (a.k.a. projectile / ammo) — small ball bearings, the
  ammunition. **40 total, 20 per player** (verified from the Hasbro 1987
  rulebook contents: "40 Steel Balls"; setup: "Divide the 40 Steel Balls
  equally — 20 for each player"). Fired by the cannon to knock pucks.
- **Ammo economy (CORRECTED)** — Crossfire has a **real, finite, bottlenecked
  ammo economy.** It is *not* unlimited. The model:
  1. **Finite stock.** Each player begins with 20 balls.
  2. **Board return + manual recovery.** A fired ball travels toward the far
     end, but the board's shape (dome/slope, or flat-board return rails) routes
     spent balls **back to each player's side / goal area.** They do not auto-
     feed into the chamber — the player recovers them by hand.
  3. **One-hand bottleneck.** Hold the shooter with one hand (aim + fire); the
     **free hand** scoops recovered balls back into the loading chamber
     (rulebook: *"scoop them up with your free hand and place them in your
     Shooter's loading chamber ... reload only the balls that come back to your
     side"*). You cannot fire and reload at full rate simultaneously.
  4. **Reachable dry state.** A player *can* run out of fireable balls in the
     chamber faster than they reload — scarcity is real and reachable.
  - The tension this produces — fire-rate vs. reload-rate, when to reload vs.
    when to keep shooting, the risk of going dry — **is a core strategic axis of
    the game.** Octofire Arena's magazine / reserve / reload-rate mechanic is a
    **faithful digital translation of this real economy**, not an invention.
  - **Tray question — RESOLVED by physics, not by asking.** A shooter at your
    end fires *away* from you; spent balls cannot return to you by themselves.
    The board's shape carries them back to your side. So "your goal area"
    (rulebook recovery point) and "the opposite side" (the ball's trajectory)
    describe the same recovery loop from two moments — no contradiction.
  - **Correction record (2026-07-24):** an earlier draft claimed the ammo was
    *"unlimited and self-recycling, no economy."* Wrong, in a specific,
    instructive way: it held two mutually exclusive words ("unlimited" +
    "self-recycling") together and didn't notice the impossibility, and it
    mistook manual-recovery-under-fire for the *absence* of an economy rather
    than its *mechanism*. The Creative Director flagged it; corrected here so
    the failure doesn't recur. Lesson: apply first-principles reasoning before
    filing a contradiction as "open."

### Win / lose / end conditions
- **First to 3 goals** — the only win condition. The game ends **the instant** a
  player scores their third goal. **No timer, no sudden-death, no escalation
  phase, no "Overdrive."** Flat, sudden end.

---

## The transposition surface (tabletop → app — the open design questions)

This is where the medium change creates genuine decisions. These are *not*
canon; they are the translation challenges the grill must settle.

### Octofire Arena vs. canon — what's translation, what's invention
Re-examined claim by claim after the ammo correction:

| Feature | Real Crossfire | Octofire Arena | Verdict |
|---|---|---|---|
| Two cannons, real-time simultaneous, no turns | Yes | Yes | **Faithful** |
| Two pucks (triangle + star), first to 3 goals | Yes | Yes | **Faithful** |
| Finite ammo + reload economy | **Yes** (20/player, one-hand bottleneck, dry state) | Yes (50 total, mags of 15, reserve, reload rate) | **Faithful translation** (Octofire's numbers differ, the economy is real) |
| Board shape | Soccer-field rectangle (flat/dome/slope editions) | Octagonal | **Cosmetic deviation** |
| Elo rating | None | Yes | **Invention** (the tabletop has no ranking) |
| Tilt / shake-to-reload controls | n/a (tabletop) | Yes | **Medium-invention** (translation of the physical reload act to touch — debatable fidelity) |
| Overdrive endgame escalation | **No** (no clock/escalation device ships in the box; game ends flat at 3 goals) | Yes (dome shrinks, friction dies after ~180s) | **Invention** (no designed escalation in canon; only emergent tension as pucks leave play) |

→ The earlier framing ("faithful core + two invented systems") was itself wrong.
Octofire is a **partial clone**: faithful on the core loop *and* the ammo economy,
inventive on Overdrive and the rating system. The ammo economy is canonical, not
an addition. **This changes the fidelity question materially** (see open vocab).

### Confidence register (epistemic state of the canon)
- **High:** 2 players, 2 pucks (triangle+star), 40 balls (20 each), real-time
  simultaneous, no turns, first-to-3, manual free-hand reload, dry state
  reachable. (Rulebook scan + multiple independent accounts, consistent.)
- **High:** No designed endgame escalation in the physical game (no clock/device
  ships; object is simply first-to-3).
- **Medium:** Exact recovery path of spent balls (board-shape return to your
  side — resolved by physics, not directly quoted from a clean rulebook line).
- **Methodological note:** The Hasbro 1987 rulebook PDF is a scanned image with
  no text layer; OCR defeated a prior agent. Downloaded and rasterized at 300dpi
  this session; read via vision. Some specific phrasings are reconstructed rather
  than verbatim-verified — flagged inline where so. The load-bearing facts
  (counts, simultaneous play, first-to-3, manual reload) are consistent across
  sources and not in dispute.

### The self-recycling-ammo translation
Even a faithful port can't literally reproduce "manually funnel ball bearings
into a hopper." The *tension* of reloading under fire is the real mechanic —
how that translates to a touch screen is an open transposition question (the
prototype's answer was "magazine + reload button," which is a *gamified* answer,
not a *faithful* one).

### Board shape — SETTLED (Ticket 2): keep the prototype's outline
Framed as "octagon vs. canonical rectangle," the choice mostly dissolved on
reading the prototype's actual vertices. Its board is **28 long and 8.2 across
at midfield, tapering to 4.4 at each end** — a soccer field with its corners
cut, not a stop sign. The taper also does real work: it funnels balls and pucks
back toward the ends instead of letting them sit dead in a corner, which is the
job the 1987 edition's dome does physically.

So keeping it is *both* the canon-faithful answer and the one that preserves
what the prototype's physics constants were tuned against. Revisit at Ticket 10,
when the board becomes something players look at rather than something pucks
bounce off.

---

## Open vocabulary (terms the grill must still settle)

- **Netcode model — DECIDED (ADR-0002): deterministic lockstep.** See ADR. The
  fixed-point format is also settled (ADR-0004: Q48.16) and built (Ticket 1).
  The remaining open sub-questions are input-delay tuning and aim
  local-prediction — both settled in playtest.
- **Aim — SETTLED (Ticket 2): an input, not a computed value.** The translation
  mapping left open whether the sim should turn a cannon toward a target itself.
  It does not. The player's tilt produces an angle, the angle arrives in the
  input stream, and the sim only decides how far the cannon may swing (±42°).
  This keeps `atan2` out of the deterministic path entirely and matches
  ADR-0003: the phone's attitude *is* the aim.
- **Ball trays — the rulebook's rule, implemented.** A tray is fed by whatever
  reaches *that end of the board*, not by who fired it ("reload only the balls
  that come back to your side"). So your shots stock your opponent's tray and
  theirs stock yours. The mutual supply is the ammo economy's engine, and it's
  why the dry state has teeth. *(Creative Director ratified 2026-07-24: the
  emergent strategic depth — firing fast literally arms your opponent — is a
  feature of canon, not a bug to smooth over.)*
- **Ball-ball collisions — KEPT for v1 (Creative Director ratified 2026-07-24).**
  Projectiles colliding with each other in flight. Beyond the ticket's enumerated
  four collisions, but part of the mid-air chaos that is brand identity (ADR-0003).
  The O(n²) cost at 50+ projectiles is a tuning concern (spatial partitioning
  later), not a reason to cut a feel-defining feature.
- **Engine — DECIDED (ADR-0002): Unity (C#, IL2CPP), fixed-point hand-written
  sim.** See ADR.
- **Overdrive — DECIDED (ADR-0001): cut for v1.**
- **Transport / relay architecture** — lockstep needs a reliable-ordered input
  channel; mobile carrier NAT (CGNAT) defeats most P2P. Plan to route through a
  cheap relay (own TURN/relay server, a VPS, or a managed service). Nakama (the
  prototype's backend) is NOT presumed — backend is a separate, later decision.
- **Session model** — matchmaking, how a game begins/runs/ends online. Open.
- **Scope** — what "tabletop to app" includes in v1. Open. (Likely answer
  shaping up: v1 = the canonical game — 2 cannons, real-time, 2 pucks, first to
  3, the ammo economy — over lockstep netcode, no Overdrive, no rating. To be
  settled.)
- **Reload-on-touch translation — DECIDED (ADR-0003): shake-to-reload.**
  Tilt-to-aim (gyro) + tap-to-fire + shake-to-reload (accelerometer), with
  effort-scaled yield (quick pump = a couple balls, extended shake = more).
  Shake destabilizes aim = the one-hand bottleneck embodied by input physics,
  not a cooldown. This is also the brand-intensity translation (the 90s
  commercial's chaos). Caveat: aim/shake signal separation is real engineering
  (prototype-first); a first-class touch-fallback control mode is mandatory.
