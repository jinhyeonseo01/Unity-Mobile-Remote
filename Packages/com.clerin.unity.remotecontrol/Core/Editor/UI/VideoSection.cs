using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>How sharp and smooth the picture should be, and what that means for the connected phone.</summary>
    sealed class VideoSection : VisualElement
    {
        readonly VisualElement m_Custom = new VisualElement { style = { marginLeft = 15 } };
        readonly Label m_Summary = Ui.Note();

        public VideoSection()
        {
            var preset = Ui.Setting("Video", "Smooth: 1080, 120 fps.\nBalanced: 1080, 60 fps.\nSharp: the phone's own resolution, 60 fps.\nUltra: the phone's own resolution, 120 fps.\nChanges apply at once, also while playing.",
                RemoteSettings.Preset, v =>
                {
                    RemoteSettings.Preset = v;
                    Refresh();
                });
            preset.style.marginTop = 12;
            m_Summary.style.marginLeft = 3;
            m_Summary.style.marginBottom = 4;
            AddCustom(RemoteSettings.CustomVideo);
            Add(preset);
            Add(m_Custom);
            Add(m_Summary);
        }

        void AddCustom(VideoSettings video)
        {
            m_Custom.Add(Choice("Resolution", "Length of the short side. Original is the phone's own.", new List<int> { 720, 1080, VideoSettings.Original }, video.ShortSide,
                v => v == VideoSettings.Original ? "Original" : v.ToString(),
                v => RemoteSettings.CustomVideo = RemoteSettings.CustomVideo.With(shortSide: v)));
            m_Custom.Add(Choice("Frame rate", "Never more than the phone's display shows.", new List<int> { 30, 60, 120 }, video.Fps, v => v + " fps",
                v => RemoteSettings.CustomVideo = RemoteSettings.CustomVideo.With(fps: v)));
            var bitrate = new IntegerField("Bitrate (Mbps)")
            {
                value = video.Megabits,
                isDelayed = true,
                tooltip = $"0 chooses from resolution and frame rate. Otherwise {VideoSettings.MinMegabits} to {VideoSettings.MaxMegabits}. It still drops by itself when the cable is slow.",
            };
            bitrate.RegisterValueChangedCallback(e =>
            {
                RemoteSettings.CustomVideo = RemoteSettings.CustomVideo.With(megabits: e.newValue);
                bitrate.SetValueWithoutNotify(RemoteSettings.CustomVideo.Megabits);
                Refresh();
            });
            m_Custom.Add(bitrate);
        }

        PopupField<int> Choice(string label, string tooltip, List<int> choices, int value, Func<int, string> format, Action<int> changed)
        {
            // Not through the constructor: among numbers, it takes the value for an index.
            var field = new PopupField<int>(label)
            {
                choices = choices,
                formatSelectedValueCallback = format,
                formatListItemCallback = format,
                tooltip = tooltip,
            };
            field.SetValueWithoutNotify(value);
            field.RegisterValueChangedCallback(e =>
            {
                changed(e.newValue);
                Refresh();
            });
            return field;
        }

        public void Refresh()
        {
            var device = RemoteHost.Device;
            var video = RemoteSettings.VideoFor(device);
            m_Custom.Show(RemoteSettings.Preset == VideoPreset.Custom);
            if (device == null)
            {
                m_Summary.text = $"{(video.ShortSide == VideoSettings.Original ? "Phone resolution" : video.ShortSide.ToString())}  ·  {video.Fps} fps";
                return;
            }
            var size = video.EncodeSize(device.Width, device.Height);
            m_Summary.text = $"{size.x}×{size.y}  ·  {video.Fps} fps  ·  up to {video.MaxBitrate(size) / 1e6f:0} Mbps";
        }
    }
}
