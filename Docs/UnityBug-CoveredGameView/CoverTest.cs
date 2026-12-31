using System; using System.IO; using System.Linq; using System.Reflection; using System.Threading;
using UnityEditor; using UnityEngine; using UnityEngine.Profiling;

// Plays, covers the Game tab with a neighbouring tab, uncovers it, covers it again limited to ~60 fps, quits.
[InitializeOnLoad]
static class CoverTest
{
    static readonly string Dir = Path.GetDirectoryName(Application.dataPath);
    static double s_Start = -1, s_Next, s_PhaseStart; static int s_Phase, s_Frames; static double s_LastLog;
    static EditorWindow s_Game, s_Other;
    static readonly double[] k_Length = { 5, 8, 3, 12, 3 };
    static CoverTest() { EditorUserSettings.desiredImportWorkerCount = 0; EditorUserSettings.standbyImportWorkerCount = 0; EditorApplication.update += Update; }
    static void Log(string s) => File.AppendAllText(Dir + "/cover.txt", $"{DateTime.Now:HH:mm:ss.f} {s}\n");
    static bool Stop => File.Exists(Dir + "/stop.txt");
    static void Update()
    {
        try { Step(); }
        catch (Exception e) { Log("ERROR " + e); EditorApplication.update -= Update; EditorApplication.Exit(2); }
    }
    static void Step()
    {
        var now = EditorApplication.timeSinceStartup;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool("cover.started", false) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (s_Start < 0) { s_Start = now; return; }
            if (now - s_Start < 4) return;
            SessionState.SetBool("cover.started", true);
            PlayerSettings.runInBackground = true;
            EditorApplication.isPlaying = true;
            return;
        }
        if (s_Game == null)
        {
            Application.runInBackground = true;
            var all = Resources.FindObjectsOfTypeAll<EditorWindow>();
            var parent = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic);
            s_Game = all.First(w => w.GetType().Name == "GameView");
            s_Other = all.FirstOrDefault(w => w != s_Game && parent.GetValue(w) != null && parent.GetValue(w) == parent.GetValue(s_Game));
            if (s_Other == null) throw new Exception("nothing shares the Game tab's place");
            s_Game.ShowTab(); s_PhaseStart = s_LastLog = now; s_Frames = Time.frameCount;
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            Log($"api {SystemInfo.graphicsDeviceType} pipeline {(rp ? rp.GetType().Name : "built-in")} cover {s_Other.GetType().Name} vsync {QualitySettings.vSyncCount} target {Application.targetFrameRate} camera {Camera.allCamerasCount} remote {AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name.StartsWith("Clerin"))}");
        }
        if (now - s_LastLog >= 1)
        {
            Log($"phase {s_Phase} fps {(Time.frameCount - s_Frames) / (now - s_LastLog):0} reserved {Profiler.GetTotalReservedMemoryLong() >> 20} gfxdriver {Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} mono {Profiler.GetMonoHeapSizeLong() >> 20}");
            s_LastLog = now; s_Frames = Time.frameCount;
        }
        if (now - s_PhaseStart > k_Length[s_Phase] || (s_Phase == 3 && Stop))
        {
            if (s_Phase == 3 && Stop) Log("memory guard ended the covered phase");
            s_Phase++; s_PhaseStart = now;
            if (s_Phase == k_Length.Length) { Log("done"); EditorApplication.update -= Update; EditorApplication.Exit(0); return; }
            if (s_Phase == 3) File.WriteAllText(Dir + "/covered.txt", "");
            if (s_Phase % 2 == 1) s_Other.ShowTab(); else s_Game.ShowTab();
        }
        if (s_Phase == 1) Thread.Sleep(16);
    }
}
