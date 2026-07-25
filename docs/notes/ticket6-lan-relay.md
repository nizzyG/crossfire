# Ticket 6 — the LAN relay (transport-agnostic seam)

> Light prep. Ticket 6 is "the simplest thing that connects two players," and the
> Creative Director's decision is: **test locally on home wifi first, no VPS yet.**
> This note records that decision and frames the ticket so the Codesmith doesn't
> reach for infrastructure that isn't needed.

## The decision: LAN relay on the dev machine, not a VPS

For Ticket 6, the relay runs as a small process on the dev PC, and the two test
devices (iOS + Android) connect to it over the home LAN. Reasons:

- **It's the simplest thing.** The spec defines Ticket 6 as the thinnest transport
  that lets two devices exchange lockstep inputs. A LAN relay on your own machine
  is that, with no account, no cost, no upkeep, no vendor SDK.
- **It matches the prototype's established pattern.** `crossfire-godot`'s
  README_DEV.md already documents exactly this shape: a backend on the PC,
  `tools/export_android_debug.ps1 -NakamaHost <PC-LAN-IP>`, and a Windows Firewall
  inbound rule on the port. The Godot version used Nakama; ours uses a dumb
  forwarder. Same topology, simpler server.
- **Near-zero LAN latency is its own useful test condition** — it isolates "does
  the transport work at all" from "does it survive bad networks," which is a
  *later* question (trinity risk #2 is real mobile conditions, not LAN).

## What Ticket 6 does NOT prove (be honest about this)

LAN testing doesn't exercise carrier NAT, cellular jitter, mobile-network latency
spikes, or packet loss. It proves "two devices exchange lockstep inputs over a
real socket" — Ticket 6's actual bar — not "works on cellular." Real mobile-
network verification is deferred (and may warrant a later ticket or a Ticket 6.5
once a VPS/TURN path is chosen for real). Don't let Ticket 6 claim more than LAN.

## The shape: a dumb forwarder + a NetworkInputChannel

The seam is `IInputChannel` (built in Ticket 4, where `SimulatedLink` implements
it for in-process testing). Ticket 6 adds:

1. **A relay server** — a tiny process (tens of lines) on the dev PC. Accept two
   connections, pipe each peer's `InputPacket`s to the other. Reliable ordered
   delivery (TCP or ordered-WebSocket is fine for two players at LAN latency; UDP
   + reliability is overkill for v1-LAN). No matchmaking, no rooms, no auth —
   exactly two slots.
2. **A `NetworkInputChannel`** — the `IInputChannel` implementation that replaces
   `SimulatedLink`, sending/receiving `InputPacket`s over the socket. Everything
   above the seam (`LockstepPeer`, the sim, the keystone) is transport-agnostic
   and should not change.

The relay is interim architecture — explicitly NOT the production transport. When
real mobile conditions matter, this gets replaced by a VPS relay or a managed
service or a WebRTC/TURN stack. Record the relay choice as a note in the ticket,
not an ADR (it's deliberately throwaway).

## The gap-vs-quit question (inherited from Ticket 5)

Ticket 5 modeled *quit* (a player announces they're leaving — travels as input)
and deliberately declined *gap* (a connection drops, nothing arrives). Ticket 6's
transport introduces real gaps: a device on wifi can drop briefly, and the
lockstep peer will stall waiting for input that isn't coming. The minimal answer
for Ticket 6: detect a gap (no packet for N ticks), treat it as a *pause* (both
peers hold, no sim advance — which the keystone-friendly design already does),
and surface "opponent disconnected" rather than guessing. Full reconnect/resume
is a later concern; for v1-LAN, "pause and show disconnected" is the honest
behavior. Don't build reconnect in Ticket 6.

## Device setup notes (from the prototype's playbook)

- PC's LAN IP (not `127.0.0.1` — that's the device itself, as the prototype's
  README_DEV notes).
- Windows Firewall: allow inbound private-network TCP on the relay's port.
- Build debug APK/IPA pointing at the PC LAN IP.
- Two real devices (ideally one iOS + one Android, mixed — that's the eventual
  v1 target, and cross-OS determinism is worth exercising as early as possible).

## What "done" looks like

Two physical devices connect to the LAN relay, play a full match to 3 goals with
motion-or-touch input, agree on the winner at the same sim tick, and disconnect
cleanly — over a real network socket, no in-process simulation. The keystone
stays green (the network replaced the in-process channel; the sim is unchanged,
so determinism is unchanged). If a device drops mid-match, the other pauses and
shows "opponent disconnected" rather than desyncing.
