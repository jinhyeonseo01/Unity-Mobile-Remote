using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class RemoteHostEditorBootstrap
    {
        [Serializable]
        private sealed class PreferredRouteEntry
        {
            public string deviceId;
            public string preferredClientId;
        }

        [Serializable]
        private sealed class PreferredRouteMapData
        {
            public List<PreferredRouteEntry> entries = new List<PreferredRouteEntry>();
        }

        private const string PreferredRouteMapPrefKey = "Clerin.UnityRemoteControl.PreferredRouteMap";
        private const string ResumeStandbyAfterReloadPrefKey = "Clerin.UnityRemoteControl.ResumeStandbyAfterReload";
        private const string PendingPlayStartDevicePrefKey = "Clerin.UnityRemoteControl.PendingPlayStartDeviceId";

        private static bool _preferredRouteMapLoaded;
        private static readonly Dictionary<string, string> PreferredRouteClientByDevice = new Dictionary<string, string>();

        /// <summary>
        /// Returns the persisted preferred signaling route(clientId) for one physical device(deviceId).
        /// Empty means auto-route selection (USB first, then Wi-Fi).
        /// </summary>
        public static string GetPreferredRouteClientId(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return string.Empty;
            }

            EnsurePreferredRouteMapLoaded();
            return PreferredRouteClientByDevice.TryGetValue(deviceId, out var preferredClientId)
                ? preferredClientId
                : string.Empty;
        }

        /// <summary>
        /// Persists per-device route override. Pass empty to revert back to auto selection.
        /// </summary>
        public static void SetPreferredRouteClientId(string deviceId, string preferredClientId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return;
            }

            EnsurePreferredRouteMapLoaded();
            if (string.IsNullOrWhiteSpace(preferredClientId))
            {
                PreferredRouteClientByDevice.Remove(deviceId);
            }
            else
            {
                PreferredRouteClientByDevice[deviceId] = preferredClientId;
            }

            SavePreferredRouteMap();
        }

        private static void CaptureStandbyResumeIntentForDomainReload()
        {
            EditorPrefs.SetBool(ResumeStandbyAfterReloadPrefKey, Host.State != HostRuntimeState.Stopped);
        }

        private static bool ConsumeStandbyResumeIntent()
        {
            var shouldResume = EditorPrefs.GetBool(ResumeStandbyAfterReloadPrefKey, false);
            EditorPrefs.DeleteKey(ResumeStandbyAfterReloadPrefKey);
            return shouldResume;
        }

        private static void QueuePreparedPlayStartDevice(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                EditorPrefs.DeleteKey(PendingPlayStartDevicePrefKey);
                return;
            }

            EditorPrefs.SetString(PendingPlayStartDevicePrefKey, deviceId);
        }

        private static string ConsumePreparedPlayStartDevice()
        {
            var prepared = EditorPrefs.GetString(PendingPlayStartDevicePrefKey, string.Empty);
            EditorPrefs.DeleteKey(PendingPlayStartDevicePrefKey);
            return prepared ?? string.Empty;
        }

        /// <summary>
        /// Lazy-loads route preferences once per domain reload.
        /// Data format: JSON payload serialized via Unity JsonUtility.
        /// </summary>
        private static void EnsurePreferredRouteMapLoaded()
        {
            if (_preferredRouteMapLoaded)
            {
                return;
            }

            _preferredRouteMapLoaded = true;
            PreferredRouteClientByDevice.Clear();

            var raw = EditorPrefs.GetString(PreferredRouteMapPrefKey, string.Empty);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            PreferredRouteMapData data = null;
            try
            {
                data = JsonUtility.FromJson<PreferredRouteMapData>(raw);
            }
            catch
            {
                // If old/corrupted payload exists, ignore and recreate on next save.
            }

            if (data == null || data.entries == null || data.entries.Count == 0)
            {
                return;
            }

            for (var i = 0; i < data.entries.Count; i++)
            {
                var entry = data.entries[i];
                if (entry == null ||
                    string.IsNullOrWhiteSpace(entry.deviceId) ||
                    string.IsNullOrWhiteSpace(entry.preferredClientId))
                {
                    continue;
                }

                PreferredRouteClientByDevice[entry.deviceId] = entry.preferredClientId;
            }
        }

        /// <summary>
        /// Persists current in-memory route preference map to EditorPrefs.
        /// </summary>
        private static void SavePreferredRouteMap()
        {
            if (PreferredRouteClientByDevice.Count == 0)
            {
                EditorPrefs.DeleteKey(PreferredRouteMapPrefKey);
                return;
            }

            var data = new PreferredRouteMapData();
            foreach (var pair in PreferredRouteClientByDevice)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value))
                {
                    continue;
                }

                data.entries.Add(new PreferredRouteEntry
                {
                    deviceId = pair.Key,
                    preferredClientId = pair.Value,
                });
            }

            if (data.entries.Count == 0)
            {
                EditorPrefs.DeleteKey(PreferredRouteMapPrefKey);
                return;
            }

            var serialized = JsonUtility.ToJson(data);
            EditorPrefs.SetString(PreferredRouteMapPrefKey, serialized);
        }
    }
}
