using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private SliderInt _profilerWindowSlider;
        private Toggle _profilerAutoScaleToggle;
        private Label _profilerDisplayAgeValue;
        private Label _profilerLatencyValue;
        private Label _profilerEncoderRxValue;
        private Label _profilerTargetValue;
        private Label _profilerBitrateValue;
        private Label _profilerGraphicsSyncValue;
        private Label _profilerDecodeJitterValue;
        private Label _profilerLastSpikeValue;
        private Label _profilerJitterThresholdValue;
        private ScrollView _profilerHintsList;
        private Label _frameAgeChartSummaryLabel;
        private Label _latencyChartSummaryLabel;
        private Label _bitrateChartSummaryLabel;
        private Label _fpsChartSummaryLabel;
        private Label _jitterChartSummaryLabel;
        private Label _timelineSummaryLabel;
        private Label _timelineRecentEventsLabel;
        private RemoteControlWindowLineChart _frameAgeChart;
        private RemoteControlWindowLineChart _latencyChart;
        private RemoteControlWindowLineChart _bitrateChart;
        private RemoteControlWindowLineChart _fpsChart;
        private RemoteControlWindowLineChart _jitterChart;
        private RemoteControlWindowEventTimeline _eventTimeline;

        private void BuildProfilerTab(VisualElement parent)
        {
            var controlsSection = RemoteControlWindowChrome.CreateSectionCard(
                "Realtime Visual Profiler",
                "Encode/decode jitter and bottleneck hints from live stream telemetry.",
                out _,
                out _);
            _profilerWindowSlider = new SliderInt("Window (sec)", 10, 180)
            {
                value = Mathf.Clamp(_controller.ProfilerWindowSeconds, 10, 180),
            };
            _profilerWindowSlider.RegisterValueChangedCallback(evt =>
            {
                _controller.ProfilerWindowSeconds = evt.newValue;
                RefreshUi();
            });
            _profilerAutoScaleToggle = new Toggle("Auto Scale Graphs")
            {
                value = _controller.ProfilerAutoScale,
            };
            _profilerAutoScaleToggle.RegisterValueChangedCallback(evt =>
            {
                _controller.ProfilerAutoScale = evt.newValue;
                RefreshUi();
            });
            controlsSection.Add(_profilerWindowSlider);
            controlsSection.Add(_profilerAutoScaleToggle);
            controlsSection.Add(RemoteControlWindowChrome.CreateActionButton("Clear Profiler History", UiStatusTone.Failure, () =>
            {
                _controller.ClearProfilerData();
                RefreshUi();
            }));
            parent.Add(controlsSection);

            var summarySection = RemoteControlWindowChrome.CreateSectionCard(
                "Summary",
                "Keep the highest-signal stream health metrics visible without forcing users through raw event logs first.",
                out _,
                out _);
            var firstRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            firstRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Display Age (1s avg)", "-", out _profilerDisplayAgeValue));
            firstRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Control Latency (1s avg)", "-", out _profilerLatencyValue));
            firstRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Encoder RX", "-", out _profilerEncoderRxValue));
            firstRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Configured Target", "-", out _profilerTargetValue));
            firstRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Configured Bitrate", "-", out _profilerBitrateValue));
            summarySection.Add(firstRow);
            var secondRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            secondRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Graphics Sync", "-", out _profilerGraphicsSyncValue));
            secondRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Decode Jitter", "-", out _profilerDecodeJitterValue));
            secondRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Last Decode Spike", "-", out _profilerLastSpikeValue));
            secondRow.Add(RemoteControlWindowChrome.CreateSummaryCard("Jitter Threshold", "-", out _profilerJitterThresholdValue));
            summarySection.Add(secondRow);
            parent.Add(summarySection);

            var hintsSection = RemoteControlWindowChrome.CreateSectionCard(
                "Bottleneck Hints",
                "Derived from live telemetry and WebRTC status events.",
                out _,
                out _);
            _profilerHintsList = new ScrollView();
            hintsSection.Add(_profilerHintsList);
            parent.Add(hintsSection);

            parent.Add(CreateProfilerGraphSection("Mobile Display Frame Age", out _frameAgeChartSummaryLabel, out _frameAgeChart));
            parent.Add(CreateProfilerGraphSection("Host -> Mobile Control Latency", out _latencyChartSummaryLabel, out _latencyChart));
            parent.Add(CreateProfilerGraphSection("Encoder Bitrate", out _bitrateChartSummaryLabel, out _bitrateChart));
            parent.Add(CreateProfilerGraphSection("Encoder FPS", out _fpsChartSummaryLabel, out _fpsChart));
            parent.Add(CreateProfilerGraphSection("Companion Decode Jitter", out _jitterChartSummaryLabel, out _jitterChart));

            var timelineSection = RemoteControlWindowChrome.CreateSectionCard(
                "Event Timeline",
                "Recent transport and decode events in the current profiler window.",
                out _,
                out _);
            _timelineSummaryLabel = new Label
            {
                style =
                {
                    color = RemoteControlWindowChrome.TextSecondary,
                    marginBottom = 4f,
                },
            };
            timelineSection.Add(_timelineSummaryLabel);
            _eventTimeline = new RemoteControlWindowEventTimeline();
            timelineSection.Add(_eventTimeline);
            _timelineRecentEventsLabel = new Label
            {
                style =
                {
                    whiteSpace = WhiteSpace.Normal,
                    color = RemoteControlWindowChrome.TextPrimary,
                    marginTop = 6f,
                },
            };
            timelineSection.Add(_timelineRecentEventsLabel);
            parent.Add(timelineSection);
        }

        private void RefreshProfilerTab(RemoteControlWindowViewState viewState)
        {
            if (_frameAgeChart == null || _latencyChart == null)
            {
                return;
            }

            var host = RemoteHostEditorBootstrap.Host;
            var now = UnityEditor.EditorApplication.timeSinceStartup;
            var windowSeconds = Mathf.Clamp(_controller.ProfilerWindowSeconds, 10, 180);
            var windowStartSec = now - windowSeconds;
            _controller.BuildProfilerWindowSamples(windowStartSec);

            _profilerWindowSlider.SetValueWithoutNotify(windowSeconds);
            _profilerAutoScaleToggle.SetValueWithoutNotify(_controller.ProfilerAutoScale);

            var telemetry = host.CurrentSteadyStateTelemetry;
            var decodeJitter = telemetry.DecodeJitter;
            var latencyMs = telemetry.ControlLatencyMs;
            var frameAgeMs = telemetry.DisplayFrameAgeMs;
            _profilerDisplayAgeValue.text = double.IsNaN(frameAgeMs) ? "-" : $"{frameAgeMs:F1} ms";
            _profilerLatencyValue.text = double.IsNaN(latencyMs) ? "-" : $"{latencyMs:F1} ms";
            _profilerEncoderRxValue.text = FormatMobileRxMetric(telemetry.SenderBitrateKbps, telemetry.SenderFps);
            _profilerTargetValue.text = telemetry.ConfiguredVideoFps > 0 ? $"{telemetry.ConfiguredVideoFps} fps" : "-";
            _profilerBitrateValue.text = double.IsNaN(telemetry.ConfiguredMinBitrateKbps) || double.IsNaN(telemetry.ConfiguredMaxBitrateKbps)
                ? "-"
                : $"{telemetry.ConfiguredMinBitrateKbps / 1000d:F1}-{telemetry.ConfiguredMaxBitrateKbps / 1000d:F1} Mbps";
            _profilerGraphicsSyncValue.text = telemetry.GraphicsSyncTimeoutMs > 0 ? $"{telemetry.GraphicsSyncTimeoutMs} ms" : "-";
            _profilerDecodeJitterValue.text = decodeJitter.SpikeCount <= 0 ? "No spikes" : $"{decodeJitter.SpikeCount} spike(s)";
            _profilerLastSpikeValue.text = double.IsNaN(decodeJitter.LastDeltaMs)
                ? "-"
                : $"{decodeJitter.LastDeltaMs:F0} ms (avg {decodeJitter.LastAvgMs:F0})";
            _profilerJitterThresholdValue.text = double.IsNaN(decodeJitter.LastThresholdMs)
                ? "-"
                : $"{decodeJitter.LastThresholdMs:F0} ms";

            _profilerHintsList.Clear();
            var hints = _controller.BuildProfilerHints(host);
            if (hints.Count == 0)
            {
                _profilerHintsList.Add(RemoteControlWindowChrome.CreateHelpBox("No obvious bottleneck signal in the current window.", HelpBoxMessageType.Info));
            }
            else
            {
                for (var i = 0; i < hints.Count; i++)
                {
                    _profilerHintsList.Add(RemoteControlWindowChrome.CreateHelpBox(hints[i], HelpBoxMessageType.Warning));
                }
            }

            var latencyMax = _controller.ProfilerAutoScale ? double.NaN : 200d;
            var bitrateMax = _controller.ProfilerAutoScale ? double.NaN : 40d;
            var fpsMax = _controller.ProfilerAutoScale ? double.NaN : 120d;

            _frameAgeChart.SetSeries(
                BuildNormalizedProfilerSeries(_controller.ProfilerWindowCache, ProfilerMetric.FrameAgeMs, windowStartSec, now, latencyMax),
                new Color(0.91f, 0.74f, 0.30f, 1f),
                "No samples in current window.");
            _latencyChart.SetSeries(
                BuildNormalizedProfilerSeries(_controller.ProfilerWindowCache, ProfilerMetric.LatencyMs, windowStartSec, now, latencyMax),
                new Color(0.96f, 0.62f, 0.25f, 1f),
                "No samples in current window.");
            _bitrateChart.SetSeries(
                BuildNormalizedProfilerSeries(_controller.ProfilerWindowCache, ProfilerMetric.BitrateMbps, windowStartSec, now, bitrateMax),
                new Color(0.38f, 0.78f, 0.96f, 1f),
                "No samples in current window.");
            _fpsChart.SetSeries(
                BuildNormalizedProfilerSeries(_controller.ProfilerWindowCache, ProfilerMetric.Fps, windowStartSec, now, fpsMax),
                new Color(0.44f, 0.85f, 0.54f, 1f),
                "No samples in current window.");
            _jitterChart.SetSeries(
                BuildNormalizedJitterSeries(_controller.DecodeJitterSamples, windowStartSec, now),
                new Color(0.94f, 0.46f, 0.36f, 1f),
                "No jitter telemetry in current window.");
            _eventTimeline.SetEvents(BuildTimelineSeries(_controller.ProfilerEvents, windowStartSec, now));

            UpdateProfilerChartSummary(_frameAgeChartSummaryLabel, _controller.ProfilerWindowCache, ProfilerMetric.FrameAgeMs, "ms");
            UpdateProfilerChartSummary(_latencyChartSummaryLabel, _controller.ProfilerWindowCache, ProfilerMetric.LatencyMs, "ms");
            UpdateProfilerChartSummary(_bitrateChartSummaryLabel, _controller.ProfilerWindowCache, ProfilerMetric.BitrateMbps, "Mbps");
            UpdateProfilerChartSummary(_fpsChartSummaryLabel, _controller.ProfilerWindowCache, ProfilerMetric.Fps, "fps");
            _jitterChartSummaryLabel.text = decodeJitter.SpikeCount <= 0
                ? "No recent jitter spikes"
                : $"Spikes {decodeJitter.SpikeCount} | Last {decodeJitter.LastDeltaMs:F0} ms";

            var recentCount = 0;
            for (var i = _controller.ProfilerEvents.Count - 1; i >= 0; i--)
            {
                if (_controller.ProfilerEvents[i].timeSec >= windowStartSec)
                {
                    recentCount++;
                }
            }

            _timelineSummaryLabel.text = $"Events in window: {recentCount}";
            _timelineRecentEventsLabel.text = BuildRecentEventSummary(now, windowStartSec);

            var graphHeight = RemoteControlWindowLayoutPolicy.ResolveProfilerGraphHeight(viewState.LayoutMode);
            _frameAgeChart.style.height = graphHeight;
            _latencyChart.style.height = graphHeight;
            _bitrateChart.style.height = graphHeight;
            _fpsChart.style.height = graphHeight;
            _jitterChart.style.height = graphHeight;
        }

        private static VisualElement CreateProfilerGraphSection(string title, out Label summaryLabel, out RemoteControlWindowLineChart chart)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(title, string.Empty, out _, out _);
            summaryLabel = new Label
            {
                style =
                {
                    color = RemoteControlWindowChrome.TextSecondary,
                    marginBottom = 4f,
                },
            };
            chart = new RemoteControlWindowLineChart();
            section.Add(summaryLabel);
            section.Add(chart);
            return section;
        }

        private static void UpdateProfilerChartSummary(Label target, System.Collections.Generic.IReadOnlyList<ProfilerSample> samples, ProfilerMetric metric, string unitSuffix)
        {
            if (target == null)
            {
                return;
            }

            if (samples == null || samples.Count == 0)
            {
                target.text = "No samples in current window.";
                return;
            }

            var peak = 0d;
            var last = double.NaN;
            for (var i = 0; i < samples.Count; i++)
            {
                var value = ResolveProfilerMetricValue(samples[i], metric);
                if (double.IsNaN(value) || double.IsInfinity(value) || value < 0d)
                {
                    continue;
                }

                peak = Math.Max(peak, value);
                last = value;
            }

            target.text = double.IsNaN(last)
                ? "No samples in current window."
                : $"Current {last:F1} {unitSuffix} | Peak {peak:F1} {unitSuffix}";
        }

        private string BuildRecentEventSummary(double nowSec, double windowStartSec)
        {
            if (_controller.ProfilerEvents.Count == 0)
            {
                return "No recent events.";
            }

            const int maxRecentLabels = 6;
            var parts = new System.Collections.Generic.List<string>(maxRecentLabels);
            var startIndex = Mathf.Max(0, _controller.ProfilerEvents.Count - maxRecentLabels);
            for (var i = startIndex; i < _controller.ProfilerEvents.Count; i++)
            {
                var evt = _controller.ProfilerEvents[i];
                if (evt.timeSec < windowStartSec)
                {
                    continue;
                }

                var ageSec = Math.Max(0d, nowSec - evt.timeSec);
                parts.Add($"[{ageSec:0.0}s ago] {evt.label}");
            }

            return parts.Count == 0 ? "No recent events." : string.Join("\n", parts);
        }
    }
}
