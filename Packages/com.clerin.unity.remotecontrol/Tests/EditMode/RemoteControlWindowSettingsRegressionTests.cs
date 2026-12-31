using System;
using System.Reflection;
using Clerin.UnityRemoteControl.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class RemoteControlWindowSettingsRegressionTests
    {
        private RemoteHostSettings _originalSettings;
        private RemoteControlEditorBuildSettings _originalBuildSettings;
        private RemoteHostSettings _testSettings;
        private RemoteControlEditorBuildSettings _testBuildSettings;
        private RemoteControlWindow _window;

        [SetUp]
        public void SetUp()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();
            _originalSettings = GetPrivateStaticField<RemoteHostSettings>(typeof(RemoteHostEditorBootstrap), "_settings");
            _originalBuildSettings = GetPrivateStaticField<RemoteControlEditorBuildSettings>(typeof(RemoteHostEditorBootstrap), "_buildSettings");

            _testSettings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            _testBuildSettings = ScriptableObject.CreateInstance<RemoteControlEditorBuildSettings>();
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_settings", _testSettings);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_buildSettings", _testBuildSettings);

            _window = ScriptableObject.CreateInstance<RemoteControlWindow>();
            SetPrivateField(_window, "_serializedSettings", new SerializedObject(_testSettings));
            SetPrivateField(_window, "_serializedBuildSettings", new SerializedObject(_testBuildSettings));
        }

        [TearDown]
        public void TearDown()
        {
            AndroidCompanionBuildTools.ResetServicesForTests();
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_settings", _originalSettings);
            SetPrivateStaticField(typeof(RemoteHostEditorBootstrap), "_buildSettings", _originalBuildSettings);

            if (_window != null)
            {
                ScriptableObject.DestroyImmediate(_window);
            }

            if (_testSettings != null)
            {
                ScriptableObject.DestroyImmediate(_testSettings);
            }

            if (_testBuildSettings != null)
            {
                ScriptableObject.DestroyImmediate(_testBuildSettings);
            }
        }

        [Test]
        public void ApplySerializedSettingsIfChanged_RuntimeOnlyChange_PreservesDiagnosticsCache()
        {
            var cachedDiagnostics = PrimeDiagnosticsCache();
            var serializedSettings = GetPrivateField<SerializedObject>(_window, "_serializedSettings");
            serializedSettings.Update();
            serializedSettings.FindProperty(nameof(RemoteHostSettings.targetFrameRate)).intValue = 77;

            InvokePrivateInstanceMethod(_window, "ApplySerializedSettingsIfChanged");

            Assert.That(_testSettings.targetFrameRate, Is.EqualTo(77));
            Assert.That(
                AndroidCompanionBuildTools.DiagnosticsService.GetDiagnostics(forceRefresh: false, includeAdbProbe: false),
                Is.SameAs(cachedDiagnostics));
        }

        [Test]
        public void ApplySerializedSettingsIfChanged_BuildChange_InvalidatesDiagnosticsCache()
        {
            var cachedDiagnostics = PrimeDiagnosticsCache();
            var serializedBuildSettings = GetPrivateField<SerializedObject>(_window, "_serializedBuildSettings");
            serializedBuildSettings.Update();
            serializedBuildSettings.FindProperty(nameof(RemoteControlEditorBuildSettings.androidOutputApkName)).stringValue =
                "SettingsRegression.apk";

            InvokePrivateInstanceMethod(_window, "ApplySerializedSettingsIfChanged");

            Assert.That(_testBuildSettings.androidOutputApkName, Is.EqualTo("SettingsRegression.apk"));
            var refreshedDiagnostics = AndroidCompanionBuildTools.DiagnosticsService.GetDiagnostics(forceRefresh: false, includeAdbProbe: false);
            Assert.That(refreshedDiagnostics, Is.Not.SameAs(cachedDiagnostics));
            Assert.That(refreshedDiagnostics.ApkOutputPath.Replace('\\', '/'), Does.EndWith("/SettingsRegression.apk"));
        }

        [Test]
        public void ApplyStreamingPreset_LowLatency_UpdatesStreamingCluster_WithoutInvalidatingDiagnostics()
        {
            _testSettings.qualityMode = VideoQualityMode.Manual;
            _testSettings.autoQualityProfile = VideoAutoProfile.Quality;
            _testSettings.resolutionMode = VideoResolutionMode.Fixed1080p;
            _testSettings.autoQuality = VideoAutoQuality.Full;
            _testSettings.targetFrameRate = 30;
            _testSettings.preferredVideoCodec = VideoCodecPreference.AV1;
            _testSettings.graphicsSyncTimeoutMs = 20;
            _testSettings.highResolutionFpsCap = 0;
            _testSettings.companionDecodeOnlyMode = true;
            _testSettings.lowLatencyVideoBufferFrames = 4;

            var serializedSettings = GetPrivateField<SerializedObject>(_window, "_serializedSettings");
            serializedSettings.Update();
            var cachedDiagnostics = PrimeDiagnosticsCache();

            InvokePrivateInstanceMethod(_window, "ApplyStreamingPreset", VideoAutoProfile.LowLatency);

            Assert.That(_testSettings.qualityMode, Is.EqualTo(VideoQualityMode.Auto));
            Assert.That(_testSettings.autoQualityProfile, Is.EqualTo(VideoAutoProfile.LowLatency));
            Assert.That(_testSettings.resolutionMode, Is.EqualTo(VideoResolutionMode.AutoMobileAspect));
            Assert.That(_testSettings.autoQuality, Is.EqualTo(VideoAutoQuality.Half));
            Assert.That(_testSettings.targetFrameRate, Is.EqualTo(60));
            Assert.That(_testSettings.preferredVideoCodec, Is.EqualTo(VideoCodecPreference.H264));
            Assert.That(_testSettings.graphicsSyncTimeoutMs, Is.EqualTo(8));
            Assert.That(_testSettings.highResolutionFpsCap, Is.EqualTo(90));
            Assert.That(_testSettings.companionDecodeOnlyMode, Is.False);
            Assert.That(_testSettings.lowLatencyVideoBufferFrames, Is.Zero);
            Assert.That(
                AndroidCompanionBuildTools.DiagnosticsService.GetDiagnostics(forceRefresh: false, includeAdbProbe: false),
                Is.SameAs(cachedDiagnostics));
        }

        private static AndroidBuildDiagnosticsModel PrimeDiagnosticsCache()
        {
            AndroidCompanionBuildTools.DiagnosticsService.Invalidate();
            var diagnostics = AndroidCompanionBuildTools.DiagnosticsService.GetDiagnostics(forceRefresh: true, includeAdbProbe: false);
            Assert.That(
                AndroidCompanionBuildTools.DiagnosticsService.GetDiagnostics(forceRefresh: false, includeAdbProbe: false),
                Is.SameAs(diagnostics));
            return diagnostics;
        }

        private static T GetPrivateStaticField<T>(Type owner, string fieldName) where T : class
        {
            return owner
                .GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null) as T;
        }

        private static void SetPrivateStaticField(Type owner, string fieldName, object value)
        {
            owner
                .GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic)
                ?.SetValue(null, value);
        }

        private static T GetPrivateField<T>(object instance, string fieldName) where T : class
        {
            return instance
                .GetType()
                .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(instance) as T;
        }

        private static void SetPrivateField(object instance, string fieldName, object value)
        {
            instance
                .GetType()
                .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(instance, value);
        }

        private static object InvokePrivateInstanceMethod(object instance, string methodName, params object[] args)
        {
            try
            {
                return instance
                    .GetType()
                    .GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(instance, args);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                throw ex.InnerException;
            }
        }
    }
}
