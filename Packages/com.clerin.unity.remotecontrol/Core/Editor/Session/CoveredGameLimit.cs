using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// TEMPORARY: delete this file, its one call in <see cref="RemoteHost"/> and the sections about it in the READMEs
    /// when Unity has fixed the bug.
    /// While another tab covers the game, Unity 6000.7.1f1 on Direct3D 12 runs it as fast as it can and the editor's
    /// memory grows by gigabytes per second until it crashes. This keeps the game near 60 fps meanwhile.
    /// Docs/UnityBug-CoveredGameView in the repository has the measurements.
    /// </summary>
    static class CoveredGameLimit
    {
        public static void Wait() => Thread.Sleep(16);
    }
}
