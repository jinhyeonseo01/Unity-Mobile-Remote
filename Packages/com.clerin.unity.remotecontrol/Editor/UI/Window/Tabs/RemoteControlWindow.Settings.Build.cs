using System.IO;
using UnityEditor;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindow
    {
        private TextField _settingsOutputDirectoryField;
        private TextField _settingsOutputApkNameField;
        private TextField _settingsPackageIdField;
        private Label _settingsResolvedApkPathLabel;
        private IntegerField _settingsTargetSdkOverrideField;

        private void BuildAndroidBuildOutputSection(VisualElement parent)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(
                "Android Build Output",
                "Only the output path and exported package identity stay in the default setup surface.",
                out _,
                out _);

            _settingsOutputDirectoryField = CreateBuildTextField("Android Output Directory", nameof(RemoteControlEditorBuildSettings.androidOutputDirectory));
            section.Add(_settingsOutputDirectoryField);

            var outputActionStrip = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                    marginBottom = 8f,
                },
            };
            outputActionStrip.Add(RemoteControlWindowChrome.CreateActionButton("Browse", UiStatusTone.Neutral, BrowseAndroidOutputDirectory));
            outputActionStrip.Add(RemoteControlWindowChrome.CreateActionButton("Open Output Folder", UiStatusTone.Success, () =>
            {
                ApplySerializedSettingsIfChanged();
                AndroidCompanionBuildTools.ArtifactsService.OpenConfiguredOutputFolder();
            }));
            section.Add(outputActionStrip);

            _settingsOutputApkNameField = CreateBuildTextField("APK File Name", nameof(RemoteControlEditorBuildSettings.androidOutputApkName));
            _settingsPackageIdField = CreateBuildTextField("Package ID", nameof(RemoteControlEditorBuildSettings.androidCompanionPackageId));
            section.Add(_settingsOutputApkNameField);
            section.Add(_settingsPackageIdField);
            section.Add(RemoteControlWindowChrome.CreateKeyValueRow("Resolved APK Path", "-", out _settingsResolvedApkPathLabel));
            parent.Add(section);
        }

        private void RefreshAndroidBuildOutputSection()
        {
            if (_settingsOutputDirectoryField == null)
            {
                return;
            }

            _suppressSettingsCallbacks = true;
            _serializedBuildSettings.Update();
            _settingsOutputDirectoryField.SetValueWithoutNotify(FindBuildProperty(nameof(RemoteControlEditorBuildSettings.androidOutputDirectory)).stringValue ?? string.Empty);
            _settingsOutputApkNameField.SetValueWithoutNotify(FindBuildProperty(nameof(RemoteControlEditorBuildSettings.androidOutputApkName)).stringValue ?? string.Empty);
            _settingsPackageIdField.SetValueWithoutNotify(FindBuildProperty(nameof(RemoteControlEditorBuildSettings.androidCompanionPackageId)).stringValue ?? string.Empty);
            _settingsResolvedApkPathLabel.text = AndroidCompanionBuildTools.ArtifactsService.GetConfiguredOutputApkPath();
            _suppressSettingsCallbacks = false;
        }

        private void BuildAdvancedBuildSection(VisualElement parent)
        {
            var section = RemoteControlWindowChrome.CreateSectionCard(
                "Advanced Build Overrides",
                "compileSdk follows the newest compatible platform automatically. targetSdk override stays advanced because most users should leave it alone.",
                out _,
                out _);
            _settingsTargetSdkOverrideField = CreateBuildIntField(
                "Target SDK Override",
                nameof(RemoteControlEditorBuildSettings.androidTargetSdkOverride),
                "Use 0 to keep the companion project's default targetSdk.");
            section.Add(_settingsTargetSdkOverrideField);
            parent.Add(section);
        }

        private void RefreshAdvancedBuildSection()
        {
            if (_settingsTargetSdkOverrideField == null)
            {
                return;
            }

            _suppressSettingsCallbacks = true;
            _serializedBuildSettings.Update();
            _settingsTargetSdkOverrideField.SetValueWithoutNotify(FindBuildProperty(nameof(RemoteControlEditorBuildSettings.androidTargetSdkOverride)).intValue);
            _suppressSettingsCallbacks = false;
        }

        private void BrowseAndroidOutputDirectory()
        {
            EnsureBuildSerializedSettings();
            var current = FindBuildProperty(nameof(RemoteControlEditorBuildSettings.androidOutputDirectory)).stringValue;
            var absoluteCurrent = string.IsNullOrWhiteSpace(current)
                ? Directory.GetCurrentDirectory()
                : Path.GetFullPath(current);

            var selected = EditorUtility.OpenFolderPanel("Select Android APK Output Folder", absoluteCurrent, string.Empty);
            if (string.IsNullOrWhiteSpace(selected))
            {
                return;
            }

            UpdateBuildSerializedProperty(
                nameof(RemoteControlEditorBuildSettings.androidOutputDirectory),
                prop => prop.stringValue = RemoteHostEditorSettingsUtility.TryConvertToProjectRelativePath(selected));
        }
    }
}
