using UnityEditor;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class AndroidCompanionBuildTools
    {
        [MenuItem("Tools/Remote Control/Open Window")]
        public static void OpenWindow()
        {
            RemoteControlWindow.ShowWindow();
        }
    }
}
