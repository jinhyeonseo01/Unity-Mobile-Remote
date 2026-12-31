using System;
using UnityEditor;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private Foldout _settingsAdvancedFoldout;

        private void BuildSettingsTab(VisualElement parent)
        {
            EnsureSerializedSettings();
            EnsureBuildSerializedSettings();

            var intro = RemoteControlWindowChrome.CreateSectionCard(
                "Settings",
                "Default view only shows the values needed for routine setup. Runtime and build internals stay behind Advanced.",
                out _,
                out _);
            parent.Add(intro);

            BuildConnectionSecuritySection(parent);
            BuildStreamingCoreSection(parent);
            BuildAndroidBuildOutputSection(parent);

            _settingsAdvancedFoldout = new Foldout
            {
                text = "Show Advanced Runtime, Network, and Diagnostics Settings",
                value = _showSettingsAdvanced,
            };
            _settingsAdvancedFoldout.RegisterValueChangedCallback(evt =>
            {
                _showSettingsAdvanced = evt.newValue;
            });
            var advancedSection = RemoteControlWindowChrome.CreateSectionCard(
                "Advanced",
                "Use these only when diagnosing edge cases or intentionally overriding the safe defaults.",
                out _,
                out _);
            BuildAdvancedStreamingSection(_settingsAdvancedFoldout);
            BuildAdvancedNetworkSection(_settingsAdvancedFoldout);
            BuildAdvancedRuntimeRecoverySection(_settingsAdvancedFoldout);
            BuildAdvancedBuildSection(_settingsAdvancedFoldout);
            advancedSection.Add(_settingsAdvancedFoldout);
            parent.Add(advancedSection);
        }

        private void RefreshSettingsTab(RemoteControlWindowViewState viewState)
        {
            RefreshConnectionSecuritySection();
            RefreshStreamingCoreSection();
            RefreshAndroidBuildOutputSection();
            RefreshAdvancedStreamingSection();
            RefreshAdvancedNetworkSection();
            RefreshAdvancedRuntimeRecoverySection();
            RefreshAdvancedBuildSection();

            if (_settingsAdvancedFoldout != null)
            {
                _settingsAdvancedFoldout.SetValueWithoutNotify(_showSettingsAdvanced);
            }
        }

        private void ApplySerializedSettingsIfChanged()
        {
            var runtimeChanged = _serializedSettings.ApplyModifiedProperties();
            var buildChanged = _serializedBuildSettings.ApplyModifiedProperties();
            if (!runtimeChanged && !buildChanged)
            {
                return;
            }

            if (runtimeChanged)
            {
                EditorUtility.SetDirty(RemoteHostEditorBootstrap.Settings);
            }

            if (buildChanged)
            {
                EditorUtility.SetDirty(RemoteHostEditorBootstrap.BuildSettings);
                InvalidateBuildDiagnostics();
            }

            AssetDatabase.SaveAssets();
        }

        private void UpdateRuntimeSerializedProperty(string propertyName, Action<SerializedProperty> applyChange)
        {
            EnsureSerializedSettings();
            _serializedSettings.Update();
            applyChange?.Invoke(FindProperty(propertyName));
            ApplySerializedSettingsIfChanged();
            RefreshUi();
        }

        private void UpdateBuildSerializedProperty(string propertyName, Action<SerializedProperty> applyChange)
        {
            EnsureBuildSerializedSettings();
            _serializedBuildSettings.Update();
            applyChange?.Invoke(FindBuildProperty(propertyName));
            ApplySerializedSettingsIfChanged();
            RefreshUi();
        }

        private Toggle CreateRuntimeToggle(string label, string propertyName, string tooltip = null)
        {
            var property = FindProperty(propertyName);
            var field = new Toggle(label)
            {
                value = property.boolValue,
                tooltip = tooltip ?? string.Empty,
            };
            field.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                UpdateRuntimeSerializedProperty(propertyName, prop => prop.boolValue = evt.newValue);
            });
            return field;
        }

        private IntegerField CreateRuntimeIntField(string label, string propertyName, string tooltip = null)
        {
            var property = FindProperty(propertyName);
            var field = new IntegerField(label)
            {
                value = property.intValue,
                isDelayed = true,
                tooltip = tooltip ?? string.Empty,
            };
            field.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                UpdateRuntimeSerializedProperty(propertyName, prop => prop.intValue = evt.newValue);
            });
            return field;
        }

        private FloatField CreateRuntimeFloatField(string label, string propertyName, string tooltip = null)
        {
            var property = FindProperty(propertyName);
            var field = new FloatField(label)
            {
                value = property.floatValue,
                isDelayed = true,
                tooltip = tooltip ?? string.Empty,
            };
            field.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                UpdateRuntimeSerializedProperty(propertyName, prop => prop.floatValue = evt.newValue);
            });
            return field;
        }

        private TextField CreateRuntimeTextField(string label, string propertyName, bool delayed = true, string tooltip = null)
        {
            var property = FindProperty(propertyName);
            var field = new TextField(label)
            {
                value = property.stringValue ?? string.Empty,
                isDelayed = delayed,
                tooltip = tooltip ?? string.Empty,
            };
            field.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                UpdateRuntimeSerializedProperty(propertyName, prop => prop.stringValue = evt.newValue ?? string.Empty);
            });
            return field;
        }

        private EnumField CreateRuntimeEnumField<TEnum>(string label, string propertyName, string tooltip = null)
            where TEnum : Enum
        {
            var property = FindProperty(propertyName);
            var value = ResolveEnumFieldValue<TEnum>(property);
            var field = new EnumField(label, value)
            {
                tooltip = tooltip ?? string.Empty,
            };
            field.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                UpdateRuntimeSerializedProperty(propertyName, prop =>
                {
                    var enumValue = evt.newValue as Enum;
                    prop.enumValueIndex = ResolveEnumValueIndex(prop, enumValue);
                });
            });
            return field;
        }

        private TextField CreateBuildTextField(string label, string propertyName, bool delayed = true, string tooltip = null)
        {
            var property = FindBuildProperty(propertyName);
            var field = new TextField(label)
            {
                value = property.stringValue ?? string.Empty,
                isDelayed = delayed,
                tooltip = tooltip ?? string.Empty,
            };
            field.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                UpdateBuildSerializedProperty(propertyName, prop => prop.stringValue = evt.newValue ?? string.Empty);
            });
            return field;
        }

        private IntegerField CreateBuildIntField(string label, string propertyName, string tooltip = null)
        {
            var property = FindBuildProperty(propertyName);
            var field = new IntegerField(label)
            {
                value = property.intValue,
                isDelayed = true,
                tooltip = tooltip ?? string.Empty,
            };
            field.RegisterValueChangedCallback(evt =>
            {
                if (_suppressSettingsCallbacks)
                {
                    return;
                }

                UpdateBuildSerializedProperty(propertyName, prop => prop.intValue = evt.newValue);
            });
            return field;
        }

        private static TEnum ResolveEnumFieldValue<TEnum>(SerializedProperty property)
            where TEnum : Enum
        {
            if (property == null || property.enumNames == null || property.enumNames.Length == 0)
            {
                return default;
            }

            var index = property.enumValueIndex;
            if (index < 0 || index >= property.enumNames.Length)
            {
                index = 0;
            }

            return (TEnum)Enum.Parse(typeof(TEnum), property.enumNames[index]);
        }

        private static int ResolveEnumValueIndex(SerializedProperty property, Enum value)
        {
            if (property == null || property.enumNames == null || property.enumNames.Length == 0 || value == null)
            {
                return 0;
            }

            var index = Array.IndexOf(property.enumNames, value.ToString());
            return index >= 0 ? index : property.enumValueIndex;
        }
    }
}
