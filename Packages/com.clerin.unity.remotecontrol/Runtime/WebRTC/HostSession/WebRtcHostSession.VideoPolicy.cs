using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Unity.WebRTC;

namespace Clerin.UnityRemoteControl
{
    public sealed partial class WebRtcHostSession
    {
        private const string H264CodecMimeType = "video/H264";
        private const string Vp8CodecMimeType = "video/VP8";
        private const string Vp9CodecMimeType = "video/VP9";
        private const string Av1CodecMimeType = "video/AV1";

        private void ApplyVideoCodecPreferenceIfConfigured()
        {
            var preferredMimeType = ResolvePreferredVideoCodecMimeType();
            if (string.IsNullOrWhiteSpace(preferredMimeType))
            {
                EmitVideoCodecStatusIfChanged("video_codec_default");
                return;
            }

            ApplyVideoCodecPreference(preferredMimeType);
        }

        private void ApplyVideoSenderRuntimeTuning()
        {
            if (_videoSender == null)
            {
                return;
            }

            try
            {
                // Keep capture cadence aligned with Unity frame loop to minimize encoder queue jitter.
                _videoSender.SyncApplicationFramerate = true;
            }
            catch (Exception ex)
            {
                UpdateStatus($"video_sender_runtime_tuning_error:{ex.Message}");
            }
        }

        private static Vector2Int ResolveResolution(RemoteHostSettings settings, int remoteScreenWidth, int remoteScreenHeight)
        {
            if (settings == null)
            {
                return new Vector2Int(1920, 1080);
            }

            return settings.resolutionMode switch
            {
                VideoResolutionMode.Fixed720p => new Vector2Int(1280, 720),
                VideoResolutionMode.Fixed540p => new Vector2Int(960, 540),
                VideoResolutionMode.AutoMobileAspect => ResolveAutoResolution(remoteScreenWidth, remoteScreenHeight, settings.autoQuality),
                _ => new Vector2Int(1920, 1080),
            };
        }

        private static Vector2Int ResolveAutoResolution(int remoteScreenWidth, int remoteScreenHeight, VideoAutoQuality quality)
        {
            var baseWidth = remoteScreenWidth > 0 ? remoteScreenWidth : 1920;
            var baseHeight = remoteScreenHeight > 0 ? remoteScreenHeight : 1080;
            var scale = ResolveAutoScale(quality);

            var width = Mathf.RoundToInt(baseWidth * scale);
            var height = Mathf.RoundToInt(baseHeight * scale);
            return NormalizeResolution(new Vector2Int(width, height));
        }

        private static float ResolveAutoScale(VideoAutoQuality quality)
        {
            return quality switch
            {
                VideoAutoQuality.Half => 0.5f,
                VideoAutoQuality.Quarter => 0.25f,
                _ => 1f,
            };
        }

        private static Vector2Int NormalizeResolution(Vector2Int value)
        {
            var width = Mathf.Max(2, value.x);
            var height = Mathf.Max(2, value.y);
            if ((width & 1) == 1)
            {
                width = Mathf.Max(2, width - 1);
            }

            if ((height & 1) == 1)
            {
                height = Mathf.Max(2, height - 1);
            }

            return new Vector2Int(width, height);
        }

        private RTCConfiguration BuildRtcConfiguration()
        {
            var config = new RTCConfiguration();
            if (_settings == null || !_settings.useCustomIceServers)
            {
                return config;
            }

            // Keep ICE server list explicit to make LAN-first vs TURN-enabled behavior obvious.
            var servers = new List<RTCIceServer>();
            if (!string.IsNullOrWhiteSpace(_settings.stunUrl))
            {
                servers.Add(new RTCIceServer
                {
                    urls = new[] { _settings.stunUrl },
                });
            }

            if (!string.IsNullOrWhiteSpace(_settings.turnUrl))
            {
                servers.Add(new RTCIceServer
                {
                    urls = new[] { _settings.turnUrl },
                    username = _settings.turnUsername,
                    credential = _settings.turnCredential,
                });
            }

            if (servers.Count > 0)
            {
                config.iceServers = servers.ToArray();
            }
            return config;
        }

        /// <summary>
        /// Applies bitrate/fps envelope for LAN-first low-latency defaults.
        /// </summary>
        private void ApplyVideoSenderProfile(Vector2Int resolution, uint targetFps)
        {
            if (_videoSender == null)
            {
                return;
            }

            try
            {
                var parameters = _videoSender.GetParameters();
                if (parameters?.encodings == null || parameters.encodings.Length == 0)
                {
                    return;
                }

                var (maxFps, minBitrate, maxBitrate) = WebRtcVideoSenderProfileResolver.Resolve(_settings, resolution, targetFps);
                var primaryEncoding = parameters.encodings[0];
                primaryEncoding.active = true;
                primaryEncoding.maxFramerate = maxFps;
                primaryEncoding.minBitrate = minBitrate;
                primaryEncoding.maxBitrate = maxBitrate;

                var error = _videoSender.SetParameters(parameters);
                if (error.errorType != RTCErrorType.None)
                {
                    UpdateStatus($"video_params_error:{error.errorType}");
                    return;
                }

                EmitVideoParamsIfChanged(maxFps, minBitrate, maxBitrate);
            }
            catch (Exception ex)
            {
                UpdateStatus($"video_params_exception:{ex.Message}");
            }
        }

        /// <summary>
        /// Applies one preferred codec from editor settings so mobile answer follows host codec policy.
        /// </summary>
        private void ApplyVideoCodecPreference(string preferredMimeType)
        {
            if (_peer == null || _videoSender == null)
            {
                return;
            }

            try
            {
                var supported = RTCRtpSender.GetCapabilities(TrackKind.Video).codecs;
                if (supported == null || supported.Length == 0)
                {
                    return;
                }

                var (effectiveMimeType, preferred) = ResolvePreferredCodecCapabilitiesWithFallback(supported, preferredMimeType);
                if (preferred.Length == 0)
                {
                    EmitVideoCodecStatusIfChanged("video_codec_default", $"unsupported={preferredMimeType}");
                    return;
                }

                if (!string.Equals(effectiveMimeType, preferredMimeType, StringComparison.OrdinalIgnoreCase))
                {
                    EmitVideoCodecStatusIfChanged("video_codec_fallback", $"{preferredMimeType}->{effectiveMimeType}");
                }

                foreach (var transceiver in _peer.GetTransceivers())
                {
                    if (transceiver == null || transceiver.Sender != _videoSender)
                    {
                        continue;
                    }

                    var error = transceiver.SetCodecPreferences(preferred);
                    if (error != RTCErrorType.None)
                    {
                        UpdateStatus($"video_codec_error:{error}");
                        return;
                    }

                    var selectedFmtp = preferred[0].sdpFmtpLine;
                    if (!string.IsNullOrWhiteSpace(selectedFmtp))
                    {
                        EmitVideoCodecStatusIfChanged("video_codec_preferred", $"{effectiveMimeType};fmtp={selectedFmtp}");
                    }
                    else
                    {
                        EmitVideoCodecStatusIfChanged("video_codec_preferred", effectiveMimeType);
                    }
                    return;
                }

                UpdateStatus("video_codec_skipped:no_transceiver");
            }
            catch (Exception ex)
            {
                UpdateStatus($"video_codec_exception:{ex.Message}");
            }
        }

        private string ResolvePreferredVideoCodecMimeType()
        {
            if (_settings == null)
            {
                return H264CodecMimeType;
            }

            return _settings.preferredVideoCodec switch
            {
                VideoCodecPreference.VP8 => Vp8CodecMimeType,
                VideoCodecPreference.VP9 => Vp9CodecMimeType,
                VideoCodecPreference.AV1 => Av1CodecMimeType,
                _ => H264CodecMimeType,
            };
        }

        private static RTCRtpCodecCapability[] BuildPreferredCodecCapabilities(
            IReadOnlyList<RTCRtpCodecCapability> supported,
            string preferredMimeType)
        {
            if (supported == null || supported.Count == 0 || string.IsNullOrWhiteSpace(preferredMimeType))
            {
                return Array.Empty<RTCRtpCodecCapability>();
            }

            var preferred = supported
                .Where(codec => !string.IsNullOrWhiteSpace(codec.mimeType) &&
                                string.Equals(codec.mimeType, preferredMimeType, StringComparison.OrdinalIgnoreCase));

            if (string.Equals(preferredMimeType, H264CodecMimeType, StringComparison.OrdinalIgnoreCase))
            {
                preferred = preferred
                    .OrderBy(ResolveH264CodecPreferenceRank)
                    .ThenByDescending(IsPacketizationModeOne);
            }

            return preferred.ToArray();
        }

        private static (string effectiveMimeType, RTCRtpCodecCapability[] preferred) ResolvePreferredCodecCapabilitiesWithFallback(
            IReadOnlyList<RTCRtpCodecCapability> supported,
            string preferredMimeType)
        {
            var preferred = BuildPreferredCodecCapabilities(supported, preferredMimeType);
            if (preferred.Length > 0 || string.Equals(preferredMimeType, H264CodecMimeType, StringComparison.OrdinalIgnoreCase))
            {
                return (preferredMimeType, preferred);
            }

            var fallback = BuildPreferredCodecCapabilities(supported, H264CodecMimeType);
            return fallback.Length > 0
                ? (H264CodecMimeType, fallback)
                : (preferredMimeType, Array.Empty<RTCRtpCodecCapability>());
        }

        private static int ResolveH264CodecPreferenceRank(RTCRtpCodecCapability codec)
        {
            var fmtp = codec.sdpFmtpLine;
            if (string.IsNullOrWhiteSpace(fmtp))
            {
                return 3;
            }

            var profileLevelId = ExtractH264ProfileLevelId(fmtp);
            if (string.IsNullOrWhiteSpace(profileLevelId) || profileLevelId.Length < 2)
            {
                return 3;
            }

            var profileHex = profileLevelId.Substring(0, 2);
            return profileHex.ToLowerInvariant() switch
            {
                "42" => 0, // Baseline / Constrained Baseline
                "4d" => 1, // Main
                "64" => 2, // High
                _ => 3,
            };
        }

        private static bool IsPacketizationModeOne(RTCRtpCodecCapability codec)
        {
            var fmtp = codec.sdpFmtpLine;
            if (string.IsNullOrWhiteSpace(fmtp))
            {
                return false;
            }

            return fmtp.IndexOf("packetization-mode=1", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ExtractH264ProfileLevelId(string fmtp)
        {
            if (string.IsNullOrWhiteSpace(fmtp))
            {
                return string.Empty;
            }

            var segments = fmtp.Split(';');
            for (var i = 0; i < segments.Length; i++)
            {
                var segment = segments[i];
                if (string.IsNullOrWhiteSpace(segment))
                {
                    continue;
                }

                var pair = segment.Split(new[] { '=' }, 2);
                if (pair.Length != 2)
                {
                    continue;
                }

                if (!string.Equals(pair[0].Trim(), "profile-level-id", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return pair[1].Trim();
            }

            return string.Empty;
        }
    }
}
