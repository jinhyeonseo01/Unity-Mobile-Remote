using System;

namespace Clerin.UnityRemoteControl.Editor
{
    public sealed partial class RemoteControlWindowController
    {
        public void FlushPendingLogs(bool shouldTrackProfiler)
        {
            lock (_pendingLogGate)
            {
                if (_pendingLogs.Count == 0)
                {
                    return;
                }

                while (_pendingLogs.Count > 0)
                {
                    var entry = _pendingLogs.Dequeue();
                    _logs.Add($"{entry.localTime:HH:mm:ss} {entry.message}");
                    if (shouldTrackProfiler)
                    {
                        TrackProfilerEventFromLog(entry.message);
                    }
                }
            }

            if (_logs.Count > MaxLogs)
            {
                _logs.RemoveRange(0, _logs.Count - MaxLogs);
            }
        }

        public void ClearLogs()
        {
            _logs.Clear();
        }

        internal void RecordLogForTests(string message)
        {
            OnHostLogEmitted(message);
        }

        internal void RecordStreamingStatusForTests(string status)
        {
            OnHostStreamingStatusEmitted(status);
        }

        private void OnBootstrapLogEmitted(string message)
        {
            OnHostLogEmitted(message);
        }

        private void OnHostStreamingStatusEmitted(string status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return;
            }

            OnHostLogEmitted($"WebRTC: {status}");
        }

        private void OnHostLogEmitted(string message)
        {
            var safeMessage = string.IsNullOrWhiteSpace(message) ? "-" : message.Trim();
            lock (_pendingLogGate)
            {
                if (_pendingLogs.Count >= MaxPendingLogs)
                {
                    _pendingLogs.Dequeue();
                }

                _pendingLogs.Enqueue(new RemoteControlWindow.PendingLogEntry
                {
                    localTime = DateTime.Now,
                    message = safeMessage,
                });
            }

            RequestRepaint();
        }
    }
}
