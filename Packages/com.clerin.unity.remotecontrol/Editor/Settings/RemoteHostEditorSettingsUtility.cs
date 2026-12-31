using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    internal static class RemoteHostEditorSettingsUtility
    {
        private const string AssetDirectory = "Assets/RemoteControl";
        private const string RuntimeAssetPath = "Assets/RemoteControl/RemoteHostSettings.asset";
        private const string BuildAssetPath = "Assets/RemoteControl/RemoteControlEditorBuildSettings.asset";

        public static RemoteHostSettings LoadOrCreateSettingsAsset()
        {
            return LoadOrCreateAsset(RuntimeAssetPath, ScriptableObject.CreateInstance<RemoteHostSettings>);
        }

        public static RemoteControlEditorBuildSettings LoadOrCreateBuildSettingsAsset()
        {
            return LoadOrCreateAsset(BuildAssetPath, ScriptableObject.CreateInstance<RemoteControlEditorBuildSettings>);
        }

        private static T LoadOrCreateAsset<T>(string assetPath, Func<T> createAsset) where T : ScriptableObject
        {
            var settings = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (settings != null)
            {
                return settings;
            }

            if (!AssetDatabase.IsValidFolder(AssetDirectory))
            {
                Directory.CreateDirectory(AssetDirectory);
                AssetDatabase.Refresh();
            }

            settings = createAsset();
            AssetDatabase.CreateAsset(settings, assetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return settings;
        }

        public static string TryConvertToProjectRelativePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            // A project-relative path keeps the settings asset portable when the whole Unity
            // project moves to another machine or drive letter.
            var absolutePath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var projectRoot = Path.GetFullPath(Directory.GetCurrentDirectory())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var projectRootWithSeparator = projectRoot + Path.DirectorySeparatorChar;
            if (!absolutePath.StartsWith(projectRootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                return absolutePath;
            }

            return absolutePath.Substring(projectRootWithSeparator.Length)
                .Replace('\\', '/');
        }
    }
}
