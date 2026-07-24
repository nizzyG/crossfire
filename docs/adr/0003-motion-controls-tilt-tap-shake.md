# ADR-0003: Motion controls — tilt to aim, tap to fire, shake to reload

- **Status:** Accepted
- **Date:** 2026-07-24
- **Decider:** Creative Director (idea + direction); Coordinator synthesis

## Context

The hardest open *design* question of the port: how does the canonical reload
economy — finite ammo, one-hand bottleneck, reload-under-fire tension — translate
to a touch screen? (See CONTEXT.md "reload-on-touch translation.") The
Coordinator's first pass proposed a hold-to-reload button scheme. The Creative
Director proposed motion controls instead.

The Creative Director's framing: the brand's core asset is not the rules but the
**intensity** sold by the 90s commercial campaign. Motion controls are his
modern/mobile translation of that chaos — the thing that turns "wouldn't it be
cool to play Crossfire on mobile" into "I know *how* we can."

## The vibe (verified)

The 90s Milton Bradley commercial is a genuine cultural artifact, not invented
nostalgia. Across dozens of independent threads: *"You'll get caught up in the...
CROSSFIRE!"* lives rent-free in a generation, 30+ years on. The commercial was
post-apocalyptic, hyper-kinetic, a losing kid seemingly cast into hell. Meme
consensus: "the most intense music for a board game ever"; a recurring lament
that "the concept of Crossfire should've gone beyond just a commercial and board
game."

→ **The brand's core asset is the intensity, not the rules.** A faithful rules
port that feels sterile betrays the brand more than a loose-rules port that
captures the chaos. Chasing the vibe is aiming at the real prize.

## Decision

**Primary control scheme: motion controls.**
- **Tilt to aim** (gyroscope) — continuous aim of the fixed cannon.
- **Tap to fire** — discrete shot per tap.
- **Shake to reload** (accelerometer) — a quick pump drops a couple balls into
  the chamber; an extended shake reloads more. Reload yield scales with effort,
  mirroring the tabletop's physical labor.

## Why it's the right call

1. **It embodies the one-hand bottleneck instead of simulating it.** The canon's
   economy runs on "two hands: one fires, one reloads; can't do both at once."
   On a phone, shaking to reload *destabilizes your tilt-aim* — reloading makes
   you vulnerable by the physics of the input, not by an abstracted cooldown.
   This is more faithful than any button scheme (which the Coordinator had
   wrongly led with). The conflict is the mechanic.
2. **It puts the player inside the brand's chaos.** A player physically shaking
   their phone to reload while tilting to track a puck *looks and feels* like the
   commercial. Motion controls are how the kinetic energy the campaign sold
   becomes something the player enacts, not just watches.
3. **Effort-scaled reload has strategic depth.** Quick pump vs. extended shake =
   stay-in-the-fight vs. bought-a-moment. That's the canonical economy's
   fire-rate/reload-rate trade, expressed through the body.
4. **Acceptance is backed by evidence.** Academic gesture-UX study: players were
   objectively slower with motion controls but *preferred* them (29% vs 14% over
   touch). For a game selling intensity over efficiency, that trade is a feature.

## Caveats (accepted, not hidden)

- **Tilt-aim vs. shake-reload signal separation is real engineering.** Detecting
  a reload-shake without polluting the gyro aim signal is harder than separating
  aim-from-rest. Octofire's `input_handler.gd` already has dead-zone + low-pass
  filtering; the shake/aim separation needs more. **→ Prototyping question.**
- **Physical-context fragility.** Motion is great held upright, awkward lying
  down / on transit / for some motor-limited players. **→ A first-class touch-
  fallback control scheme is mandatory**, not a buried setting. Must be playable
  one-handed on a bus.
- **Social spectacle.** Shaking your phone is loud and physical — a strength in
  the right setting, a barrier in a quiet one. Accepted as the trade the concept
  buys into; the game is most itself where kinetic chaos is welcome.

## Consequences

- **The control scheme is now a defining feature, not a layer.** It shapes the
  feel, the marketing, and the identity. "Crossfire you shake your phone to
  play" is the elevator pitch.
- **Prototype-first for the feel.** The tilt/tap/shake interaction is a
  runnable question, not a spec-able one. Goes into the build plan as: prototype
  the motion scheme, playtest the aim/shake separation, iterate before locking.
- **Touch fallback is a v1 requirement**, designed in parallel, not deferred.
- **Accessibility** is a standing lens (a cousin may join; write controls docs
  for the next reader). Motion helps some players, hinders others — the fallback
  serves both.

## What this resolves

The "reload-on-touch translation" open question in CONTEXT.md is now **decided:
shake-to-reload, with effort-scaled yield**, as part of the motion-control
primary scheme. Removed from the open list.
