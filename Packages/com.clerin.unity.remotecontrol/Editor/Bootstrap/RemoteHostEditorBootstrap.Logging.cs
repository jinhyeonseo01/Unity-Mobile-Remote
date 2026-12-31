using System;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Editor
{
    public static partial class RemoteHostEditorBootstrap
    {
        internal static event Action<string> BootstrapLogEmitted;

        private static void EmitBootstrapLog(string message)
        {
            var safeMessage = string.IsNullOrWhiteSpace(message) ? "-" : message.Trim();
            var listeners = BootstrapLogEmitted;
            if (listeners == null)
            {
                return;
            }

            foreach (Action<string> handler in listeners.GetInvocationList())
            {
                try
                {
                    handler(safeMessage);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[RemoteControl] BootstrapLogEmitted listener failed: {ex.Message}");
                }
            }
        }

        internal static void RecordBootstrapLogForTests(string message)
        {
            EmitBootstrapLog(message);
        }
    }
}
