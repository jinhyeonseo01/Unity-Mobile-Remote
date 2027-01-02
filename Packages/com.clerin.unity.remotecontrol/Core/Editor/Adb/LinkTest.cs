using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace Clerin.UnityRemote
{
    /// <summary>How good the way to the phone is, and whether that is enough for the chosen video.</summary>
    sealed class LinkReport
    {
        /// <summary>The video's bitrate changes; with less room than this it would drop often.</summary>
        const float k_Room = 1.5f;

        public bool IsWireless;
        /// <summary>What the link carries, and what the chosen video needs at most, in megabits per second.</summary>
        public float Megabits, VideoMegabits;
        /// <summary>How long the phone took to answer, in milliseconds.</summary>
        public float TypicalMs, LongestMs;
        /// <summary>How often nothing got through for a moment.</summary>
        public int Stalls;

        public bool IsFast => Megabits >= VideoMegabits * k_Room;
        public bool IsGood => IsFast && Stalls == 0;

        public string Numbers => $"{Megabits:0} Mbps  ·  answers in {TypicalMs:0.#} ms, at most {LongestMs:0} ms  ·  " +
            (Stalls == 0 ? "no stalls" : Stalls == 1 ? "1 stall" : $"{Stalls} stalls");

        public string Verdict =>
            !IsFast ? $"Too slow for the chosen video, which needs up to {VideoMegabits:0} Mbps. Choose a smaller one, or " +
                (IsWireless ? "use the cable." : "try another cable or USB port.") :
            Stalls > 0 ? "Fast enough, but it stood still for a moment. The picture stutters when that happens. " +
                (IsWireless ? "A cable does not have this problem." : "Try another cable or USB port.") :
            "Good for the chosen video.";
    }

    /// <summary>
    /// Measures the way to a phone: first how much it carries, then for some seconds whether it stands still, while it
    /// carries as much as the chosen video. It takes adb's way, like everything the app sends and gets, so the app is
    /// not needed. Nothing is stored on the phone.
    /// </summary>
    sealed class LinkTest : IDisposable
    {
        const int k_Block = 64 * 1024;
        const int k_MinBlocks = 16;
        /// <summary>256 MB.</summary>
        const int k_MaxBlocks = 4096;
        /// <summary>A shorter transfer says little, because the first part of it only fills buffers.</summary>
        const float k_EnoughSeconds = 0.7f;
        const float k_WantedSeconds = 1.2f;
        const int k_Attempts = 5;
        const int k_EchoEveryMs = 10;
        const float k_StallMs = 50;
        const int k_TimeoutMs = 5000;

        readonly AdbClient m_Adb;
        readonly PhoneRoute m_Route;
        readonly int m_Bitrate, m_Fps;
        readonly float m_Seconds;
        readonly List<TcpClient> m_Clients = new List<TcpClient>();
        volatile bool m_Stopped;
        volatile bool m_Running = true;
        volatile LinkReport m_Report;
        volatile string m_Error;
        volatile string m_Progress = "Measuring the speed…";

        public LinkTest(AdbClient adb, PhoneRoute route, int bitrate, int fps, float seconds = 10)
        {
            m_Adb = adb;
            m_Route = route;
            m_Bitrate = bitrate;
            m_Fps = fps;
            m_Seconds = seconds;
            new Thread(Run) { IsBackground = true, Name = "Mobile Remote link test" }.Start();
        }

        public bool IsRunning => m_Running;
        /// <summary>What it does now.</summary>
        public string Progress => m_Progress;
        /// <summary>Null until it is done, and when it failed.</summary>
        public LinkReport Report => m_Report;
        /// <summary>Why there is no report, or null.</summary>
        public string Error => m_Error;

        void Run()
        {
            try
            {
                var report = new LinkReport { IsWireless = m_Route.IsWireless, VideoMegabits = m_Bitrate / 1e6f, Megabits = MeasureSpeed() };
                MeasureStability(report);
                m_Report = report;
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
            {
                if (!m_Stopped)
                    m_Error = "The connection broke during the test.";
            }
            finally
            {
                Close();
                m_Running = false;
            }
        }

        // ---- speed ----

        float MeasureSpeed()
        {
            var blocks = k_MinBlocks;
            for (var attempt = 1;; attempt++)
            {
                var seconds = Transfer(blocks);
                if (seconds >= k_EnoughSeconds || blocks == k_MaxBlocks || attempt == k_Attempts)
                    return blocks * (k_Block * 8f) / seconds / 1e6f;
                blocks = Math.Clamp((int)Math.Min(blocks * k_WantedSeconds / seconds, blocks * 16f), k_MinBlocks, k_MaxBlocks);
            }
        }

        /// <summary>Returns the seconds until the phone had everything, not only until it was on its way.</summary>
        float Transfer(int blocks)
        {
            using var client = Open($"head -c {(long)blocks * k_Block} > /dev/null; echo done");
            var stream = client.GetStream();
            var block = new byte[k_Block];
            var start = EditorClock.NowUs();
            for (var i = 0; i < blocks; i++)
                stream.Write(block, 0, block.Length);
            if (stream.ReadByte() < 0)
                throw new EndOfStreamException();
            return Math.Max(1, EditorClock.NowUs() - start) / 1e6f;
        }

        // ---- stability ----

        void MeasureStability(LinkReport report)
        {
            using var load = Open("cat > /dev/null");
            using var echo = Open("cat");
            new Thread(() => SendLikeVideo(load)) { IsBackground = true, Name = "Mobile Remote link load" }.Start();
            var stream = echo.GetStream();
            var message = new byte[8];
            var answers = new List<float>();
            var start = EditorClock.NowUs();
            while (true)
            {
                var sent = EditorClock.NowUs();
                var left = m_Seconds - (sent - start) / 1e6f;
                if (left <= 0)
                    break;
                m_Progress = $"Watching for stalls, {Math.Ceiling(left):0} s…";
                stream.Write(message, 0, message.Length);
                for (var read = 0; read < message.Length;)
                {
                    var n = stream.Read(message, read, message.Length - read);
                    if (n <= 0)
                        throw new EndOfStreamException();
                    read += n;
                }
                answers.Add((EditorClock.NowUs() - sent) / 1000f);
                Thread.Sleep(k_EchoEveryMs);
            }
            answers.Sort();
            report.TypicalMs = answers[answers.Count / 2];
            report.LongestMs = answers[answers.Count - 1];
            report.Stalls = answers.FindAll(ms => ms > k_StallMs).Count;
        }

        /// <summary>Sends as much as the video in the same rhythm, until the connection is closed.</summary>
        void SendLikeVideo(TcpClient client)
        {
            try
            {
                var stream = client.GetStream();
                var frame = new byte[Math.Max(1, m_Bitrate / 8 / m_Fps)];
                var next = EditorClock.NowUs();
                while (!m_Stopped)
                {
                    stream.Write(frame, 0, frame.Length);
                    // Frames that are late are left out, like those of the video.
                    next = Math.Max(next + 1_000_000 / m_Fps, EditorClock.NowUs() - 1_000_000 / m_Fps);
                    var waitMs = (int)((next - EditorClock.NowUs()) / 1000);
                    if (waitMs > 0)
                        Thread.Sleep(waitMs);
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
                // The test is over, or its other half notices the same.
            }
        }

        // ---- connections ----

        TcpClient Open(string command)
        {
            var client = m_Adb.OpenShell(m_Route.Serial, command, k_TimeoutMs);
            lock (m_Clients)
                m_Clients.Add(client);
            if (!m_Stopped)
                return client;
            client.Dispose();
            throw new ObjectDisposedException(nameof(LinkTest));
        }

        void Close()
        {
            lock (m_Clients)
                foreach (var client in m_Clients)
                    client.Dispose();
        }

        /// <summary>Stops it at once. Call from any thread.</summary>
        public void Dispose()
        {
            m_Stopped = true;
            Close();
        }
    }
}
