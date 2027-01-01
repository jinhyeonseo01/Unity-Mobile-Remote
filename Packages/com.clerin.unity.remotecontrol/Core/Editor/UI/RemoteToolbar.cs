using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Toolbars;

namespace Clerin.UnityRemote
{
    /// <summary>Shows the phone in the main toolbar and opens the window.</summary>
    [NoAutoStaticsCleanup]
    static class RemoteToolbar
    {
        const string k_Path = "Mobile Remote/Phone";
        const double k_CheckSeconds = 0.5;

        static string s_Shown;
        static double s_NextCheck;

        [MainToolbarElement(k_Path, defaultDockPosition = MainToolbarDockPosition.Right)]
        static MainToolbarElement Create()
        {
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
            s_Shown = Text;
            return new MainToolbarButton(new MainToolbarContent(s_Shown, "Open Mobile Remote"), RemoteWindow.Open);
        }

        static string Text => RemoteHost.Status switch
        {
            RemoteStatus.Streaming => "Phone: live",
            RemoteStatus.Connected => "Phone: ready",
            RemoteStatus.NoPhone or RemoteStatus.AdbMissing => "Phone: none",
            RemoteStatus.InOtherEditor => "Phone: in use",
            _ => "Phone: set up",
        };

        static void Update()
        {
            if (EditorApplication.timeSinceStartup < s_NextCheck)
                return;
            s_NextCheck = EditorApplication.timeSinceStartup + k_CheckSeconds;
            if (Text != s_Shown)
                MainToolbar.Refresh(k_Path);
        }
    }
}
