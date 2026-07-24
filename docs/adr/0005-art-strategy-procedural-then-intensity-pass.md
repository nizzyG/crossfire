# ADR-0005: Art strategy — procedural now, intensity pass later (Ticket 12)

- **Status:** Accepted
- **Date:** 2026-07-24
- **Decider:** Creative Director (with Coordinator synthesis)

## Context

The question arose during the Ticket-1 polish window: what is the plan for art
assets — the physical gameboard, the guns, the pucks, all visual production?

Three things are genuinely separate and get separate answers:

1. **The physical Crossfire set (reference).** The 1971 Ideal tabletop *is* the
   canon; we don't need to acquire one to port the rules (rulebook + BGG record +
   gameplay accounts suffice). But a physical set in hand would materially help
   the motion-control *feel* work (ADR-0003) — holding the actual reload-under-
   fire tension beats reading about it. A used set is cheap and common. **Not
   blocking; acquire when motion-control playtest approaches (Tickets 7–8).**
2. **The art *as rendered in the game* (production).** The real open decision —
   settled by this ADR.
3. **The pucks specifically.** Canonical, not decorative — the Milton Bradley
   edition defined the triangle + star; they're load-bearing for feel (spin on a
   ball bearing, ricochet differently). Their *shapes* port trivially; their
   *look* is part of the art pass. Never treat the pucks as optional or generic.

## The prototype's precedent

"Octofire Arena" generates **all its visuals in code** — the board, rails,
cannons, pucks, lighting, and materials are all procedural (`SurfaceTool` /
`StandardMaterial3D` calls; zero imported art assets, no `assets/` folder). This
was deliberate and has real consequences for the port: it keeps visuals
deterministic-friendly (geometry is data, not baked textures that might render
differently) and requires no art pipeline.

## Decision

**Path C: procedural now, intensity pass later.**

- **v1 (Tickets 0–11): procedural/code-generated art** — rebuild the prototype's
  approach in Unity. Meshes from code, materials from code, procedural lighting.
  The Senior Codesmith owns all of it; no asset pipeline; visuals stay
  deterministic-friendly. This produces functional, honest "programmer art."
- **Ticket 12 (new): a dedicated art/intensity pass**, after the v1-proof
  (Ticket 11) but before any release framing. Real materials, lighting, VFX,
  screen-shake polish, the post-processing that sells the 90s-commercial chaos.
  Informed by playtest of the functional core.

## Reasoning

- **The v1 definition of done is "two phones play a full match without desync,
  with motion controls" — not "looks like the commercial."** Chasing art quality
  before the netcode is proven is the classic indie trap: beautiful desync. The
  core risk (determinism + lockstep feel + motion-control separation) must retire
  first.
- **But the brand's core asset IS the intensity (ADR-0003).** So we can't ship
  programmer art as the final identity either. The art pass has to be a
  *planned, sequenced* stage, not an afterthought or a hope.
- **Separating the two keeps each honest.** Functional-procedural during v1 keeps
  the Senior Codesmith unblocked and the visuals deterministic. The intensity
  pass later gets full attention on feel, informed by a real playable core.

## The open sub-decision (deferred to Ticket 12): who makes the art

The intensity pass needs a real answer the codesmith alone can't fully provide.
Three options, to be decided when Ticket 12 approaches:

- **(a) Strong-procedural / clean-minimalist aesthetic** — lean into a designed
  look the codesmith *can* nail. Ships; doesn't fully reach the 90s-commercial
  energy. Honest ceiling.
- **(b) Commission/befriend an artist** for the intensity pass. Reaches the
  brand energy; adds a human collaboration and cost.
- **(c) AI art-generation** for textures/concepting. Fast, cheap; IP/licensing
  caveats to navigate.

This sub-decision is deliberately left open — it depends on the project's state,
budget, and the Creative Director's network when Ticket 12 is in range. Decide
then, not now.

## Consequences

- **v1 ships with intentional procedural art.** It is *not* a failure or a
  shortcut — it is the sequenced plan. The README and the Senior Codesmith's
  framing must treat the visual baseline as deliberate and temporary, so no one
  reads "programmer art" as a dropped ball.
- **Ticket 12 is added** to the ticket sequence: the art/intensity pass, blocked
  by Ticket 11 (the v1 proof).
- **No art pipeline is built during v1** — no asset store, no texture imports, no
  LOD work. Keeps v1 lean and the sim deterministic-friendly.
- **The pucks (triangle + star) are canonical identity**, not placeholders. Their
  shapes port in Ticket 2; their visual treatment lands in Ticket 12.

## What this resolves

The "what about art" question is now a sequenced decision, not an open anxiety.
v1 = procedural and functional; post-v1 = a dedicated intensity pass with its
own ticket and its own (deferred) who-makes-it decision.
