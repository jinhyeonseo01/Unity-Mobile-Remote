using System.IO;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    [CreateAssetMenu(fileName = "RemoteControlEditorBuildSettings", menuName = "Remote Control/Editor Build Settings")]
    public sealed class RemoteControlEditorBuildSettings : ScriptableObject
    {
        public const string DefaultAndroidOutputDirectory = "Build/AndroidCompanion";
        public const string DefaultAndroidOutputApkName = "UnityRemoteCompanion-debug.apk";
        public const string DefaultAndroidCompanionPackageId = "com.clerin.unity.remote.companion";

        [Header("Android Companion Build")]
        public string androidOutputDirectory = DefaultAndroidOutputDirectory;
        public string androidOutputApkName = DefaultAndroidOutputApkName;
        public string androidCompanionPackageId = DefaultAndroidCompanionPackageId;
        [Min(0)]
        [Tooltip("Optional Android companion targetSdk override. Use 0 to keep the companion project's default targetSdk.")]
        public int androidTargetSdkOverride = 0;

        private void OnEnable()
        {
            Normalize();
        }

        private void OnValidate()
        {
            Normalize();
        }

        private void Normalize()
        {
            androidOutputDirectory = string.IsNullOrWhiteSpace(androidOutputDirectory)
                ? DefaultAndroidOutputDirectory
                : androidOutputDirectory.Trim();

            androidOutputApkName = NormalizeAndroidApkName(androidOutputApkName);
            androidCompanionPackageId = string.IsNullOrWhiteSpace(androidCompanionPackageId)
                ? DefaultAndroidCompanionPackageId
                : androidCompanionPackageId.Trim();

            if (androidTargetSdkOverride < 0)
            {
                androidTargetSdkOverride = 0;
            }
        }

        private static string NormalizeAndroidApkName(string configuredName)
        {
            var candidate = string.IsNullOrWhiteSpace(configuredName)
                ? DefaultAndroidOutputApkName
                : configuredName.Trim();
            if (candidate.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || candidate.Contains("/")
                || candidate.Contains("\\"))
            {
                return DefaultAndroidOutputApkName;
            }

            return candidate;
        }
    }
}
