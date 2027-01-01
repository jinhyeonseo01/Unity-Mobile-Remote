using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Shows the demo scene when a fresh copy of this project is opened for the first time.</summary>
static class DemoSceneOnFirstStart
{
    const string k_Scene = "Assets/RemoteDemo/RemoteDemo.unity";
    const string k_Shown = "Library/RemoteDemoShown"; // Library is not in git, so every copy starts without it

    [InitializeOnLoadMethod]
    static void Wait()
    {
        if (!Application.isBatchMode && !File.Exists(k_Shown))
            EditorApplication.update += Show;
    }

    static void Show()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;
        EditorApplication.update -= Show;
        if (EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(k_Scene))
            return;
        File.WriteAllText(k_Shown, "");
        var open = SceneManager.GetActiveScene();
        if (SceneManager.sceneCount == 1 && open.path.Length == 0 && !open.isDirty)
            EditorSceneManager.OpenScene(k_Scene);
    }
}
