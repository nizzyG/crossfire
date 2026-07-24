# Fixed-point translation notes — prototype float ops → Q48.16

> Upstream prep for Ticket 2 (the deterministic simulation core). The prototype
> (`crossfire-godot`) is float-based; Ticket 2 ports it to Q48.16 (ADR-0004).
> This document maps the **float-heavy and physically-subtle operations** so the
> re-tuning friction is pre-mapped, not discovered mid-port. Written by the
> Coordinator during the Ticket-1 polish window; not a spec, a *guide*.
>
> Read this when you start Ticket 2. It will save you the "how do I express *this*
> in Q48.16" dead-ends.

## The backbone: multiply and divide (get these exactly right)

Q48.16 values are 64-bit ints scaled by 2¹⁶ (65536). The format conversions and
the two scaling ops are where every other op's correctness comes from.

- **Raw → Q48.16:** `q = (int64)(raw * 65536.0)` — but do this only for
  *constants at authoring time*, never at runtime in the sim. Runtime floats are
  forbidden (Ticket 1's guard).
- **Q48.16 × Q48.16:** multiply the raw ints (128-bit intermediate), then shift
  right by 16 to return to Q48.16. **Use a 128-bit intermediate** (`System.Int128`
  where available, or `ulong`/`BigInteger` carefully) — two Q48.16 values each
  up to ~9.2e18 would overflow 64-bit on multiply *before* the shift. This is the
  #1 place to introduce a silent overflow bug. In C#/.NET 8, `Int128` is
  available; use it.
  - Example: `(a * b) >> 16` is wrong if `a*b` overflows int64. Correct:
    `(int64)(((Int128)a * (Int128)b) >> 16)`.
- **Q48.16 ÷ Q48.16:** `(a << 16) / b` — shift the dividend up *first*, then
  divide. Watch for the dividend overflowing on the left shift if `a` already
  uses the top integer bits (Q48.16's 48 integer bits leave only 16 bits of left-
  shift headroom — exactly enough, no more). Use Int128 intermediate here too:
  `(int64)((((Int128)a) << 16) / b)`.
- **Q48.16 × integer:** just multiply — no shift (the integer isn't scaled).

**Test these two ops to death in Ticket 1.** They are the spine. A subtle error
here corrupts everything downstream and Ticket 3's harness catches it only after
the fact.

## sqrt — needs an integer algorithm

`distance := sqrt(dist_sq)` appears in collision detection (`_resolve_projectile_
pair`) and in `nearest_point_on_polygon`. Float `sqrt` is non-deterministic
across platforms. Use an **integer sqrt** that operates on the Q48.16 value
directly — bit-by-bit (Newton's method on integers, or the classic
`isqrt` digit-by-digit). Because `dist_sq` is Q48.16² (= Q96.32 effectively),
the sqrt input is a wide value; the result is Q48.16. **This is the second-most-
subtle op** — get the scaling right: sqrt of a Q48.16² value returns Q48.16, so
no shift. Verify with known distances (3-4-5 triangle) on x86 and ARM.

## sin / cos — table-based, the precision decision

Used in: aim-to-target (`atan2` too — see below), triangle/star puck outline
generation (`-PI*0.5 + TAU*i/n; cos, sin`), and `rotated()` (which is
`cos*x - sin*y, sin*x + cos*y`).

- **Use lookup tables.** A 4096-entry table of Q48.16 sine values across [0, 2π)
  gives ~0.087° angular resolution — likely plenty for puck spin and aim. The
  table is computed *at authoring time* (you can use floats to generate it,
  offline, once) and stored as constants. Runtime lookups are pure integer
  (index into the table by scaled angle). Fully deterministic by construction.
- **`atan2`** (used in `bottom_aim_to_target`/`top_aim_to_target`) — this is the
  aim calculation. Two options: (a) a table-based atan2 approximation (index by
  octant, interpolate), or (b) since aim is *input-derived and locally
  predicted* (ADR-0003, ADR-0002's local-aim-prediction clause), consider whether
  the authoritative sim even needs atan2 — the aim angle might arrive as an
  input (a Q48.16 angle the player's tilt produced) rather than being computed
  from a target. **Open design question for Ticket 2/7:** is aim an input or a
  computed value in the sim? Lean: input. If so, atan2 may not be in the sim at
  all — it's a presentation/input-layer concern. Resolve this before porting it.

## The collision routines — what changes, what stays

### `_resolve_projectile_pair` (projectile vs projectile) — moderate
The impulse-based elastic collision. Ops: `length_squared`, `sqrt`, vector
subtract/dot, scalar mul, the impulse formula
`-(1+e)*speed / (1/m_a + 1/m_b)`. Translation is mechanical once mul/div/sqrt are
solid. The `(1.0 / maxf(mass, 0.001))` inverse-mass pattern: precompute
inverse masses as Q48.16 constants (avoid runtime division). Restitution `e` is
a Q48.16 constant. **No surprises here beyond the backbone ops.**

### `_resolve_puck_pair` (puck vs puck) — easy
Equal-mass impulse, simpler than projectile-pair. No restitution even.
Mechanical translation.

### `collision_response` (projectile/puck vs board wall) — moderate
Polygon-edge reflection. Uses `.normalized()` (a div by length — needs the
integer sqrt), dot, scalar mul. The `+ 0.002` positional nudge and the
restitution factor are Q48.16 constants. Mechanical once sqrt/normalize exist.

### ⚠️ `puck_projectile_response` (puck vs projectile) — THE HARD ONE
This is the most physically complex routine in the sim and the one to budget
real care on. It models a projectile striking a spinning polygonal puck,
transferring both linear and angular impulse based on where on the puck the hit
lands (center → linear; edge → spin). Operations that need careful translation:

- `.rotated(-puck_angle)` — rotation: needs sin/cos (table lookup). Puck spin
  makes this per-collision, so it's on the hot path.
- `nearest_point_on_polygon` — calls `sqrt` (via `distance_squared_to` → distance)
  and `.normalized()`. Already mapped above.
- `lerpf(1.0, 0.18, edge_factor)` and `lerpf(0.15, 3.1, edge_factor)` — linear
  interpolation between constants. In Q48.16: `a + ((b - a) * t >> 16)`. The
  constants (0.18, 3.1, etc.) are tuned *feel* values from the float prototype —
  **re-tune them in playtest, don't assume they survive the format change
  unchanged.** 16 fractional bits (~5 decimal places) should preserve them, but
  verify the edge-spin feel hasn't drifted.
- `lever_global.cross(impulse)` — 2D cross product (scalar). Mechanical.
- `polygon_support_extent`, `polygon_moment_of_inertia` — precompute these per
  puck *once* at spawn (they're constant for a given puck shape), not per
  collision. In the prototype they're recomputed; in fixed-point, **cache them as
  Q48.16 fields on the puck state.** This is both a determinism aid (fewer ops)
  and a perf win.
- The `0.84` and `0.42` damping factors on the reflected velocity — feel
  constants, re-tune in playtest.
- `+ 0.025` positional separation — Q48.16 constant.

**The risk in this routine isn't determinism (integer ops are deterministic) —
it's *feel*.** The float prototype was tuned until the puck spin felt right; the
Q48.16 port may need re-tuning of the ~6 feel constants. Ticket 2's definition of
done is "deterministic," but the *playable* bar is "feels like Crossfire," which
is Ticket 8/11 (playtest). Don't over-invest in feel-tuning in Ticket 2 — get it
deterministic and *roughly* right, defer fine feel-tuning to when there's
presentation + playtest (Ticket 10).

## Polygon containment & geometry — mostly integer-friendly

`point_in_polygon_points`, `is_inside_octagon`, `vertical_span_for_x`,
`horizontal_span_for_y` — these are comparisons, adds, muls, and one division in
the point-in-polygon ray-cast. Translate mechanically. The board polygon
vertices are Q48.16 constants. **The octagon-vs-rectangle board-shape decision
(CONTEXT.md) belongs here** — the prototype uses an octagon; decide at Ticket 2
whether to keep it (Octofire identity) or go rectangle (canon-faithful). Low
stakes; record the choice.

## What does NOT need porting (presentation-layer, stays float)

Per ADR-0002's float-presentation clause, these are NOT in the deterministic sim
and stay in float/Unity space:
- Mesh generation (`_extruded_puck_mesh`, `_polygon_mesh`, etc. in `arena.gd`) —
  rendering only.
- Camera shake, hit-stop *visual* freeze, particles — presentation.
- The aim UI / tilt input sampling (gyro/accelerometer) — input layer; produces
  Q48.16 inputs for the sim but is itself float.

**The seam:** input/presentation produce/consume Q48.16 values at the boundary,
but their internal math is float. Only the sim is fixed-point. Keep that seam
clean — Ticket 3's harness polices the sim side of it.

## Summary for the forge (Ticket 2)

1. **Nail mul/div/sqrt first** — they're the spine; everything inherits their
   correctness. Use Int128 intermediates. Test exhaustively.
2. **Sin/cos: lookup tables**, generated offline. Decide if atan2 is even in the
   sim (aim-as-input may remove it).
3. **`puck_projectile_response` is the hard one** — budget care; precompute
   support-extent and moment-of-inertia per puck; expect to re-tune ~6 feel
   constants in playtest, not in Ticket 2.
4. **Board shape (octagon vs rectangle):** decide at the ticket, record it.
5. **Don't port presentation** — mesh gen, camera, particles stay float. Keep the
   seam clean.

The prototype's *design* ports cleanly; the *feel* is re-earned in playtest.
Determinism is Ticket 2's job; feel is later.
