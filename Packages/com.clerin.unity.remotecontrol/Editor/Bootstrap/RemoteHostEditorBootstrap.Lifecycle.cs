using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class RemoteHostEditorBootstrap
    {
        private static bool _initialized;
        private static bool _hooksRegistered;

        // One-time static initialization after domain load.
        private static void Initialize()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            EnsureLifecycleHooksRegistered();
            _settings = RemoteHostEditorSettingsUtility.LoadOrCreateSettingsAsset();
            _buildSettings = RemoteHostEditorSettingsUtility.LoadOrCreateBuildSettingsAsset();

            if (ConsumeStandbyResumeIntent())
            {
                EnsureStandby();
                return;
            }

            if (_settings != null &&
                _settings.autoStandbyOnEditorLaunch &&
                Host.State == HostRuntimeState.Stopped)
            {
                EnsureStandby();
            }
        }

        private static void EnsureLifecycleHooksRegistered()
        {
            if (_hooksRegistered)
            {
                return;
            }

            _hooksRegistered = true;
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.quitting += OnEditorQuitting;
        }

        private static void OnEditorUpdate()
        {
            _editorUpdateSequence++;
            var nowSeconds = EditorApplication.timeSinceStartup;
            RemoteHostRuntime.FlushPendingInput();
            ProcessPendingStandbyStart(nowSeconds);
            PollStandbyReverseCoordinator(nowSeconds);
            ProcessStagedPlayModeSessionBootstrap();
            UpdatePendingAutoStartSession();
            ProcessStagedGameViewResolutionApply();
            SyncEditorInputBehaviorOverride();
            SyncSelectedDeviceGameViewResolutionLive();
            ProcessDeferredSessionBootstrapStart();

            // Keep editor-idle overhead near zero when standby/streaming are not active.
            if (Host.State == HostRuntimeState.Stopped)
            {
                if (!_pendingStandbyStart)
                {
                    _nextUsbReverseRecoveryAt = 0d;
                }

                _nextLiveResolutionSyncAt = 0d;
                _nextStreamingResolutionSyncAt = 0d;
                _lastAppliedResolutionSignature = null;
                return;
            }

            RemoteHostRuntime.Tick(nowSeconds);
        }

        // Keeps runtime behavior consistent when entering/exiting play mode.
        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode || change == PlayModeStateChange.ExitingPlayMode)
            {
                CaptureStandbyResumeIntentForDomainReload();
            }

            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                var shouldResumeStandby = ConsumeStandbyResumeIntent();
                var preparedDeviceId = ConsumePreparedPlayStartDevice();
                var autoStartDeviceId = !string.IsNullOrWhiteSpace(preparedDeviceId)
                    ? preparedDeviceId
                    : (Settings.autoStartStreamOnPlay ? SelectedDeviceId : string.Empty);

                if (shouldResumeStandby || !string.IsNullOrWhiteSpace(autoStartDeviceId))
                {
                    EnsureStandby();
                }

                if (!string.IsNullOrWhiteSpace(autoStartDeviceId))
                {
                    QueueStagedPlayModeSessionBootstrap(autoStartDeviceId);
                }

                return;
            }

            if (change == PlayModeStateChange.EnteredEditMode)
            {
                if (ConsumeStandbyResumeIntent())
                {
                    EnsureStandby();
                }

                return;
            }

            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                ClearAutoStartSession();
                Host.StopSession();
            }
        }

        private static void OnBeforeAssemblyReload()
        {
            if (Host.State != HostRuntimeState.Stopped)
            {
                CaptureStandbyResumeIntentForDomainReload();
            }

            Debug.Log("[RemoteControl] bootstrap_interruption_cleanup: stage=before_assembly_reload,target=editor_host,reason=domain_reload,fallback=0,cleanup_applied=1");
            ClearAutoStartSession();
            // Always release sockets/listeners before any domain reload.
            // Standby intent is persisted above and resumed on next domain init/play-enter.
            _nextStandbyRetryAt = 0d;
            CancelStandbyRuntimeMaintenance();
            _nextLiveResolutionSyncAt = 0d;
            _lastAppliedResolutionSignature = null;
            RemoteControlEditorInputFocusUtility.SetOverride(false);
            Host.StopStandby();
        }

        private static void OnEditorQuitting()
        {
            Debug.Log("[RemoteControl] bootstrap_interruption_cleanup: stage=editor_quit,target=editor_host,reason=editor_quit,fallback=0,cleanup_applied=1");
            ClearAutoStartSession();
            EditorPrefs.DeleteKey(ResumeStandbyAfterReloadPrefKey);
            EditorPrefs.DeleteKey(PendingPlayStartDevicePrefKey);
            _nextStandbyRetryAt = 0d;
            CancelStandbyRuntimeMaintenance();
            _nextLiveResolutionSyncAt = 0d;
            _lastAppliedResolutionSignature = null;
            RemoteControlEditorInputFocusUtility.SetOverride(false);
            Host.StopStandby();
        }
    }
}
