using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    /// <summary>
    /// Best-effort editor-only override so remote input keeps driving Play Mode even when GameView is not focused.
    /// Uses reflection to avoid hard assembly references to InputSystem editor-only APIs.
    /// </summary>
    internal static class RemoteControlEditorInputFocusUtility
    {
        private static readonly string[] PreferredBehaviorNames =
        {
            "AllDeviceInputAlwaysGoesToGameView",
            "AllDeviceInputAlwaysGoesToGameViewAndNeverToEditor",
        };

        private const BindingFlags StaticBinding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const BindingFlags InstanceBinding = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static bool _reflectionInitialized;
        private static bool _available;
        private static bool _overrideApplied;
        private static bool _loggedUnavailable;
        private static PropertyInfo _settingsProperty;
        private static PropertyInfo _editorInputBehaviorProperty;
        private static object _forcedBehaviorValue;
        private static object _previousBehaviorValue;

        internal static void SetOverride(bool enabled)
        {
            if (!EnsureReflection())
            {
                return;
            }

            object settings;
            try
            {
                settings = _settingsProperty.GetValue(null);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RemoteControl] Failed to read InputSystem settings: {ex.Message}");
                return;
            }

            if (settings == null)
            {
                return;
            }

            if (enabled)
            {
                if (_overrideApplied)
                {
                    return;
                }

                try
                {
                    _previousBehaviorValue = _editorInputBehaviorProperty.GetValue(settings);
                    _editorInputBehaviorProperty.SetValue(settings, _forcedBehaviorValue);
                    _overrideApplied = true;
                    Debug.Log("[RemoteControl] Editor input behavior override enabled (GameView focus no longer required).");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] Failed to enable editor input behavior override: {ex.Message}");
                }

                return;
            }

            if (!_overrideApplied)
            {
                return;
            }

            try
            {
                if (_previousBehaviorValue != null)
                {
                    _editorInputBehaviorProperty.SetValue(settings, _previousBehaviorValue);
                }

                _overrideApplied = false;
                _previousBehaviorValue = null;
                Debug.Log("[RemoteControl] Editor input behavior override restored.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RemoteControl] Failed to restore editor input behavior override: {ex.Message}");
            }
        }

        private static bool EnsureReflection()
        {
            if (_reflectionInitialized)
            {
                return _available;
            }

            _reflectionInitialized = true;

            var inputSystemType = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
            if (inputSystemType == null)
            {
                LogUnavailableOnce("InputSystem type not found.");
                return false;
            }

            _settingsProperty = inputSystemType.GetProperty("settings", StaticBinding);
            if (_settingsProperty == null)
            {
                LogUnavailableOnce("InputSystem.settings property not found.");
                return false;
            }

            var settingsType = _settingsProperty.PropertyType;
            _editorInputBehaviorProperty = settingsType.GetProperty("editorInputBehaviorInPlayMode", InstanceBinding);
            if (_editorInputBehaviorProperty == null)
            {
                LogUnavailableOnce("InputSettings.editorInputBehaviorInPlayMode property not found.");
                return false;
            }

            var behaviorEnumType = _editorInputBehaviorProperty.PropertyType;
            if (!behaviorEnumType.IsEnum)
            {
                LogUnavailableOnce("editorInputBehaviorInPlayMode property is not an enum.");
                return false;
            }

            var enumNames = Enum.GetNames(behaviorEnumType);
            var preferredName = PreferredBehaviorNames.FirstOrDefault(candidate => enumNames.Contains(candidate));
            if (string.IsNullOrWhiteSpace(preferredName))
            {
                LogUnavailableOnce($"No supported editor input behavior enum value found. Available={string.Join(",", enumNames)}");
                return false;
            }

            _forcedBehaviorValue = Enum.Parse(behaviorEnumType, preferredName);
            _available = true;
            return true;
        }

        private static void LogUnavailableOnce(string reason)
        {
            if (_loggedUnavailable)
            {
                return;
            }

            _loggedUnavailable = true;
            Debug.Log($"[RemoteControl] Editor input behavior override unavailable: {reason}");
        }
    }
}
