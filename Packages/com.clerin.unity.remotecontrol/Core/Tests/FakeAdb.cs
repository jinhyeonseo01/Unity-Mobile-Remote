using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>A stand-in for the adb server, with phones that can be plugged in and go silent. Knows just the requests that the editor makes.</summary>
    sealed class FakeAdb : IDisposable
    {
        sealed class Line
        {
            public string Serial, Phone, State;
            public int Connection;
            public volatile bool Silent;
        }

        readonly TcpListener m_Listener = new TcpListener(IPAddress.Loopback, 0);
        readonly List<Line> m_Lines = new List<Line>();
        // All connections to a phone see the same list, but only one carries each tunnel.
        readonly Dictionary<string, (string Serial, int Port)> m_Tunnels = new Dictionary<string, (string, int)>();
        readonly List<TcpClient> m_Clients = new List<TcpClient>();
        readonly List<Stream> m_Trackers = new List<Stream>();
        readonly List<string> m_Announced = new List<string>();
        int m_Connections;
        volatile bool m_Stopped;

        public volatile bool WirelessDebugging = true, Refuses, Hangs;
        public volatile int ApiLevel = 34, NetworkRequests;
        /// <summary>Version of the installed app, or null.</summary>
        public volatile string App = "1.0";

        public FakeAdb()
        {
            m_Listener.Start();
            Port = ((IPEndPoint)m_Listener.LocalEndpoint).Port;
            new Thread(Accept) { IsBackground = true }.Start();
        }

        public int Port { get; }

        public static string NetworkName(string phone) => $"adb-{phone}-x1._adb-tls-connect._tcp";

        public void Announce(string phone)
        {
            lock (m_Lines)
                m_Announced.Add(phone);
        }

        string Connect(string name)
        {
            lock (m_Lines)
                if (m_Lines.Exists(l => l.Serial == name))
                    return "already connected to " + name;
            if (Refuses)
                return "failed to connect to " + name;
            Plug(name, name.Split('-')[1]);
            return "connected to " + name;
        }

        public void Plug(string serial, string phone, string state = "device") => Change(() =>
            m_Lines.Add(new Line { Serial = serial, Phone = phone, State = state, Connection = ++m_Connections }));

        public void Unplug(string serial) => Change(() =>
        {
            // Like adbd, which closes the tunnels of a connection that ends.
            var phone = m_Lines.Find(l => l.Serial == serial).Phone;
            if (TunnelSerial(phone) == serial)
                m_Tunnels.Remove(phone);
            m_Lines.RemoveAll(l => l.Serial == serial);
        });

        public void Silence(string serial, bool silent)
        {
            lock (m_Lines)
                m_Lines.Find(l => l.Serial == serial).Silent = silent;
        }

        public int Tunnel(string phone)
        {
            lock (m_Lines)
                return m_Tunnels.TryGetValue(phone, out var tunnel) ? tunnel.Port : 0;
        }

        public string TunnelSerial(string phone)
        {
            lock (m_Lines)
                return m_Tunnels.TryGetValue(phone, out var tunnel) ? tunnel.Serial : null;
        }

        public void SetTunnel(string phone, int port, string serial = null)
        {
            lock (m_Lines)
                m_Tunnels[phone] = (serial ?? phone, port);
        }

        void Change(Action change)
        {
            lock (m_Lines)
            {
                change();
                foreach (var tracker in m_Trackers)
                    WriteList(tracker);
            }
        }

        void WriteList(Stream stream) => Text(stream, string.Concat(m_Lines.Select(l =>
            $"{l.Serial,-22} {l.State} product:p model:Phone_{l.Phone} device:d transport_id:{l.Connection}\n")));

        static void Text(Stream stream, string text) => stream.Write(Encoding.ASCII.GetBytes(text.Length.ToString("x4") + text));
        static void Okay(Stream stream) => stream.Write(Encoding.ASCII.GetBytes("OKAY"));

        static string Request(Stream stream)
        {
            string Read(int count)
            {
                var data = new byte[count];
                for (var read = 0; read < count;)
                {
                    var n = stream.Read(data, read, count - read);
                    if (n <= 0)
                        throw new EndOfStreamException();
                    read += n;
                }
                return Encoding.ASCII.GetString(data);
            }
            return Read(Convert.ToInt32(Read(4), 16));
        }

        void Accept()
        {
            try
            {
                while (true)
                {
                    var client = m_Listener.AcceptTcpClient();
                    lock (m_Clients)
                        m_Clients.Add(client);
                    new Thread(() => Serve(client)) { IsBackground = true }.Start();
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }

        void Serve(TcpClient client)
        {
            try
            {
                using var _ = client;
                var stream = client.GetStream();
                var request = Request(stream);
                if (request.StartsWith("host:track-devices"))
                {
                    lock (m_Lines)
                    {
                        Okay(stream);
                        WriteList(stream);
                        m_Trackers.Add(stream);
                    }
                    stream.ReadByte();
                    lock (m_Lines)
                        m_Trackers.Remove(stream);
                    return;
                }
                if (request == "host:reconnect-offline")
                {
                    Change(() => m_Lines.ForEach(l => l.State = l.State == "offline" ? "device" : l.State));
                    Okay(stream);
                    Text(stream, "reconnecting");
                    return;
                }
                if (request.StartsWith("host:mdns") || request.StartsWith("host:connect:") || request.StartsWith("host:disconnect:"))
                {
                    Interlocked.Increment(ref NetworkRequests);
                    Okay(stream);
                    var name = request.Substring(request.IndexOf(':', 5) + 1);
                    if (request.StartsWith("host:connect:"))
                    {
                        while (Hangs && !m_Stopped)
                            Thread.Sleep(20);
                        Text(stream, Connect(name));
                    }
                    else if (request.StartsWith("host:disconnect:"))
                    {
                        Unplug(name);
                        Text(stream, "disconnected " + name);
                    }
                    else
                        lock (m_Lines)
                            Text(stream, string.Concat(m_Announced.Select(p => $"adb-{p}-x1\t_adb-tls-connect._tcp\t192.168.0.7:40001\nadb-{p}\t_adb._tcp\t192.168.0.7:5555\n")));
                    return;
                }
                Line line;
                lock (m_Lines)
                    line = m_Lines.Find(l => "host:transport:" + l.Serial == request);
                if (line == null)
                {
                    stream.Write(Encoding.ASCII.GetBytes("FAIL"));
                    Text(stream, "device not found");
                    return;
                }
                Okay(stream);
                request = Request(stream);
                while (line.Silent && !m_Stopped)
                    Thread.Sleep(20);
                if (request.StartsWith("exec:cat") || request.StartsWith("exec:head"))
                {
                    Okay(stream);
                    Swallow(stream, request);
                    return;
                }
                lock (m_Lines)
                {
                    Okay(stream);
                    if (request.StartsWith("reverse:forward:"))
                    {
                        SetTunnel(line.Phone, int.Parse(request.Substring(request.LastIndexOf(':') + 1)), line.Serial);
                        Okay(stream);
                    }
                    else if (request.StartsWith("reverse:killforward:"))
                    {
                        m_Tunnels.Remove(line.Phone);
                        Okay(stream);
                    }
                    else if (request == "reverse:list-forward")
                    {
                        var serial = TunnelSerial(line.Phone);
                        var transport = serial == line.Phone ? "UsbFfs" : "host-25";
                        Text(stream, serial == null ? "" : $"{transport} {Wire.DeviceSocket} tcp:{Tunnel(line.Phone)}\n");
                    }
                    else if (request.Contains("ro.serialno"))
                        stream.Write(Encoding.ASCII.GetBytes(line.Phone + "\n"));
                    else if (request.Contains("ro.build.version.sdk"))
                        stream.Write(Encoding.ASCII.GetBytes($"{ApiLevel}\n{(WirelessDebugging ? 1 : 0)}\n"));
                    else if (request.Contains("dumpsys"))
                        stream.Write(Encoding.ASCII.GetBytes($"    versionName={App}\n"));
                    else if (request.Contains("pm path"))
                        stream.Write(Encoding.ASCII.GetBytes(App == null ? "" : $"package:/data/app/{App}/base.apk\n"));
                    else if (request.Contains("sha256sum"))
                        stream.Write(Encoding.ASCII.GetBytes("abc  /base.apk\n"));
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }

        /// <summary>The phone's head and cat, as the test of the connection uses them.</summary>
        static void Swallow(Stream stream, string request)
        {
            var left = request.StartsWith("exec:head") ? long.Parse(request.Split(' ')[2]) : long.MaxValue;
            var data = new byte[64 * 1024];
            while (left > 0)
            {
                var n = stream.Read(data, 0, (int)Math.Min(left, data.Length));
                if (n <= 0)
                    return;
                left -= n;
                if (request == "exec:cat")
                    stream.Write(data, 0, n);
            }
            stream.Write(Encoding.ASCII.GetBytes("done\n"));
        }

        public void Dispose()
        {
            m_Stopped = true;
            m_Listener.Stop();
            lock (m_Clients)
                foreach (var client in m_Clients)
                    client.Dispose();
        }
    }
}
