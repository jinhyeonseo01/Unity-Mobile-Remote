using System;

namespace Clerin.UnityRemoteControl
{
    internal enum HostWebRtcStatusSignalKind
    {
        Other,
        OfferRequested,
        AnswerApplied,
        PeerDisconnected,
        DynamicReconfigureTrackReplaced,
        DynamicReconfigureReady,
        DynamicReconfigureFallbackStableStreamReady,
        DynamicReconfigureFallbackRestart,
        FailureOrClosed,
    }

    internal readonly struct HostWebRtcStatusSignal
    {
        public HostWebRtcStatusSignal(
            string rawStatus,
            HostWebRtcStatusSignalKind kind,
            bool isDiagnosticsOnly,
            string reason,
            int resolutionWidth,
            int resolutionHeight)
        {
            RawStatus = rawStatus;
            Kind = kind;
            IsDiagnosticsOnly = isDiagnosticsOnly;
            Reason = reason;
            ResolutionWidth = resolutionWidth;
            ResolutionHeight = resolutionHeight;
        }

        public string RawStatus { get; }

        public HostWebRtcStatusSignalKind Kind { get; }

        public bool IsDiagnosticsOnly { get; }

        public string Reason { get; }

        public int ResolutionWidth { get; }

        public int ResolutionHeight { get; }
    }

    internal static class HostWebRtcStatusClassifier
    {
        public static HostWebRtcStatusSignal Classify(string status)
        {
            var rawStatus = string.IsNullOrWhiteSpace(status) ? string.Empty : status.Trim();
            return new HostWebRtcStatusSignal(
                rawStatus: rawStatus,
                kind: ResolveKind(rawStatus),
                isDiagnosticsOnly: IsDiagnosticsOnly(rawStatus),
                reason: TryParseSemicolonValue(rawStatus, "reason", out var reason) ? reason : null,
                resolutionWidth: TryParseResolution(rawStatus, out var width, out _) ? width : 0,
                resolutionHeight: TryParseResolution(rawStatus, out _, out var height) ? height : 0);
        }

        private static HostWebRtcStatusSignalKind ResolveKind(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return HostWebRtcStatusSignalKind.Other;
            }

            if (status.StartsWith("offer_requested", StringComparison.OrdinalIgnoreCase))
            {
                return HostWebRtcStatusSignalKind.OfferRequested;
            }

            if (status.StartsWith("answer_applied", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("remote_answer_applied", StringComparison.OrdinalIgnoreCase))
            {
                return HostWebRtcStatusSignalKind.AnswerApplied;
            }

            if (status.StartsWith("peer_state:Disconnected", StringComparison.OrdinalIgnoreCase))
            {
                return HostWebRtcStatusSignalKind.PeerDisconnected;
            }

            if (status.StartsWith("orientation_dynamic_reconfigure_track_replaced:", StringComparison.OrdinalIgnoreCase))
            {
                return HostWebRtcStatusSignalKind.DynamicReconfigureTrackReplaced;
            }

            if (status.StartsWith("orientation_dynamic_reconfigure_ready:", StringComparison.OrdinalIgnoreCase))
            {
                return HostWebRtcStatusSignalKind.DynamicReconfigureReady;
            }

            if (status.StartsWith("orientation_dynamic_reconfigure_fallback_stable_stream_ready:", StringComparison.OrdinalIgnoreCase))
            {
                return HostWebRtcStatusSignalKind.DynamicReconfigureFallbackStableStreamReady;
            }

            if (status.StartsWith("orientation_dynamic_reconfigure_fallback_restart:", StringComparison.OrdinalIgnoreCase))
            {
                return HostWebRtcStatusSignalKind.DynamicReconfigureFallbackRestart;
            }

            if (status.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("closed", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return HostWebRtcStatusSignalKind.FailureOrClosed;
            }

            return HostWebRtcStatusSignalKind.Other;
        }

        private static bool IsDiagnosticsOnly(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return false;
            }

            if (status.StartsWith("video_keyframe_stats:", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("video_params:", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("video_track:", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("video_track_copy_mode:", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("graphics_sync_timeout:", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("video_codec_default", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("video_codec_preferred:", StringComparison.OrdinalIgnoreCase) ||
                status.StartsWith("video_codec_fallback:", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!status.StartsWith("video_capture_final_frame:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return status.IndexOf("error", StringComparison.OrdinalIgnoreCase) < 0 &&
                   status.IndexOf("failed", StringComparison.OrdinalIgnoreCase) < 0 &&
                   status.IndexOf("exception", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool TryParseResolution(string status, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (!TryParseSemicolonValue(status, "resolution", out var resolution))
            {
                return false;
            }

            var separatorIndex = resolution.IndexOf('x');
            if (separatorIndex <= 0 || separatorIndex >= resolution.Length - 1)
            {
                return false;
            }

            return int.TryParse(resolution.Substring(0, separatorIndex), out width) &&
                   int.TryParse(resolution.Substring(separatorIndex + 1), out height);
        }

        private static bool TryParseSemicolonValue(string status, string key, out string value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(status) || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            var token = $"{key}=";
            var keyIndex = status.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (keyIndex < 0)
            {
                return false;
            }

            var valueStart = keyIndex + token.Length;
            var valueEnd = status.IndexOf(';', valueStart);
            value = valueEnd >= 0
                ? status.Substring(valueStart, valueEnd - valueStart)
                : status.Substring(valueStart);
            return !string.IsNullOrWhiteSpace(value);
        }
    }
}
