# The desync harness — a design guide for the keystone (Ticket 3)

> Not a spec; a *guide*. The Senior Codesmith's own framing is right — "a
> mechanism that proves a property, plus a deliberate violation proving the
> mechanism works." This note sharpens *which* property and *what* violation,
> because the keystone is the one ticket in the project where an underspecified
> poison test would test the wrong thing and the failure would be invisible.
>
> Written during the Ticket-2 polish window by the Coordinator. Read it as input,
> not instruction — your judgment on Tickets 1–2 earned the benefit of the doubt.

## The property the harness proves (and the one it can't)

The desync harness proves: **given the same input stream, two runs of the sim
reach byte-identical state at every tick.** That is "the two phones agree," and
it is what determinism *means* operationally.

What it deliberately **cannot** prove, and you must not let the green check
imply: **fairness.** Two runs can agree perfectly about an asymmetric board (see
the wall-resolver bug Ticket 2 caught). The harness verifies *agreement*; fairness
has to be structural and asserted separately. Keep the fairness-symmetry tests
from Ticket 2 alongside the harness — they guard a property the harness is blind
to by construction. The keystone and the symmetry tests are *complementary*, not
redundant.

## The two poison tests are not the same test

This is the load-bearing distinction. There are two different "mechanism that
proves a property" systems in this project, and each needs its own poison test:

1. **The float guard** (Ticket 1, widened in Ticket 2). Proves: *no float
   arithmetic reaches the sim at compile time.* Its poison test deliberately
   plants a float and asserts the guard fires. **This is already built.** Do not
   re-test the float guard in Ticket 3 — it has its own poison test.

2. **The desync harness** (Ticket 3). Proves: *two runs from the same input agree
   at every tick.* Its poison test must deliberately cause the two runs to
   **diverge** and assert the harness *catches the divergence*. A float in the sim
   path would be caught by the float guard before the harness ever saw it — so
   testing the harness with a float poison tests the wrong layer. The harness's
   poison must be something the float guard *doesn't* catch but that *does* make
   two runs disagree.

### What can make two integer-deterministic runs disagree?

This is the real design question. The sim is integer-fixed-point and the float
guard is closed, so "a float slipped in" is mostly off the table. The genuine
classes of divergence a desync harness should be able to catch:

- **Iteration-order dependence.** If the sim ever iterates a collection whose
  order differs between runs (a dictionary enumeration, an unsorted set, a
  GC-affected allocation order surfacing through some dependency), two runs can
  land in different states despite identical inputs. This is the most likely
  real-world desync source in a "deterministic" C# sim. A good poison: sort the
  projectile array by a per-run value before processing, and assert the harness
  flags the divergence.
- **Non-deterministic library calls in the sim path.** `DateTime.Now`, `Guid
  .NewGuid`, `Random` (unseeded), `Environment.TickCount` — any of these in the
  sim makes two runs disagree on time-dependent values. A poison: call one and
  fold it into state; assert the harness catches it.
- **Reading uninitialized or stale memory.** A struct field not reset between
  ticks, a buffer not cleared. Subtle; a poison is harder to construct cleanly,
  but a deliberately-uninitialized field is the shape.
- **Floating-point that escapes the guard.** Unlikely given Ticket 1's IL-reading
  guard, but if some path is added the guard doesn't cover (e.g. a new assembly,
  reflection-emitted code), a float could slip in. Worth one poison test that
  *would* be caught by the guard too, as defense-in-depth — but frame it as "this
  also tests the guard," not as the harness's primary poison.

**The point:** pick a poison from the *iteration-order* or *non-deterministic-
call* categories, not the float category. Those are the divergences the harness
uniquely exists to catch, and a float poison would silently test the wrong layer
while looking like it tests the right one.

## What the harness actually does, concretely

The seam is ready (Ticket 2): `MatchStateHash.Compute(state)` folds a tick to a
`ulong`; `MatchStateHash.Seed` + `Fold` let a whole-match replay fold with the
same mixing. So the harness is, in outline:

1. Take a recorded input stream (the `ScriptedMatch` Ticket 2 built).
2. Run the sim to completion on x86, folding every tick's hash into a match hash
   via the shared mixing.
3. Run the same stream on arm64, same folding.
4. Assert the two match hashes are equal.
5. (Stronger, optional) Assert *per-tick* hashes match at sampled ticks, so a
   divergence is locatable to a tick, not just "somewhere in 3000 ticks."

The per-tick option is worth doing — it's the difference between a desync you
can bisect and one you can't (the MatchStateHash comment already says this).
Ticket 2's `ScriptedMatch` is the recorded stream; the harness replays it on both
architectures.

## The keystone discipline: it stays green forever

Two consequences of "stays green forever" that shape the design:

- **It runs on every commit, on both architectures, in CI.** Not a manual check.
  The x86 leg and the arm64 leg both exist in the workflow already; Ticket 3
  adds the harness to both.
- **When it goes red, that's the most important signal in the project.** A red
  keystone means a desync was introduced — fix it before anything else. Never
  mark it green-by-exception or weaken the assertion to make it pass. If it's
  red, find the divergence; if you can't find it, that's the signal to stop and
  surface it, not to push past.

## What "done" means for Ticket 3

- The harness runs in CI on both x86 and arm64, replaying a recorded input
  stream, asserting match-hash (and ideally per-tick-hash) agreement.
- It's green on the clean sim.
- Its poison test (from the iteration-order or non-deterministic-call category)
  fails red when the poison is present — proving the harness catches a real
  divergence the float guard wouldn't.
- The fairness-symmetry tests from Ticket 2 sit alongside it, guarding the
  property the harness is blind to.
- The harness is documented well enough that the next person reading CI output
  understands what a red keystone means and what to do about it.

The keystone is the project's truth-machine. Build it to catch the divergences
that are actually possible in a fixed-point C# sim — not the ones the float guard
already handles.
