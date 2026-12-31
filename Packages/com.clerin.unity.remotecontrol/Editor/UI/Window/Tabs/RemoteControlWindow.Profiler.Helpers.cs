using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    internal sealed class RemoteControlWindowLineChart : VisualElement
    {
        private readonly List<Vector2> _normalizedPoints = new List<Vector2>(256);
        private Color _lineColor = Color.cyan;
        private Color _background = new Color(0.10f, 0.12f, 0.14f, 1f);
        private string _emptyLabel = "No data.";

        internal RemoteControlWindowLineChart()
        {
            style.height = 120f;
            style.marginTop = 4f;
            style.marginBottom = 4f;
            style.borderBottomLeftRadius = 6f;
            style.borderBottomRightRadius = 6f;
            style.borderTopLeftRadius = 6f;
            style.borderTopRightRadius = 6f;
            generateVisualContent += OnGenerateVisualContent;
        }

        internal void SetSeries(IReadOnlyList<Vector2> normalizedPoints, Color lineColor, string emptyLabel)
        {
            _normalizedPoints.Clear();
            if (normalizedPoints != null)
            {
                for (var i = 0; i < normalizedPoints.Count; i++)
                {
                    _normalizedPoints.Add(normalizedPoints[i]);
                }
            }

            _lineColor = lineColor;
            _emptyLabel = string.IsNullOrWhiteSpace(emptyLabel) ? "No data." : emptyLabel;
            MarkDirtyRepaint();
        }

        private void OnGenerateVisualContent(MeshGenerationContext context)
        {
            var rect = contentRect;
            var painter = context.painter2D;
            painter.fillColor = _background;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMax));
            painter.LineTo(new Vector2(rect.xMin, rect.yMax));
            painter.LineTo(new Vector2(rect.xMin, rect.yMin));
            painter.Fill();

            painter.strokeColor = new Color(1f, 1f, 1f, 0.08f);
            painter.lineWidth = 1f;
            for (var i = 1; i < 4; i++)
            {
                var y = Mathf.Lerp(rect.yMax, rect.yMin, i / 4f);
                painter.BeginPath();
                painter.MoveTo(new Vector2(rect.xMin, y));
                painter.LineTo(new Vector2(rect.xMax, y));
                painter.Stroke();
            }

            if (_normalizedPoints.Count == 0)
            {
                return;
            }

            painter.strokeColor = _lineColor;
            painter.lineWidth = 2f;
            painter.BeginPath();
            for (var i = 0; i < _normalizedPoints.Count; i++)
            {
                var point = _normalizedPoints[i];
                var position = new Vector2(
                    Mathf.Lerp(rect.xMin + 4f, rect.xMax - 4f, point.x),
                    Mathf.Lerp(rect.yMax - 4f, rect.yMin + 4f, point.y));
                if (i == 0)
                {
                    painter.MoveTo(position);
                }
                else
                {
                    painter.LineTo(position);
                }
            }

            painter.Stroke();
        }
    }

    internal sealed class RemoteControlWindowEventTimeline : VisualElement
    {
        private readonly List<(float x, Color color)> _events = new List<(float x, Color color)>(64);

        internal RemoteControlWindowEventTimeline()
        {
            style.height = 52f;
            style.marginTop = 4f;
            style.marginBottom = 4f;
            generateVisualContent += OnGenerateVisualContent;
        }

        internal void SetEvents(IReadOnlyList<(float x, Color color)> events)
        {
            _events.Clear();
            if (events != null)
            {
                for (var i = 0; i < events.Count; i++)
                {
                    _events.Add(events[i]);
                }
            }

            MarkDirtyRepaint();
        }

        private void OnGenerateVisualContent(MeshGenerationContext context)
        {
            var rect = contentRect;
            var painter = context.painter2D;
            painter.fillColor = new Color(0.10f, 0.11f, 0.13f, 1f);
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMax));
            painter.LineTo(new Vector2(rect.xMin, rect.yMax));
            painter.LineTo(new Vector2(rect.xMin, rect.yMin));
            painter.Fill();

            for (var i = 0; i < _events.Count; i++)
            {
                var evt = _events[i];
                var x = Mathf.Lerp(rect.xMin + 1f, rect.xMax - 1f, evt.x);
                painter.strokeColor = evt.color;
                painter.lineWidth = 2f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, rect.yMin + 2f));
                painter.LineTo(new Vector2(x, rect.yMax - 2f));
                painter.Stroke();
            }
        }
    }

    public sealed partial class RemoteControlWindow
    {
        private static List<Vector2> BuildNormalizedProfilerSeries(
            IReadOnlyList<ProfilerSample> samples,
            ProfilerMetric metric,
            double windowStartSec,
            double windowEndSec,
            double fixedMax)
        {
            var results = new List<Vector2>(samples?.Count ?? 0);
            if (samples == null || samples.Count == 0 || windowEndSec <= windowStartSec)
            {
                return results;
            }

            var peakValue = 0d;
            for (var i = 0; i < samples.Count; i++)
            {
                var value = ResolveProfilerMetricValue(samples[i], metric);
                if (double.IsNaN(value) || double.IsInfinity(value) || value < 0d)
                {
                    continue;
                }

                peakValue = Math.Max(peakValue, value);
            }

            var maxValue = (!double.IsNaN(fixedMax) && fixedMax > 0d)
                ? fixedMax
                : Math.Max(1d, peakValue * 1.15d);
            var spanSec = Math.Max(0.001d, windowEndSec - windowStartSec);
            for (var i = 0; i < samples.Count; i++)
            {
                var value = ResolveProfilerMetricValue(samples[i], metric);
                if (double.IsNaN(value) || double.IsInfinity(value) || value < 0d)
                {
                    continue;
                }

                var x = Mathf.Clamp01((float)((samples[i].timeSec - windowStartSec) / spanSec));
                var y = Mathf.Clamp01((float)(value / maxValue));
                results.Add(new Vector2(x, y));
            }

            return results;
        }

        private static List<Vector2> BuildNormalizedJitterSeries(
            IReadOnlyList<DecodeJitterSample> samples,
            double windowStartSec,
            double windowEndSec)
        {
            var results = new List<Vector2>(samples?.Count ?? 0);
            if (samples == null || samples.Count == 0 || windowEndSec <= windowStartSec)
            {
                return results;
            }

            var peak = 1d;
            for (var i = 0; i < samples.Count; i++)
            {
                if (samples[i].timeSec < windowStartSec || samples[i].timeSec > windowEndSec)
                {
                    continue;
                }

                if (!double.IsNaN(samples[i].deltaMs) && samples[i].deltaMs > peak)
                {
                    peak = samples[i].deltaMs;
                }
            }

            var spanSec = Math.Max(0.001d, windowEndSec - windowStartSec);
            for (var i = 0; i < samples.Count; i++)
            {
                var sample = samples[i];
                if (sample.timeSec < windowStartSec || sample.timeSec > windowEndSec ||
                    double.IsNaN(sample.deltaMs) || double.IsInfinity(sample.deltaMs) || sample.deltaMs < 0d)
                {
                    continue;
                }

                var x = Mathf.Clamp01((float)((sample.timeSec - windowStartSec) / spanSec));
                var y = Mathf.Clamp01((float)(sample.deltaMs / peak));
                results.Add(new Vector2(x, y));
            }

            return results;
        }

        private static List<(float x, Color color)> BuildTimelineSeries(
            IReadOnlyList<ProfilerEvent> events,
            double windowStartSec,
            double windowEndSec)
        {
            var results = new List<(float x, Color color)>(events?.Count ?? 0);
            if (events == null || events.Count == 0 || windowEndSec <= windowStartSec)
            {
                return results;
            }

            var spanSec = Math.Max(0.001d, windowEndSec - windowStartSec);
            for (var i = 0; i < events.Count; i++)
            {
                var evt = events[i];
                if (evt.timeSec < windowStartSec || evt.timeSec > windowEndSec)
                {
                    continue;
                }

                var x = Mathf.Clamp01((float)((evt.timeSec - windowStartSec) / spanSec));
                results.Add((x, RemoteControlWindowChrome.ResolveToneBorderColor(evt.tone)));
            }

            return results;
        }

        private static double ResolveProfilerMetricValue(ProfilerSample sample, ProfilerMetric metric)
        {
            return metric switch
            {
                ProfilerMetric.LatencyMs => sample.latencyMs,
                ProfilerMetric.FrameAgeMs => sample.frameAgeMs,
                ProfilerMetric.BitrateMbps => sample.bitrateKbps / 1000d,
                ProfilerMetric.Fps => sample.fps,
                _ => double.NaN,
            };
        }
    }
}
