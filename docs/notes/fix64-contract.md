# The Fix64 contract — what the fixed-point library guarantees

> Companion to [`fixed-point-translation-mapping.md`](fixed-point-translation-mapping.md).
> That note says *how to port* the prototype's float physics to Q48.16. This one
> says *what the library does* once you get there — the behaviours you can rely
> on, the ones you must not assume, and the decisions made while building it
> that are not in an ADR because they are smaller than one.
>
> Written during Ticket 1, for whoever picks up Ticket 2. Not a spec; a contract.

## The shape of it

`Crossfire.Sim.FixedPoint`, in the engine-independent simulation package:

| Type | What it is |
|---|---|
| `Fix64` | The Q48.16 scalar. A signed 64-bit integer scaled by 2^16. |
| `Fix64Math` | Abs, Sign, Min, Max, Clamp, Lerp, Floor, Ceiling, Truncate, Round, FloorToInt, Sqrt. |
| `Fix64Trig` | Sin, Cos, and the constants Pi, TwoPi, HalfPi. |
| `Fix64Vector2` | The 2D vector: arithmetic, Dot, Cross, Length, LengthSquared, Normalized, Distance, Lerp. |
| `Fix64TrigTables` | Generated sine data. Internal. Do not edit by hand. |
| `UInt128Raw` | The 128-bit intermediate behind multiply, divide and square root. Internal. |

## The five things to know before writing sim code

### 1. Everything truncates toward zero

Multiplication, division, `Lerp`, `FromFraction` — all discard what falls below
2^-16 rather than rounding to nearest or flooring. `Round` breaks halves away
from zero to match.

Truncation was chosen because it is the only one of the three rules that is
odd-symmetric: `(-a) * b` is exactly `-(a * b)`. Crossfire's board is mirrored
between the two players, and a rule that treated negative coordinates
differently would give one half of the board physics the other half does not
have — a fairness bug that no desync test would ever catch, because both peers
would compute the same wrong thing.

**What this does not buy you.** Truncation is not invariant under translation
the way flooring is: `trunc(5 - 0.5)` is 4 while `5 - trunc(0.5)` is 5. An
identity that reaches a value from a shifted starting point is *not*
automatically preserved. This is not hypothetical — it is exactly how the first
draft of `Fix64Trig` lost the oddness of sine by one raw step, and the fix was
to arrange the symmetry structurally rather than argue it from the rounding
rule. If something must hold exactly, build it so it cannot do otherwise, then
assert it over a sweep.

### 2. Overflow throws; it never wraps

Every operation that can leave the range raises `OverflowException`. This is
deterministic — both peers reach it on the same tick — and it is loud, which is
the point. ADR-0004 chose Q48.16 for headroom the sim cannot plausibly exhaust
(±140 trillion against a board about 30 units across), so reaching it means a
defect worth stopping for, not a value worth saturating.

Divide by zero throws `DivideByZeroException`. Square root of a negative throws
`ArgumentOutOfRangeException` — there is no NaN in this format and inventing one
would be worse than stopping.

### 3. The raw value is never `long.MinValue`

The range is held symmetric: `Fix64.MinValue` is `-Fix64.MaxValue`, and
`FromRaw` rejects the one value below it. That costs a single representable
number out at 1.4e14 and buys total negation and absolute value — neither can
fail, so no caller has to guard them.

### 4. `Length()` and `LengthSquared()` do not agree to the last bit

`Length()` sums the component squares in 128 bits and takes the root there,
truncating once. `LengthSquared()` squares each component in the format,
truncating twice. Comparing `LengthSquared()` against a squared threshold is
sound and is the cheap path collision detection should use. Comparing it against
`Length() * Length()` can differ by a step, and nothing in the sim should depend
on that.

`Normalized()` on a zero-length vector returns zero rather than throwing —
coincident bodies are ordinary in a collision solver. A caller that needs a real
direction there has to choose one itself.

### 5. Sine is exactly odd, cosine exactly even — and there is no `Atan2`

Both read a 4096-entry table by the angle's magnitude and apply the sign
afterwards, so `Sin(-x) == -Sin(x)` and `Cos(-x) == Cos(x)` hold to the bit
rather than to a tolerance. `Cos` offsets by a quarter *table*, not by `HalfPi`,
so it does not inherit the rounding error of representing pi/2.

Accuracy is better than the format can express — interpolation error is about a
fiftieth of the last bit — so treat the table as exact and stop worrying about
it.

Note that `TwoPi != Pi + Pi`. Each constant is independently the nearest Q48.16
value to the real one, and they land a step apart. Angle reduction is automatic
and costs nothing, so there is no reason to normalise an angle before calling.

**`Atan2` is deliberately absent.** The translation mapping flags an open
question — whether aim arrives as a player input or is computed from a target —
and until that is settled for Ticket 2/7, adding one would be guessing at a
shape. If the sim turns out to need it, that is a decision to make, not a gap to
fill in passing.

## Authoring constants

Write them as ratios, not decimals:

```csharp
// The prototype's restitution of 0.82.
private static readonly Fix64 Restitution = Fix64.FromFraction(82, 100);
```

`FromFraction` truncates toward zero like everything else. `ToString()` renders
the *exact* value — every Q48.16 number terminates within sixteen decimal digits
— so a constant that did not survive the format change says so plainly rather
than rounding away its own evidence.

The mapping note's warning stands: the prototype's ~6 feel constants are tuned
float values, and Q48.16 preserving them numerically does not mean the puck
still *feels* right. That is Ticket 10/11's problem, in playtest, not Ticket 2's.

## What the guard permits

`FloatFreeAssemblyGuard` fails the build if floating-point arithmetic reaches
`Crossfire.Sim.FixedPoint` at run time. It reads compiled IL, not source text,
so it catches floats that never look like one — `(long)Math.Sqrt(value)` has no
float token in it and is caught by the conversion and the call target.

It deliberately allows arithmetic the compiler folds away at build time. That
computation happens once, on one machine, and leaves an integer behind; there is
nothing left at run time to diverge. Authoring a constant that way is fine.
Reaching a float while the simulation is running is not.

**Ticket 2 should widen the guarded namespace** from `Crossfire.Sim.FixedPoint`
to the whole simulation as soon as sim types exist. The guard takes the prefix
as a parameter; it is one string in
`dotnet/Crossfire.Sim.Tests/Guards/FloatFreeAssemblyGuardTests.cs`.

## The golden-vector hash

`Fix64GoldenVectors` runs every operation across a fixed spread of inputs and
folds the results into one number, asserted against a committed constant on both
the x86 and ARM continuous-integration legs.

This exists because "green on both" is weaker than it sounds — two runs can both
pass while disagreeing about the last bit of every square root. Comparing both
against a number written down in advance is what makes it an agreement rather
than two independent opinions.

If a deliberate change moves the hash, re-derive the constant on purpose and say
so in the commit. It is a cross-cutting invariant; changing it should cost a
sentence.

## Regenerating the trig table

```bash
dotnet run --project tools/Crossfire.Tools.TrigTableGenerator -- Packages/com.crossfire.sim/Runtime/FixedPoint/Fix64TrigTables.cs
```

The generator is the one place in the project allowed to compute with doubles,
because nothing it computes happens at run time. It samples only the first
quadrant and folds the other three out by integer reflection, which is what
makes the table's symmetries exact rather than nearly so.

The committed table is the authority, not the tool. It is verified where it sits
by integer-only invariant tests — symmetry, monotonicity, the Pythagorean
identity — and locked byte for byte by the golden hash. Regenerating is how the
table is *explained*, not how it is trusted.
