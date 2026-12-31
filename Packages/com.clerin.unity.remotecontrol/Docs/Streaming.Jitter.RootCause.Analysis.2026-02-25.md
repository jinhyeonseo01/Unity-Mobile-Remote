# Streaming Jitter Root-Cause Analysis (2026-02-25)

This document is a **historical incident / analysis note**.
It records what was investigated and fixed on 2026-02-25, but it is not the canonical source for the current streaming architecture.

## Scope
- Investigated severe stutter/jitter in Unity Host -> Android Companion WebRTC streaming.
- Covered transport, encode/decode pipeline, control-channel reconnect behavior, and runtime frame cadence.
- Included fixes applied during investigation and current residual risk.

## Observed Symptoms
- Jitter spikes were periodic (about 1-4 seconds depending on run).
- In many runs, decode jitter spike `delta` and callback gap `cb_gap` were almost identical.
- Network path looked healthy in instrumented runs:
  - `net_pkt_lost_d=0`
  - very low `net_jitter` (about 1-6 ms)
  - stable low RTT (about 4-8 ms)
- Keyframe pressure was not observed:
  - `video_keyframe_stats:key+0,pli+0,fir+0`
- Some sessions degraded from about 60 fps to about 9-10 fps for extended periods, with tx bitrate collapsing near about 0.43 Mbps, then partially recovering.
- Separate failure mode existed where session restarted without applying remote answer, followed by heartbeat timeout and black screen.

## Hypotheses Tested
1. Bandwidth ceiling too low (`max bitrate`, wired LAN)
- Result: not primary. Wired link had enough throughput; stutter persisted.

2. Target fps too high
- Result: not primary. Lowering 120 -> 60 did not remove periodic stalls.

3. Companion playout buffer behavior (`buffer=0` vs `buffer=1+`)
- Result: not primary for this issue. Stutter pattern persisted even with smoothing buffer changes.

4. Codec/keyframe periodicity (H264 vs VP8, keyframe/PLI/FIR)
- Result: VP8 was worse, but primary periodic stalls were also present on H264.
- PLI/FIR spikes were not present in keyframe stats.

5. Mobile GC as main cause
- Result: not primary. GC counters existed but did not explain sustained periodic cadence collapse by themselves.

6. Renderer sink overhead on companion
- Result: not primary. Decode-only diagnostics still showed periodic decode-callback gaps.

## Instrumentation Added
- Companion decode jitter telemetry payload expanded with stage timers:
  - `cb_gap`, `cb_total`, `cb_pacing`, `cb_profile`, `cb_probe`
  - buffered-mode fields (`enqueue_gap`, `queue_depth`, `drain_wait`, `drain_total`)
  - GC fields (`gc_count`, `gc_time`)
- Main thread ping/pong timing fields:
  - `main_ping_handle`, `main_pong_flush`, `main_pending_pong`, `main_ctrl_send`
- WebRTC inbound network stats probe fields:
  - `net_jitter`, `net_rtt`, `net_pkt_recv_d`, `net_pkt_lost_d`, `net_frames_dec_d`, `net_freeze_d`, `net_jb_*`

## Findings

### 1) Control route mismatch could drop answer and cause black screen
Evidence:
- Cases where `webrtc_starting` was logged but `remote_Answer_applied` did not occur.
- Heartbeat timeout hit a different/old route id in some reconnect windows.

Impact:
- Session started but negotiation completion was silently lost/ignored.

Fixes applied:
- Active route rebind and recovery on reconnect/hello/session messages.
- Stale client send is now treated as failure (`client_not_connected`) instead of silent success.

Files:
- `Runtime/Host/RemoteHostService.cs`
- `Runtime/Signaling/SignalingServer.cs`

### 2) Enabling decode network probe caused blank screen (regression)
Evidence:
- `EnableDecodeNetworkStatsProbe=true` could reintroduce no-video behavior.
- Root cause: `getStats` was requested directly on decode callback path.

Impact:
- Decode/render callback chain could be delayed or blocked.

Fix applied:
- Moved stats polling out of decode callback to scheduled runnable path.
- Added poll scheduling guard and callback cleanup on close/rebind.

File:
- `CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/rtc/RtcClient.kt`

### 3) Remaining core issue is host-side frame cadence collapse (not network loss)
Evidence:
- In degraded runs, host sender stats dropped to about 9-10 fps with low tx bitrate.
- Concurrent companion telemetry still showed low packet loss/jitter and normal RTT.
- `cb_gap` spikes were large while callback internal timings (`cb_total`, etc.) stayed tiny.

Interpretation:
- Periodic/extended stalls happen before or at host frame production/sender cadence, not in companion callback processing and not from packet loss.
- This aligns with host runtime throttling behavior (background/focus/frame policy), plus occasional orientation restart disruptions.

Fixes applied:
- During active streaming:
  - force `Application.runInBackground=true`
  - force `Application.targetFrameRate` to configured target
  - re-assert policy during tick if external code resets it
- Restore previous values when session stops/faults/standby stops.

File:
- `Runtime/Host/RemoteHostService.cs`

## Current Status
- Session route/answer robustness improved.
- Stats probe no longer blocks decode callback path.
- Host runtime policy now explicitly pins background/frame behavior during streaming.
- Residual verification is still required to confirm long-run fps does not collapse in editor workflow.

## Verification Checklist
1. Start stream and confirm logs include:
- `Streaming runtime policy: Application.runInBackground forced to true.`
- `Streaming runtime policy: Application.targetFrameRate forced to ...`

2. During a 3-5 minute run, track:
- host `video_keyframe_stats fps` (should not stick near 9-10)
- companion `net_pkt_lost_d`, `net_jitter`, `net_rtt` (should stay low)
- companion `cb_gap` periodic spikes (should reduce in frequency/severity)

3. Confirm no regression:
- no blank screen when network probe remains enabled
- no `ActiveControllerHeartbeatTimeout` immediately after restart unless actual disconnect occurs

## Next Diagnostic If Needed
- Add host-side capture cadence telemetry (frame production timestamps before sender) to isolate whether stalls are:
  - Unity render loop cadence
  - capture copy path cadence
  - sender pacing adaptation
- Correlate host cadence telemetry with `cb_gap` timestamps to identify exact upstream choke point.


