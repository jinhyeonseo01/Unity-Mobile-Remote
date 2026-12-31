using System;
using System.Collections.Generic;
using UnityEditor;
using Clerin.UnityRemoteControl;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindowController
    {
        public IReadOnlyList<string> BuildProfilerHints(RemoteHostService host)
        {
            _profilerHintBuffer.Clear();
            if (host == null)
            {
                return _profilerHintBuffer;
            }

            var telemetry = host.CurrentSteadyStateTelemetry;
            var currentFps = telemetry.SenderFps;
            var currentKbps = telemetry.SenderBitrateKbps;
            var decodeJitter = telemetry.DecodeJitter;

            if (telemetry.ConfiguredVideoFps > 0 &&
                !double.IsNaN(currentFps) &&
                currentFps > 0d &&
                currentFps < telemetry.ConfiguredVideoFps * 0.8d)
            {
                _profilerHintBuffer.Add($"Encoder/capture throughput below target: {currentFps:F1} < {telemetry.ConfiguredVideoFps} fps.");
            }

            if (!double.IsNaN(telemetry.ConfiguredMaxBitrateKbps) &&
                !double.IsNaN(currentKbps) &&
                currentKbps >= telemetry.ConfiguredMaxBitrateKbps * 0.92d)
            {
                _profilerHintBuffer.Add($"Bitrate is near configured clamp: {(currentKbps / 1000d):F1} / {(telemetry.ConfiguredMaxBitrateKbps / 1000d):F1} Mbps.");
            }

            if (decodeJitter.SpikeCount > 0)
            {
                _profilerHintBuffer.Add($"Decode jitter spike events detected: {decodeJitter.SpikeCount} (latest {decodeJitter.LastDeltaMs:F0} ms).");

                if (double.IsNaN(decodeJitter.LastThresholdMs))
                {
                    _profilerHintBuffer.Add("Companion jitter telemetry schema is legacy (threshold/gc fields missing). Rebuild and reinstall latest companion APK.");
                }
            }

            if (_videoParamErrorCount > 0 || _captureFallbackCount > 0 || _webrtcTimeoutCount > 0 || _peerDisconnectCount > 0)
            {
                _profilerHintBuffer.Add(
                    $"Bottleneck events: params_error={_videoParamErrorCount}, capture_fallback={_captureFallbackCount}, " +
                    $"timeouts={_webrtcTimeoutCount}, peer_disconnects={_peerDisconnectCount}.");
            }

            if (decodeJitter.MobileGcStepOnJitterCount > 0)
            {
                _profilerHintBuffer.Add($"Mobile GC count stepped during jitter spikes: {decodeJitter.MobileGcStepOnJitterCount} time(s).");
            }

            if (_hostGcEventCount > 0)
            {
                _profilerHintBuffer.Add($"Host GC events captured in window/history: {_hostGcEventCount}.");
            }

            if (_videoPliDeltaTotal > 0 || _videoFirDeltaTotal > 0)
            {
                _profilerHintBuffer.Add($"Decoder feedback requests observed (PLI={_videoPliDeltaTotal}, FIR={_videoFirDeltaTotal}).");
            }

            return _profilerHintBuffer;
        }

        private void TrackProfilerEventFromLog(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (message.StartsWith("WebRTC:", StringComparison.OrdinalIgnoreCase))
            {
                ParseWebRtcStatusForProfiler(message.Substring("WebRTC:".Length).Trim());
                return;
            }

            if (!message.StartsWith("CompanionTelemetry:", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var payload = message.Substring("CompanionTelemetry:".Length).Trim();
            var payloadSepIndex = payload.IndexOf(':');
            if (payloadSepIndex >= 0 && payloadSepIndex + 1 < payload.Length)
            {
                payload = payload.Substring(payloadSepIndex + 1).Trim();
            }

            ParseWebRtcStatusForProfiler(payload);
        }

        private void ParseWebRtcStatusForProfiler(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return;
            }

            if (status.StartsWith("video_params:", StringComparison.OrdinalIgnoreCase))
            {
                AddProfilerEvent("Encoder params updated.", RemoteControlWindow.UiStatusTone.Running);
                return;
            }

            if (status.StartsWith("graphics_sync_timeout:", StringComparison.OrdinalIgnoreCase))
            {
                AddProfilerEvent(status, RemoteControlWindow.UiStatusTone.Neutral);
                return;
            }

            if (status.StartsWith("video_decode_jitter_spike:", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (status.StartsWith("video_capture_fallback:", StringComparison.OrdinalIgnoreCase))
            {
                _captureFallbackCount++;
                AddProfilerEvent($"Capture fallback: {status}", RemoteControlWindow.UiStatusTone.Failure);
                return;
            }

            if (status.StartsWith("video_params_error:", StringComparison.OrdinalIgnoreCase))
            {
                _videoParamErrorCount++;
                AddProfilerEvent($"Encoder parameter error: {status}", RemoteControlWindow.UiStatusTone.Failure);
                return;
            }

            if (status.StartsWith("peer_state:", StringComparison.OrdinalIgnoreCase))
            {
                var peerState = status.Substring("peer_state:".Length).Trim();
                if (peerState.Equals("Disconnected", StringComparison.OrdinalIgnoreCase) ||
                    peerState.Equals("Failed", StringComparison.OrdinalIgnoreCase) ||
                    peerState.Equals("Closed", StringComparison.OrdinalIgnoreCase))
                {
                    _peerDisconnectCount++;
                    AddProfilerEvent($"Peer state: {peerState}", RemoteControlWindow.UiStatusTone.Failure);
                }
                else if (peerState.Equals("Connected", StringComparison.OrdinalIgnoreCase))
                {
                    AddProfilerEvent("Peer connected", RemoteControlWindow.UiStatusTone.Success);
                }
                else
                {
                    AddProfilerEvent($"Peer state: {peerState}", RemoteControlWindow.UiStatusTone.Running);
                }
                return;
            }

            if (status.StartsWith("video_keyframe_stats:", StringComparison.OrdinalIgnoreCase))
            {
                _videoKeyframeStatsEventCount++;
                if (RemoteControlStatusParsing.TryParseNamedDeltaInt(status, "pli", out var pliDelta))
                {
                    _videoPliDeltaTotal += Math.Max(0, pliDelta);
                }

                if (RemoteControlStatusParsing.TryParseNamedDeltaInt(status, "fir", out var firDelta))
                {
                    _videoFirDeltaTotal += Math.Max(0, firDelta);
                }

                AddProfilerEvent(status, RemoteControlWindow.UiStatusTone.Neutral);
                return;
            }

            if (status.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 &&
                !status.StartsWith("graphics_sync_timeout:", StringComparison.OrdinalIgnoreCase))
            {
                _webrtcTimeoutCount++;
                AddProfilerEvent(status, RemoteControlWindow.UiStatusTone.Failure);
            }
        }

        private void AddProfilerEvent(string label, RemoteControlWindow.UiStatusTone tone)
        {
            _profilerEvents.Add(new RemoteControlWindow.ProfilerEvent
            {
                timeSec = EditorApplication.timeSinceStartup,
                label = string.IsNullOrWhiteSpace(label) ? "-" : label.Trim(),
                tone = tone,
            });
        }
    }
}
