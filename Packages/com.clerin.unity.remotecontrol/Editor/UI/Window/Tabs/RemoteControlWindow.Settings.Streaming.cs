using System;
using UnityEditor;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private Toggle _settingsEnableSensorsField;
        private EnumField _settingsResolutionModeField;
        private EnumField _settingsAutoResolutionField;
        private VisualElement _settingsAutoResolutionContainer;
        private IntegerField _settingsTargetFrameRateField;
        private EnumField _settingsPreferredCodecField;
        private EnumField _settingsQualityModeField;
        private VisualElement _settingsManualQualityContainer;
        private IntegerField _settingsManualMinBitrateField;
        private IntegerField _settingsManualMaxBitrateField;
        private IntegerField _settingsManualBufferField;
        private VisualElement _settingsAutoQualityContainer;
        private EnumField _settingsAutoQualityProfileField;
        private IntegerField _settingsAutoProfileBufferField;

        private IntegerField _settingsGraphicsSyncTimeoutField;
        private IntegerField _settingsHighResCapField;
        private Toggle _settingsDecodeOnlyField;
        private void BuildStreamingCoreSection(VisualElement parent)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(
                "Streaming",
                "Apply a safe preset first, then adjust only the values that directly change the user-visible stream.",
                out _,
                out _);

            var presetStrip = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                    marginBottom = 8f,
                },
            };
            presetStrip.Add(RemoteControlWindowChrome.CreateActionButton("Low Latency", UiStatusTone.Running, () =>
            {
                ApplyStreamingPreset(VideoAutoProfile.LowLatency);
                RefreshUi();
            }));
            presetStrip.Add(RemoteControlWindowChrome.CreateActionButton("Balanced", UiStatusTone.Success, () =>
            {
                ApplyStreamingPreset(VideoAutoProfile.Balanced);
                RefreshUi();
            }));
            presetStrip.Add(RemoteControlWindowChrome.CreateActionButton("Quality", UiStatusTone.Neutral, () =>
            {
                ApplyStreamingPreset(VideoAutoProfile.Quality);
                RefreshUi();
            }));
            section.Add(presetStrip);

            _settingsEnableSensorsField = CreateRuntimeToggle("Enable Sensors", nameof(RemoteHostSettings.enableSensors));
            _settingsResolutionModeField = CreateRuntimeEnumField<VideoResolutionMode>("Resolution Mode", nameof(RemoteHostSettings.resolutionMode));
            _settingsAutoResolutionField = CreateRuntimeEnumField<VideoAutoQuality>("Auto Resolution Scale", nameof(RemoteHostSettings.autoQuality));
            _settingsAutoResolutionContainer = new VisualElement();
            _settingsAutoResolutionContainer.Add(_settingsAutoResolutionField);
            _settingsTargetFrameRateField = CreateRuntimeIntField("Target Frame Rate", nameof(RemoteHostSettings.targetFrameRate));
            _settingsPreferredCodecField = CreateRuntimeEnumField<VideoCodecPreference>("Preferred Video Codec", nameof(RemoteHostSettings.preferredVideoCodec));
            _settingsQualityModeField = CreateRuntimeEnumField<VideoQualityMode>("Quality Mode", nameof(RemoteHostSettings.qualityMode));

            _settingsManualQualityContainer = new VisualElement();
            _settingsManualMinBitrateField = CreateRuntimeIntField("Manual Min Bitrate (kbps)", nameof(RemoteHostSettings.manualMinBitrateKbps));
            _settingsManualMaxBitrateField = CreateRuntimeIntField("Manual Max Bitrate (kbps)", nameof(RemoteHostSettings.manualMaxBitrateKbps));
            _settingsManualBufferField = CreateRuntimeIntField("Companion Buffer (frames)", nameof(RemoteHostSettings.manualVideoBufferFrames));
            _settingsManualQualityContainer.Add(_settingsManualMinBitrateField);
            _settingsManualQualityContainer.Add(_settingsManualMaxBitrateField);
            _settingsManualQualityContainer.Add(_settingsManualBufferField);

            _settingsAutoQualityContainer = new VisualElement();
            _settingsAutoQualityProfileField = CreateRuntimeEnumField<VideoAutoProfile>("Auto Quality Profile", nameof(RemoteHostSettings.autoQualityProfile));
            _settingsAutoProfileBufferField = new IntegerField("Companion Buffer (frames)")
            {
                isDelayed = true,
            };
            _settingsAutoProfileBufferField.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                EnsureSerializedSettings();
                _serializedSettings.Update();
                var activeProfile = ResolveEnumFieldValue<VideoAutoProfile>(
                    FindProperty(nameof(RemoteHostSettings.autoQualityProfile)));
                var property = ResolveAutoProfileBufferProperty(activeProfile);
                if (property != null)
                {
                    property.intValue = evt.newValue;
                    ApplySerializedSettingsIfChanged();
                    RefreshUi();
                }
            });
            _settingsAutoQualityContainer.Add(_settingsAutoQualityProfileField);
            _settingsAutoQualityContainer.Add(_settingsAutoProfileBufferField);

            section.Add(_settingsEnableSensorsField);
            section.Add(_settingsResolutionModeField);
            section.Add(_settingsAutoResolutionContainer);
            section.Add(_settingsTargetFrameRateField);
            section.Add(_settingsPreferredCodecField);
            section.Add(_settingsQualityModeField);
            section.Add(_settingsManualQualityContainer);
            section.Add(_settingsAutoQualityContainer);
            parent.Add(section);
        }

        private void RefreshStreamingCoreSection()
        {
            if (_settingsEnableSensorsField == null)
            {
                return;
            }

            _suppressSettingsCallbacks = true;
            _serializedSettings.Update();

            _settingsEnableSensorsField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.enableSensors)).boolValue);
            _settingsResolutionModeField.SetValueWithoutNotify(ResolveEnumFieldValue<VideoResolutionMode>(FindProperty(nameof(RemoteHostSettings.resolutionMode))));
            _settingsAutoResolutionField.SetValueWithoutNotify(ResolveEnumFieldValue<VideoAutoQuality>(FindProperty(nameof(RemoteHostSettings.autoQuality))));
            _settingsTargetFrameRateField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.targetFrameRate)).intValue);
            _settingsPreferredCodecField.SetValueWithoutNotify(ResolveEnumFieldValue<VideoCodecPreference>(FindProperty(nameof(RemoteHostSettings.preferredVideoCodec))));
            var qualityMode = ResolveEnumFieldValue<VideoQualityMode>(FindProperty(nameof(RemoteHostSettings.qualityMode)));
            _settingsQualityModeField.SetValueWithoutNotify(qualityMode);
            _settingsManualMinBitrateField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.manualMinBitrateKbps)).intValue);
            _settingsManualMaxBitrateField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.manualMaxBitrateKbps)).intValue);
            _settingsManualBufferField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.manualVideoBufferFrames)).intValue);

            var profile = ResolveEnumFieldValue<VideoAutoProfile>(FindProperty(nameof(RemoteHostSettings.autoQualityProfile)));
            _settingsAutoQualityProfileField.SetValueWithoutNotify(profile);
            var bufferProperty = ResolveAutoProfileBufferProperty(profile);
            _settingsAutoProfileBufferField.label = profile switch
            {
                VideoAutoProfile.LowLatency => "Companion Buffer (LowLatency profile)",
                VideoAutoProfile.Quality => "Companion Buffer (Quality profile)",
                _ => "Companion Buffer (Balanced profile)",
            };
            _settingsAutoProfileBufferField.SetValueWithoutNotify(bufferProperty?.intValue ?? 0);

            var autoResolutionVisible =
                (VideoResolutionMode)FindProperty(nameof(RemoteHostSettings.resolutionMode)).enumValueIndex ==
                VideoResolutionMode.AutoMobileAspect;
            _settingsAutoResolutionContainer.style.display = autoResolutionVisible ? DisplayStyle.Flex : DisplayStyle.None;
            _settingsManualQualityContainer.style.display = qualityMode == VideoQualityMode.Manual ? DisplayStyle.Flex : DisplayStyle.None;
            _settingsAutoQualityContainer.style.display = qualityMode == VideoQualityMode.Auto ? DisplayStyle.Flex : DisplayStyle.None;
            _suppressSettingsCallbacks = false;
        }

        private void BuildAdvancedStreamingSection(VisualElement parent)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(
                "Advanced Streaming",
                "Diagnostics-only stream controls stay here so the default flow remains small and predictable.",
                out _,
                out _);
            _settingsGraphicsSyncTimeoutField = CreateRuntimeIntField("Graphics Sync Timeout Ceiling (ms)", nameof(RemoteHostSettings.graphicsSyncTimeoutMs));
            _settingsHighResCapField = CreateRuntimeIntField("1080p+ Max FPS (0 = Target FPS)", nameof(RemoteHostSettings.highResolutionFpsCap));
            _settingsDecodeOnlyField = CreateRuntimeToggle("Companion Decode-Only Diagnostics", nameof(RemoteHostSettings.companionDecodeOnlyMode));
            section.Add(_settingsGraphicsSyncTimeoutField);
            section.Add(_settingsHighResCapField);
            section.Add(_settingsDecodeOnlyField);
            parent.Add(section);
        }

        private void RefreshAdvancedStreamingSection()
        {
            if (_settingsGraphicsSyncTimeoutField == null)
            {
                return;
            }

            _suppressSettingsCallbacks = true;
            _serializedSettings.Update();
            _settingsGraphicsSyncTimeoutField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.graphicsSyncTimeoutMs)).intValue);
            _settingsHighResCapField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.highResolutionFpsCap)).intValue);
            _settingsDecodeOnlyField.SetValueWithoutNotify(FindProperty(nameof(RemoteHostSettings.companionDecodeOnlyMode)).boolValue);
            _suppressSettingsCallbacks = false;
        }

        private SerializedProperty ResolveAutoProfileBufferProperty(VideoAutoProfile profile)
        {
            return profile switch
            {
                VideoAutoProfile.LowLatency => FindProperty(nameof(RemoteHostSettings.lowLatencyVideoBufferFrames)),
                VideoAutoProfile.Quality => FindProperty(nameof(RemoteHostSettings.qualityVideoBufferFrames)),
                _ => FindProperty(nameof(RemoteHostSettings.balancedVideoBufferFrames)),
            };
        }

        private void ApplyStreamingPreset(VideoAutoProfile profile)
        {
            var settings = RemoteHostEditorBootstrap.Settings;
            if (settings == null)
            {
                return;
            }

            var qualityMode = FindProperty(nameof(RemoteHostSettings.qualityMode));
            var autoQualityProfile = FindProperty(nameof(RemoteHostSettings.autoQualityProfile));
            var resolutionMode = FindProperty(nameof(RemoteHostSettings.resolutionMode));
            var autoQuality = FindProperty(nameof(RemoteHostSettings.autoQuality));
            var targetFrameRate = FindProperty(nameof(RemoteHostSettings.targetFrameRate));
            var preferredVideoCodec = FindProperty(nameof(RemoteHostSettings.preferredVideoCodec));
            var graphicsSyncTimeout = FindProperty(nameof(RemoteHostSettings.graphicsSyncTimeoutMs));
            var highResCap = FindProperty(nameof(RemoteHostSettings.highResolutionFpsCap));
            var decodeOnly = FindProperty(nameof(RemoteHostSettings.companionDecodeOnlyMode));

            qualityMode.enumValueIndex = (int)VideoQualityMode.Auto;
            autoQualityProfile.enumValueIndex = (int)profile;
            resolutionMode.enumValueIndex = (int)VideoResolutionMode.AutoMobileAspect;
            preferredVideoCodec.enumValueIndex = (int)VideoCodecPreference.H264;
            decodeOnly.boolValue = false;

            switch (profile)
            {
                case VideoAutoProfile.LowLatency:
                    autoQuality.enumValueIndex = (int)VideoAutoQuality.Half;
                    targetFrameRate.intValue = 60;
                    graphicsSyncTimeout.intValue = 8;
                    highResCap.intValue = 90;
                    FindProperty(nameof(RemoteHostSettings.lowLatencyVideoBufferFrames)).intValue = 0;
                    break;
                case VideoAutoProfile.Quality:
                    autoQuality.enumValueIndex = (int)VideoAutoQuality.Full;
                    targetFrameRate.intValue = 120;
                    graphicsSyncTimeout.intValue = 15;
                    highResCap.intValue = 0;
                    FindProperty(nameof(RemoteHostSettings.qualityVideoBufferFrames)).intValue = 0;
                    break;
                default:
                    autoQuality.enumValueIndex = (int)VideoAutoQuality.Full;
                    targetFrameRate.intValue = 60;
                    graphicsSyncTimeout.intValue = 12;
                    highResCap.intValue = 0;
                    FindProperty(nameof(RemoteHostSettings.balancedVideoBufferFrames)).intValue = 0;
                    break;
            }

            ApplySerializedSettingsIfChanged();
        }
    }
}
