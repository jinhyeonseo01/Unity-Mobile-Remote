using UnityEditor;

namespace Clerin.UnityRemoteControl.Editor
{
    [InitializeOnLoad]
    public static partial class AndroidCompanionBuildTools
    {
        private static bool _interruptionLifecycleHooksRegistered;

        static AndroidCompanionBuildTools()
        {
            EnsureInterruptionLifecycleHooksRegistered();
        }

        private static void EnsureInterruptionLifecycleHooksRegistered()
        {
            if (_interruptionLifecycleHooksRegistered)
            {
                return;
            }

            _interruptionLifecycleHooksRegistered = true;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.quitting += OnEditorQuitting;
        }

        private static void OnBeforeAssemblyReload()
        {
            HandleEditorInterruptionCleanup(
                stage: "before_assembly_reload",
                target: "android_build_tool_state",
                reason: "domain_reload");
        }

        private static void OnEditorQuitting()
        {
            HandleEditorInterruptionCleanup(
                stage: "editor_quit",
                target: "android_build_tool_state",
                reason: "editor_quit");
        }
    }
}
