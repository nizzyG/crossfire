# Crossfire v1 — Tickets

> The path from empty repo to the v1 proof. Each ticket is a **tracer-bullet
> vertical slice** — thin, end-to-end, demoable on its own. Ordered
> blockers-first. Each is sized to roughly one fresh-context session (Pocock's
> "smart zone"). Run them top-to-bottom; clear context between them.
>
> Built on `docs/SPEC-v1.md`. The spec is the *destination*; these are *how to
> get there*. Every ticket references the spec stories and ADRs it satisfies.

**Working the tickets (Pocock discipline, run by hand in ZCode):**
- One ticket per fresh context. `/implement` logic drives TDD at the ticket's
  seam; `/code-review` (two-axis: Standards + Spec) runs before commit.
- The desync-detection harness (Ticket 3) is the project's keystone — build it
  early, keep it green. Every later ticket must keep it green.
- The motion-control feel (Tickets 7–8) is verified by playtest, not unit test.

---

## Ticket 0 — Found the Unity project + repo baseline
**Spec stories:** (foundation for all)
**ADRs:** 0002
**Blocked by:** — (start here)

Scaffold the Unity (C#, IL2CPP) project in-repo. Unity 2022 LTS or newer (pick
the current LTS at founding; record it in an ADR if it's a real decision).
Configure iOS + Android build targets. Establish the fixed-timestep sim loop
skeleton (empty tick, runs decoupled from rendering). Establish headless test
entry point (the project builds and runs a trivial headless test). Set up the
CI workflow file (GitHub Actions) that builds headless and runs tests — the
desync harness lands in Ticket 3 but the CI scaffolding exists now.

**Done when:** `dotnet test` / Unity test runner runs headless in CI green; the
fixed-timestep loop ticks; iOS + Android export presets exist (build not required
yet).

---

## Ticket 1 — The fixed-point math library
**Spec stories:** 15, 16
**ADRs:** 0002, 0004
**Blocked by:** Ticket 0

**Format decided — ADR-0004: Q48.16** (48 integer + 16 fractional bits, signed
64-bit). Do not re-litigate; re-open only via a new ADR if re-tuning physics
reveals a precision problem.

Implement the fixed-point primitives the sim needs, all in Q48.16 integer math:
add/sub/mul/div, sqrt, sin/cos (**table-based or polynomial — must be
deterministic, so lookup tables are the safest choice**; verify identical results
x86↔ARM), vector2 ops (add, sub, mul by scalar, dot, length, normalize, lerp),
clamping, and lerp. **No floats or doubles anywhere in this module.** The
multiplication and division ops are the subtle ones — Q48.16 × Q48.16 needs a
shift-back that preserves precision without overflow; get these exactly right,
they are the backbone of the whole sim.

**Done when:** the library passes unit tests on x86 *and* an ARM target with
identical results; a CI guard fails the build if a `float`/`double` appears in
the fixed-point module (static analysis or a Roslyn analyzer). Include a
"poison" test that deliberately introduces a float and asserts the guard catches
it — so we know the guard works (same pattern Ticket 3 will use for the desync
harness).

> **Status: DONE (commit `fa1e3c3` + follow-ups).** 56/56 tests pass on x86_64
> and aarch64 (QEMU), both producing committed golden hash `0xBD03D222953923B6`.
> Two scope additions the Codesmith made beyond the enumerated list, both
> retained (ratified by the Creative Director): `Fix64Vector2.Cross` (the
> translation mapping needs it for `lever_global.cross(impulse)`), and the
> rounding helpers `Floor`/`Ceiling`/`Round`/`Truncate` (a fixed-point library
> without them is incomplete; Ticket 2 will need them). See
> `docs/notes/fix64-contract.md` for the full behavioural contract.

---

## Ticket 2 — The deterministic simulation core (no rendering)
**Spec stories:** 6, 13, 14, 15, 16
**ADRs:** 0002, 0004
**Blocked by:** Ticket 1 (DONE — Q48.16 library verified x86 + aarch64, golden hash `0xBD03D222953923B6`)
**Reference teacher:** `crossfire-godot/scripts/match_simulation.gd` + `game_math.gd`
(port the *design*, rewrite in C#/Q48.16 fixed-point)
**READ FIRST:**
- [`docs/notes/fix64-contract.md`](notes/fix64-contract.md) — what Ticket 1's
  library guarantees: the rounding rule and what it does *not* buy you, the
  overflow policy, the `Length`/`LengthSquared` distinction, why there is no
  `Atan2` yet, and how to author ported constants. Also: widen the float-free
  guard's namespace to the whole sim as soon as sim types exist.
- [`docs/notes/fixed-point-translation-mapping.md`](notes/fixed-point-translation-mapping.md) —
  the Coordinator's pre-mapping of the prototype's float-heavy ops to Q48.16.
  Reads every subtle routine (`puck_projectile_response` especially) and tells
  you where the friction is, so you don't discover it mid-port.

The heart of the project. A headless, Q48.16 fixed-point, fixed-timestep
simulation of the canonical game: the octagonal (or canonical-rectangle — see
the mapping doc's board-shape note) board, two cannons, two pucks (triangle +
star), projectiles, and the collision response (projectile-wall,
projectile-puck, puck-puck, puck-wall). State advances on a deterministic tick
given a stream of inputs (per-player: aim angle, fire events, reload events).
This ticket ports the prototype's sim *logic* but **not** its floats — every
value is Q48.16 fixed-point.

**First sub-step, before any porting — widen the float-guard's namespace.** Per
the contract note: change the guard's namespace prefix from
`Crossfire.Sim.FixedPoint` to the whole sim (`Crossfire.Sim`) in
`dotnet/Crossfire.Sim.Tests/Guards/FloatFreeAssemblyGuardTests.cs`. One string.
Doing this first means every sim type you add in this ticket is float-policed
from its first commit — the keystone discipline extending itself before the hard
port begins, not retroactively.

**Done when:** given a recorded input stream, the sim produces a deterministic
state sequence; the same input on x86 and ARM yields identical state (asserted
by hash — see Ticket 3, but the sim must be structured to support it).

*Board-shape note (RESOLVED):* reading the prototype's actual vertices showed
the "octagon" is already a tapered soccer field — narrow at the goals (±2.2),
wide at midfield (±4.1) — and the taper does the 1987 dome's job of funnelling
balls back toward the ends. Keeping it is *both* canon-faithful and the answer
that preserves what the constants were tuned against. Recorded in CONTEXT.md.

> **Status: DONE.** 96/96 tests pass on x86_64 and aarch64, the scripted match
> folding to committed hash `0x78E73C3CE2423473` on both. The float guard now
> covers the whole `Crossfire.Sim` namespace.
>
> Decisions settled and recorded in CONTEXT.md: **board shape** (keep the
> prototype's outline — reading the vertices showed it is already a tapered
> soccer field, not a stop sign, and the taper does the dome's funnelling job);
> **aim is an input, not computed** (so no `atan2` in the sim at all); **trays
> are fed by board end, not by who fired** (the rulebook's rule).
>
> One real defect found and fixed by the mirror-symmetry test: the wall resolver
> pushed a body out of each violated edge in sequence, feeding each result into
> the next, which made the outcome depend on the order the edges happen to be
> listed. A body in the bottom-left corner came out somewhere its reflection in
> the top-right did not — a *fairness* bug, invisible to any determinism test,
> because both peers would have agreed about it perfectly. Corrections are now
> accumulated against the incoming state. See `Collisions.ResolveWall`.
>
> Deliberately excluded: hit-stop and camera shake (presentation, per the
> translation mapping), Overdrive's rules multipliers (ADR-0001), ammo venting
> and starvation warnings (Octofire inventions, not canon).

---

## Ticket 3 — The desync-detection CI harness (KEYSTONE)
**Spec stories:** 16, 17
**ADRs:** 0002
**Blocked by:** Ticket 2 (DONE — sim core + `MatchStateHash` + `ScriptedMatch` seam in place)
**READ FIRST:** [`docs/notes/desync-harness-design.md`](notes/desync-harness-design.md) —
the Coordinator's design guide for the keystone. The load-bearing point: **the
desync harness and the float guard prove different properties and need different
poison tests.** A float poison tests the float guard (already built); the
harness's poison must cause two runs to *diverge* in a way the guard wouldn't
catch (iteration-order dependence, non-deterministic library calls). Read it as
input, not instruction — your Tickets 1–2 judgment earned the benefit of the doubt.

The single most important test in the project. Build the mechanism that
*proves* determinism rather than hoping for it: replay a recorded input stream
(Ticket 2's `ScriptedMatch`) through the sim on both an **x86 host** and an
**ARM device/emulator** in CI, hashing state at every tick via `MatchStateHash`,
and asserting byte-identical hashes. The seam is already designed for this —
`MatchStateHash.Seed`/`Fold` let a whole-match replay fold with the same mixing
as the per-tick hash.

Include a poison test that deliberately causes two runs to **diverge** (see the
guide — pick iteration-order or non-deterministic-call, *not* a float) and
asserts the harness catches it. Keep Ticket 2's fairness-symmetry tests
alongside the harness — they guard a property (fairness) the harness is blind to
by construction. The keystone and the symmetry tests are complementary.

**Done when:** CI runs the harness on every commit on both x86 and arm64; it's
green on clean sim; it fails (red) on the poison test; the ARM leg runs on a
real ARM target or a faithful emulator (not skipped). Ideally per-tick hash
comparison at sampled ticks, so a divergence is locatable to a tick, not just
"somewhere in 3000."

---

## Ticket 4 — The lockstep networking core (two local instances)
**Spec stories:** 2, 16, 17
**ADRs:** 0002, 0003
**Blocked by:** Ticket 3 (DONE — keystone stands, determinism verified in CI)
**READ FIRST:** [`docs/notes/lockstep-feel.md`](notes/lockstep-feel.md) — light
prep. The one Crossfire-specific insight worth not rediscovering: the reload
rhythm is a natural latency buffer, so input-delay is felt on *aim* (continuous,
needs local prediction) but nearly invisible on *fire* (discrete) and *reload*
(the gap is dead time). Don't fall into the classic "minimize delay everywhere"
trap; tune for *perceived* delay.

The lockstep plumbing, tested without real networks. Two sim instances run
in-process, exchange inputs over an in-process channel with *simulated* latency
and jitter, and both must arrive at identical state. Implement the input-delay
buffer (tunable) and the "both peers have input for tick N → advance" gate.
This ticket does NOT touch sockets or real transport — that's Ticket 6. Build
the buffer to *tolerate* jitter (absorb a late packet by holding a tick), not
just steady delay — but leave reconnect/pause-on-gap logic to Ticket 6.

**Done when:** two local instances play a deterministic match from identical
initial state, under simulated latency/jitter, with zero divergence; the
input-delay value is tunable and its effect on responsiveness is observable.
The feel bar is soft at this stage (no screen yet) — get the plumbing working
and roughly responsive; fine feel-tuning defers to playtest once presentation
exists (Ticket 7+).

> **Status: DONE.** 126/126 on x86_64 and aarch64. The headline assertion is
> stronger than "the two peers agree": a match played across a delayed, jittery,
> out-of-order link folds to **the keystone's own committed digest**
> `0x78E73C3CE2423473` — the same number a single simulation replaying the same
> tape produces with no network at all. Verified under five profiles including
> instant, steady-beyond-the-delay, and jitter wide enough to reorder packets
> (asserted, not assumed: the test fails if the link didn't actually reorder any).
>
> **Finding worth carrying to Ticket 5: there is a startup stall no input delay
> can remove.** The first packets still take a full latency to cross, and until
> they land neither peer holds the other's opening intent. Sending ahead buys
> time for packets *already in flight*; it cannot make the first one arrive
> sooner. So the cost is exactly `latency` steps, paid once, at the start — which
> is Ticket 5's connect-and-start handshake, and the right place for it. A player
> expects a beat between "connected" and "go", and expects nothing of the sort
> mid-rally.
>
> Built beyond the plumbing, both justified by ADR-0002 and the feel note:
> **local aim prediction** (presentation-only, clamped exactly as the sim clamps,
> structurally unable to reach the sim — asserted) and **bounded catch-up** at 2
> ticks per step, so a peer recovers from jitter without the match visibly
> lurching. Both make input delay's effect *measurable* headlessly rather than a
> matter of feel: stalled steps, total steps, and the predicted-versus-confirmed
> aim gap.
>
> Left to Ticket 6 deliberately: `InputTimeline` grows unbounded. Bounding it to
> a window raises a question this ticket cannot answer honestly — what to do with
> a packet from outside the window — and that is reconnection behaviour.

---

## Ticket 5 — Match lifecycle (connect, start, score, end)
**Spec stories:** 1, 2, 3, 4, 14
**ADRs:** (none new)
**Blocked by:** Ticket 4

The match state machine: lobby/connect → ready → playing → goal-scored →
match-over (first to 3) → disconnect. Both peers must agree on every transition
at the same sim tick (these are sim events, not UI events). Initial match state
(puck spawn positions, ball counts, who's top/bottom) is deterministic and
identical on both peers.

**Done when:** a full match (connect → 3 goals scored → winner declared)
completes deterministically across two local instances; disconnect/quit
terminates cleanly.

> **Status: DONE.** 138/138 on x86_64 and aarch64. The recording plays out to a
> real 3–1 result; both peers reach it holding identical state, and every goal
> along the way is announced by both on the same tick.
>
> **The lifecycle splits into two regimes, and keeping them apart is what makes
> it tractable.** Before tick 0 time is wall-clock: two phones connect and
> exchange opening intent at moments unrelated to each other, and nothing there
> can or needs to be deterministic. From tick 0 time is sim time, and every
> transition is a function of state at a tick — so both peers compute the same
> answer without anything being sent about it. That is what spec story 3 really
> asks for: not that the two phones are told at the same instant, but that they
> are told *about* the same instant.
>
> **Quit is modelled as an input**, not a message. Leaving deliberately is
> intent, and intent is what lockstep already carries; a quit sent separately
> would need a tick attached to be applied consistently, at which point it is an
> input wearing a different name. Note this is *not* the same thing as a
> connection dropping — a player who walks away sends something, a phone that
> dies sends nothing, and a gap in the stream needs Ticket 6's answer.
> Abandonment records who left and names no winner: the tabletop has no forfeit
> rule and v1 has no rating for one to feed.
>
> **Behaviour change, deliberate: a decided match is now frozen, tick counter
> included** — it used to keep ticking quietly. Two peers stop receiving at
> slightly different moments, so they landed on different ticks; the tick is
> hashed; and they then disagreed about state with nothing actually wrong. A
> state where peers are *expected* to disagree makes the desync signal
> ambiguous, and that signal is the one thing here that has to mean exactly one
> thing. The keystone digest was re-derived on purpose as a result:
> `0x78E73C3CE2423473` → `0x3EF5FB95CE01A562`.

---

## Ticket 6 — Real transport (connect two real devices, simplest relay)
**Spec stories:** 1, 19
**ADRs:** 0002 (Nakama-not-presumed clause)
**Blocked by:** Ticket 5 (DONE — lifecycle in place, `IInputChannel` seam ready)
**READ FIRST:** [`docs/notes/ticket6-lan-relay.md`](notes/ticket6-lan-relay.md) —
the Creative Director's decision (2026-07-25): **LAN relay on the dev machine,
not a VPS.** Frames the ticket as a dumb forwarder + a `NetworkInputChannel`, the
device/firewall setup (from the prototype's playbook), and the gap-vs-quit
distinction inherited from Ticket 5.

Get two *real* phones talking over the home LAN. The relay is a tiny forwarder
process on the dev PC (two slots, pipe each peer's `InputPacket`s to the other,
reliable-ordered — TCP or ordered-WebSocket is fine at LAN latency). It replaces
`SimulatedLink` with a `NetworkInputChannel` against the existing `IInputChannel`
seam; everything above the seam (LockstepPeer, the sim, the keystone) is
transport-agnostic and should not change. This is explicitly **interim
architecture** — not the production transport. Real mobile conditions (carrier
NAT, cellular jitter) are deferred and not proven here.

**Gap handling (inherited from Ticket 5):** a dropped connection leaves a *gap*
(distinct from a *quit*, which travels as input). Minimal answer for Ticket 6:
detect a gap (no packet for N ticks), treat as a *pause* (both peers hold, no sim
advance — the keystone-friendly design already does this), surface "opponent
disconnected." Do NOT build full reconnect/resume in Ticket 6.

**Done when:** two physical devices (ideally one iOS + one Android, mixed) connect
to the LAN relay and play a full match to 3 goals, agreeing on the winner at the
same sim tick, disconnecting cleanly; the keystone stays green (network replaced
the in-process channel; sim unchanged → determinism unchanged); a dropped device
makes the other pause-and-show-disconnected rather than desync. The relay choice
is recorded as a note, not an ADR (explicitly throwaway).

> **Status: TRANSPORT DONE, TWO-DEVICE RUN OUTSTANDING.** 153/153 on x86_64 and
> aarch64. Be precise about the split, because the ticket's "done when" has two
> halves and only one of them is met.
>
> **Done and tested:** the relay (`Crossfire.Sim.Transport.RelayServer` plus a
> console wrapper in `tools/Crossfire.Tools.Relay`), the wire codec, the
> `NetworkInputChannel`, and gap handling. A 900-tick match plays over **real
> TCP through the real relay** and matches the canonical match *tick for tick* —
> so the transport swap provably changes nothing. Nothing above `IInputChannel`
> was touched: the peer, the sim, the lifecycle and the keystone could not tell
> which side of the seam they were on, which is what the seam was for.
>
> **Not done:** two physical devices. That needs an APK/IPA on real hardware,
> which is a hands-on step. Instructions are in the README; the relay prints the
> reachable addresses and the firewall command itself, so the remaining work is
> build-and-point.
>
> **Gap versus quit, now both answered.** A quit is intent and ends the match on
> an agreed tick (Ticket 5). A gap is *nothing arriving* — no tick to agree
> about, because nothing happened. The peer holds: it plays out whatever intent
> it legitimately already had, then stops and reports `OpponentSilent`. Holding
> cannot desync, because a simulation that does not advance cannot advance
> differently — and the test asserts the stronger thing, that every tick each
> peer *did* play is the canonical one, so nothing was invented even in the
> ticks played after the link died. No reconnect, per this ticket's scope.
>
> **Note for future transport work:** the float guard covers all of
> `Crossfire.Sim`, so it fires on transport code too — `TimeSpan.FromSeconds`
> takes a `double`. Kept the guard assembly-wide rather than carving out
> transport, and used integer milliseconds instead: the wire codec is somewhere
> a float would be a genuine disaster, and a rule with no exceptions needs
> nobody to remember where it applies.

---

## Ticket 7 — Motion controls: tilt to aim, tap to fire
**Spec stories:** 5, 6, 7
**ADRs:** 0003
**Blocked by:** Ticket 6

The primary control scheme, first half. Gyroscope tilt → cannon aim (with
dead-zone, low-pass filter — port the *approach* from `crossfire-godot/scripts/
input_handler.gd`, rewrite in C#). Tap → fire. Local aim prediction so the cannon
feels responsive before the authoritative sim confirms (spec story 7). Map the
player's physical input into the sim's input stream (aim angle, fire events).

**Done when:** a player tilts and taps on a real device and their cannon aims
and fires responsively; the input feeds the lockstep sim; feel is verified by
playtest.

---

## Ticket 8 — Motion controls: shake to reload + the aim/shake separation
**Spec stories:** 10, 11, 12
**ADRs:** 0003
**Blocked by:** Ticket 7

The hard motion-control problem and the canonical economy's expression.
Accelerometer shake detection: quick pump = a couple balls, extended shake =
more (effort-scaled yield). **The signal-separation challenge:** detect a
reload-shake *without* polluting the gyro aim signal (a shake must register as
reload, not as wild aim movement). The conflict is intended — shaking
destabilizes aim (spec story 11) — but the *detection* must be clean.

**Done when:** a player shakes to reload and the right number of balls loads;
shaking registers as reload (not aim spam); the aim/shake separation is tuned by
playtest to "thrilling, not frustrating."

---

## Ticket 9 — Touch-fallback control scheme (mandatory parallel)
**Spec stories:** 18
**ADRs:** 0003
**Blocked by:** Ticket 7 (can run in parallel with Ticket 8)

The first-class fallback. On-screen aim (drag or virtual stick) + fire button +
reload button, fully playable without motion. Required for accessibility and
physical context (transit, bed). Build it as a *mode*, not a setting buried in
menus — toggle at match start.

**Done when:** a player can play a full match entirely via touch, no motion; the
mode is trivially switchable. Bonus: enables a motion-vs-touch A/B playtest to
settle which feels better with data, not faith.

---

## Ticket 10 — Presentation layer: rendering the sim
**Spec stories:** 5, 6, 13, 14, 15 (the *visible* half)
**ADRs:** 0002 (float-presentation clause)
**Blocked by:** Ticket 8

Render the fixed-point sim in float-space Unity (the sim/presentation seam).
Board, cannons, pucks (triangle + star meshes — port from `crossfire-godot/
scenes/arena/arena.gd`'s mesh generation, rewrite in C#), projectiles, the
goal/basin visuals. Camera, lighting, the *look* of Crossfire. Hit-stop freeze
frames and camera shake on impact (port from the prototype's `arena.gd` — these
are *feel* features worth keeping). All presentation is float; it reads sim
state, never writes it.

**Done when:** the match looks and feels like Crossfire; impact feedback (hit-
stop, shake) lands; the visual state matches the sim state with no
discrepancy.

---

## Ticket 11 — The v1 proof: full match on two real phones
**Spec stories:** 1–19 (all)
**ADRs:** all
**Blocked by:** Tickets 9, 10

The integration ticket and the definition of done for v1. Two real phones (iOS +
Android, mixed) connect, play a full match with motion controls (and verify
touch fallback), score 3 goals, and agree on the winner — over a real network,
without desync. This is where the trinity of risk (determinism, lockstep feel,
motion-control separation) is retired or exposed.

**Done when:** spec's "Definition of done for v1" is met, demonstrated live. If
any of the three risks proves unsolvable here, that's the signal to revisit
Photon Quantum (ADR-0002) or rescope — not to paper over it.

---

## Ticket 12 — The art / intensity pass (post-v1, pre-release)
**Spec stories:** (the *feel* layer — ADR-0003's brand-intensity translation)
**ADRs:** 0003, 0005
**Blocked by:** Ticket 11

**This is a post-v1 ticket.** v1 (Tickets 0–11) ships with intentional
procedural/code-generated art (ADR-0005) — functional, honest "programmer art"
that is *deliberate*, not a dropped ball. Ticket 12 is the dedicated pass that
turns that functional baseline into the chaotic, intense identity the 90s
Crossfire commercial made iconic.

Scope: real materials and lighting, VFX (muzzle flash, impact sparks, trails),
screen-shake and hit-stop *polish* (building on Ticket 10's baseline), post-
processing that sells the chaos, sound design (the loud kinetic energy is half
the brand). The pucks' visual identity (canonical triangle + star) gets its
treatment here. Informed by playtest of the functional core — you're intensifying
a game that already *works*, not papering over one that doesn't.

**Open sub-decision (decide when this ticket is in range, per ADR-0005):** who
makes the art — (a) push a strong-procedural / clean-minimalist aesthetic the
codesmith can nail, (b) commission/befriend an artist, or (c) AI art-generation
for textures/concepting. This depends on project state, budget, and the Creative
Director's network at the time. Don't decide blind now.

**Done when:** the game looks and sounds like Crossfire — the intensity the
brand owns — not like a tech demo. The bar is felt, not asserted; playtest
against the 90s-commercial energy.

---

## Notes on ordering and risk

- **The keystone is Ticket 3 (desync harness).** It's built early and must stay
  green forever. Every ticket after it is gated on determinism; the harness is
  how we know.
- **Real devices come late (Ticket 6) but the *determinism* is proven headless
  (Ticket 3) long before.** We don't wait for hardware to know the math is sound.
- **Motion-control feel (Tickets 7–8) is the one place "done" is a judgment
  call,** not an assertion. Budget playtest time; don't let it slip to the end.
- **Tickets 8 and 9 can overlap** (different controls, same input-stream
  interface) if a second session/agent is available — they have no shared state.
- **Ticket 12 (art/intensity pass) is post-v1, NOT part of core-risk retirement.**
  v1's job (Tickets 0–11) is to prove the netcode/determinism/motion trinity.
  Chasing art quality before that is the beautiful-desync trap (ADR-0005). The
  procedural art during v1 is intentional and temporary — treat it as such.
