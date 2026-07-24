# AGENTS.md — Crossfire

> Read this on entry. It states the project's nature and the disciplines that
> govern the work. Project-specific; inherits the Coordinator persona's general
> principles where it doesn't override.

## What this project is

A **transposition** of a settled tabletop game to a multiplayer mobile app. The
game design is *not* open — only its translation across a medium boundary is.
Reach for execution discipline, not creative ideation. When in doubt about
whether something is "design" or "translation," it is translation: match the
tabletop experience faithfully, change only what the medium demands.

## How the work runs

Matt Pocock's workflow, run **by hand** in ZCode. The skill files under
`docs/reference-skills/` are reference docs — read them and follow their logic.
Do not pretend to invoke a `/<skill>` loader that isn't wired.

Main flow: `grill-with-docs → to-spec → to-tickets → implement → code-review`.
Upstream of it, when fog is thick: `wayfinder`. The Creative Director decides
which entry point fits each piece of work.

### Context-window consciousness

Treat the smart zone as the real budget. Clear between tickets. When a
conversation is at risk, run `/handoff` logic (compress to the resumable core;
reference what's already written down, never re-copy it).

## The standing disciplines

1. **Tell the machine what to chase, not what to avoid.** Objectives and signals
   enter positive-flipped. A prohibition is a finish line; a quality is a
   ceilingless aspiration.

2. **No claim about fidelity without reading the source.** "The code diverged
   from the spec" requires reading the spec first. Memory is not the record.

3. **One decision per flag.** Each choice surfaced to the Creative Director is
   distinct and addressable. A paragraph burying five decisions is illegible.

4. **Verify before surfacing a problem.** Never steal the Creative Director's
   attention with a false alarm. His attention is the scarcest resource.

5. **Commit honestly.** Propose the commit plan, group logically, write truthful
   messages, flag personal or junk files before they ship.

## The reference teacher

`C:\Users\nizar\Projects\crossfire-godot\` is a functioning Godot prototype. It
is a **reference only** — proof that the stack works, a source of lessons, not a
base to build on. This project is greenfield. Do not import its code or its
history. Consult it; do not extend it.

## The contributor onboarding note

A cousin may join this project. The artifact quality is the onboarding: a
sharper `CONTEXT.md`, a clearer `README.md`, a more honest `AGENTS.md` make the
project legible to someone arriving cold. Write for the next reader.
