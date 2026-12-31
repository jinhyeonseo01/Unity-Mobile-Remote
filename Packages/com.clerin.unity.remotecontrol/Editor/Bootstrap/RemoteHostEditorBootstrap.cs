using System;
using UnityEditor;

namespace Clerin.UnityRemoteControl.Editor
{
    /// <summary>
    /// Editor lifecycle bridge:
    /// - tick host runtime on editor update
    /// - auto-start/stop stream on play mode transitions
    /// </summary>
    [InitializeOnLoad]
    public static partial class RemoteHostEditorBootstrap
    {
        private const string SelectedDeviceIdPrefKey = "Clerin.UnityRemoteControl.SelectedDeviceId";

        private static RemoteHostSettings _settings;
        private static RemoteControlEditorBuildSettings _buildSettings;
        private static string _lastAppliedResolutionSignature;

        static RemoteHostEditorBootstrap()
        {
            EnsureLifecycleHooksRegistered();
            EditorApplication.delayCall += Initialize;
        }

        public static RemoteHostSettings Settings => _settings ??= RemoteHostEditorSettingsUtility.LoadOrCreateSettingsAsset();
        public static RemoteControlEditorBuildSettings BuildSettings => _buildSettings ??= RemoteHostEditorSettingsUtility.LoadOrCreateBuildSettingsAsset();

        public static string SelectedDeviceId
        {
            get => EditorPrefs.GetString(SelectedDeviceIdPrefKey, string.Empty);
            set
            {
                var next = value ?? string.Empty;
                var current = EditorPrefs.GetString(SelectedDeviceIdPrefKey, string.Empty);
                if (!string.Equals(current, next, StringComparison.Ordinal))
                {
                    _lastAppliedResolutionSignature = null;
                }

                EditorPrefs.SetString(SelectedDeviceIdPrefKey, next);
            }
        }

        public static RemoteHostService Host => RemoteHostRuntime.Instance;
    }
}
