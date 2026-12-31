using System.Runtime.InteropServices;
using Unity.Scripting.LifecycleManagement;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Microseconds on the clock the native encoder stamps packets with. Stopwatch counts from another
    /// starting point in Unity, so the two must not be mixed.
    /// </summary>
    [NoAutoStaticsCleanup]
    static class EditorClock
    {
#if UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long ticks);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long ticksPerSecond);

        static readonly long s_Frequency = QueryPerformanceFrequency(out var frequency) ? frequency : 1;

        public static long NowUs()
        {
            QueryPerformanceCounter(out var ticks);
            return ticks / s_Frequency * 1_000_000 + ticks % s_Frequency * 1_000_000 / s_Frequency;
        }
#else
        public static long NowUs() => System.Diagnostics.Stopwatch.GetTimestamp() * 1_000_000 / System.Diagnostics.Stopwatch.Frequency;
#endif
    }
}
