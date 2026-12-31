# Seamless Orientation Recovery Design

## Scope

This document records the current orientation-recovery baseline after the host capture pipeline was simplified to `FinalCompositedFrameCopy` only.

The goal is:

- keep the same `sessionId` / peer during mobile portrait-landscape changes whenever possible
- re-synchronize host output resolution with the mobile display inside the same session
- fall back to continuity-first stable-stream behavior if dynamic reconfigure fails
- use full restart only as the last resort

No wire-protocol or public setting changes are required for this baseline.

## Previous baseline

The previous prototype treated orientation recovery like this:

- host kept the session-start stream resolution
- Android adapted playout with `FIT/FILL`
- restart happened only when stable-stream continuity was ineligible

That reduced interruption, but it left `AutoMobileAspect` only partially truthful because the host stream resolution no longer tracked the mobile orientation after session start.

## Current baseline

The current baseline is:

1. `FinalCompositedFrameCopy` is the only host capture path.
2. Active `AutoMobileAspect` display change first attempts **dynamic video reconfigure**.
3. Android authoritative `hello` uses settled actual display metrics, and one physical transition is allowed to produce only one authoritative display change after flap suppression.
4. `ReplaceTrack()` is treated as an intermediate milestone, not final success.
5. If dynamic reconfigure cannot start, cannot stage a healthy first frame, or cannot prove fresh decode/render after track replacement, the host keeps or rolls back the old stream and falls back to **stable-stream continuity**.
6. Full restart remains the **last resort** for unhealthy session cases.

## Why this direction

This is structurally better than the old stable-stream-first prototype because:

- `AutoMobileAspect` becomes more honest again
- editor/GameView, host capture, and remote device orientation use the same current display truth
- `FinalCompositedFrameCopy` gives one capture backend to reason about instead of several fallback-specific codepaths

## Implemented orientation recovery order

1. Android sends settled `hello` with the new display signature.
2. Host `SessionRouteCoordinator` evaluates the change.
3. If the session is healthy and `AutoMobileAspect` is active, host queues `dynamic_reconfigure`.
4. `WebRtcHostSession` stages:
   - new target resolution
   - new final-frame capture textures
   - new `VideoStreamTrack`
5. When the staged capture path produces its first valid copied frame, host calls `RTCRtpSender.ReplaceTrack(newTrack)` and records `orientation_dynamic_reconfigure_track_replaced`.
6. Host then waits for fresh client decode/render evidence that is newer than the reconfigure start point.
7. Only after that evidence arrives does host record `orientation_dynamic_reconfigure_ready` and dispose the old track and textures.
8. If staging, replace, or post-replace validation fails, host keeps or rolls back the old stream and logs `orientation_dynamic_reconfigure_fallback_stable_stream_started`.
9. Rollback is only considered successful after fresh decode/render pong evidence arrives, at which point host records `orientation_dynamic_reconfigure_fallback_stable_stream_ready`.
10. If rollback validation also times out, host records `orientation_dynamic_reconfigure_fallback_restart`.
11. If the session is already unhealthy or restart is already pending, host skips reconfigure and uses restart-last-resort.

## Authoritative flow

```mermaid
sequenceDiagram
    participant A as Android
    participant H as Host HandleHello
    participant C as SessionRouteCoordinator
    participant S as WebRtcHostSession
    participant R as Android Renderer

    A->>H: settled hello(actual screenWidth/screenHeight)
    H->>C: EvaluateDisplayChangeTransition()
    alt Dynamic reconfigure eligible
        C-->>H: DynamicReconfigure
        H->>S: TryBeginVideoOutputReconfigure(...)
        S->>S: stage new textures + new VideoStreamTrack
        S->>S: wait first staged final-frame copy
        S->>S: ReplaceTrack(newTrack)
        S-->>H: orientation_dynamic_reconfigure_track_replaced
        H->>R: send immediate validation ping burst
        H->>H: wait fresh decode/render pong evidence
        S-->>H: orientation_dynamic_reconfigure_ready
        H-->>R: same peer/session, new stream resolution arrives
        R->>R: recompute FIT/FILL from new stream aspect
        R->>R: keep provisional settling_fit before FILL
    else Stable-stream fallback
        C-->>H: StableStreamFallback
        H-->>R: keep old stream alive, recompute FIT/FILL only
        R->>R: keep provisional settling_fit before FILL
    else Last resort restart
        C-->>H: RestartLastResort
        H->>H: QueueDeferredSessionRestart(display_change)
    end
```

## Current fallback rules

- `dynamic_reconfigure`
  - first choice for healthy `AutoMobileAspect` sessions
  - host stream resolution is re-synchronized inside the same peer/session
  - one physical transition is settled to one authoritative display change before reconfigure starts
  - `ReplaceTrack()` success alone does not complete recovery; host sends a short validation ping burst and waits for fresh decode/render pong evidence before declaring `ready`
- `stable_stream`
  - first fallback if reconfigure cannot complete safely, or if post-`ReplaceTrack` decode/render continuity is not proven in time
  - keeps continuity and lets Android continue using `FIT/FILL`
  - `FIT` keeps the full frame visible and can leave bars
  - `FILL` reduces bars by cropping outer edges
  - `settling_fit` is used as a conservative provisional mode so transient renderer/frame aspect matches do not immediately zoom/crop the picture during transition recovery
- `restart`
  - only if the session is already unhealthy or restart is explicitly required

## Constraints preserved

- no new control message types
- no extra probe or media ports
- no new editor/public runtime settings
- Android `FIT/FILL` policy remains useful, but now primarily as playout adaptation and fallback continuity policy

## Current UX baseline

- orientation recovery path is now surfaced as user-facing status text:
  - `dynamic_reconfigure`
  - `stable_stream`
  - `restart`
- flap-suppressed intermediate signatures are not user-facing outcomes; only the final settled recovery path is exposed
- layout mode is also surfaced as user-facing status text:
  - `settling_fit` while Android is intentionally holding full-frame visibility before committing to fill
  - `FIT` for continuity/full-frame visibility
  - `FILL` for same-aspect fullscreen or reduced bars with crop
- no public fullscreen layout setting is added in this baseline.

## Remaining deferred work

- optional fullscreen layout preference only if users still find the `FIT/FILL` policy ambiguous in real usage
