using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using UnityEditor;

namespace Clerin.UnityRemote
{
    enum AdbDeviceState { Ready, Unauthorized, Offline }

    readonly struct AdbDevice
    {
        public readonly string Serial;
        public readonly string Model;
        public readonly AdbDeviceState State;
        /// <summary>adb's number for this connection; a phone that was plugged in again has a new one.</summary>
        public readonly string Connection;

        public AdbDevice(string serial, string model, AdbDeviceState state, string connection)
        {
            Connection = connection;
            Serial = serial;
            Model = model;
            State = state;
        }
    }

    /// <summary>Talks to the adb server over its local socket, so no process is started per command.</summary>
    sealed class AdbClient
    {
        readonly int m_ServerPort;

        public AdbClient(int serverPort = 5037) => m_ServerPort = serverPort;

        public static string FindExecutable()
        {
            var candidates = new List<string>();
            var android = BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.Android, BuildOptions.None);
            if (!string.IsNullOrEmpty(android))
                candidates.Add(Path.Combine(android, "SDK"));
            candidates.Add(EditorPrefs.GetString("AndroidSdkRoot"));
            candidates.Add(Environment.GetEnvironmentVariable("ANDROID_HOME"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk"));
            foreach (var root in candidates)
            {
                if (string.IsNullOrEmpty(root))
                    continue;
                var path = Path.Combine(root, "platform-tools", "adb.exe");
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        /// <summary>Starts the shared adb server if nothing listens yet.</summary>
        public static void EnsureServer(AdbClient adb, string executable)
        {
            try
            {
                using (adb.Connect()) { }
            }
            catch (SocketException)
            {
                Run(executable, "start-server", 15000, out _);
            }
        }

        public static bool Run(string executable, string arguments, int timeoutMs, out string output)
        {
            var info = new ProcessStartInfo(executable, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(info);
            var text = new StringBuilder();
            void Append(object _, DataReceivedEventArgs e)
            {
                lock (text)
                    text.AppendLine(e.Data);
            }
            process.OutputDataReceived += Append;
            process.ErrorDataReceived += Append;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var exited = process.WaitForExit(timeoutMs);
            if (!exited)
                process.Kill();
            lock (text)
                output = text.ToString().Trim();
            return exited && process.ExitCode == 0;
        }

        TcpClient Connect() => new TcpClient("127.0.0.1", m_ServerPort) { NoDelay = true };

        public TcpClient OpenDeviceTracker()
        {
            var client = Connect();
            try
            {
                Request(client.GetStream(), "host:track-devices-l");
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>Blocks until the device list changes.</summary>
        public static List<AdbDevice> ReadDevices(Stream stream) => ParseDevices(ReadText(stream));

        internal static List<AdbDevice> ParseDevices(string text)
        {
            var devices = new List<AdbDevice>();
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length < 2)
                    continue;
                var state = fields[1] switch
                {
                    "device" => AdbDeviceState.Ready,
                    "unauthorized" or "authorizing" => AdbDeviceState.Unauthorized,
                    _ => AdbDeviceState.Offline,
                };
                string model = "", connection = "";
                foreach (var field in fields)
                {
                    if (field.StartsWith("model:"))
                        model = field.Substring(6).Replace('_', ' ');
                    else if (field.StartsWith("transport_id:"))
                        connection = field.Substring(13);
                }
                devices.Add(new AdbDevice(fields[0], model, state, connection));
            }
            return devices;
        }

        /// <summary>The names under which phones with wireless debugging announce themselves; adb connects to them by name.</summary>
        public List<string> WirelessPhones()
        {
            const string type = "_adb-tls-connect._tcp";
            var names = new List<string>();
            foreach (var line in Ask("host:mdns:services", 1500).Split('\n'))
            {
                var fields = line.Split('\t');
                if (fields.Length > 1 && fields[1].StartsWith(type))
                    names.Add($"{fields[0]}.{type}");
            }
            return names;
        }

        /// <summary>A request to adb itself that is answered with text.</summary>
        /// <param name="opened">Gets the connection, which can be closed on another thread to stop waiting.</param>
        public string Ask(string request, int timeoutMs, Action<TcpClient> opened = null)
        {
            using var client = Connect();
            opened?.Invoke(client);
            client.ReceiveTimeout = client.SendTimeout = timeoutMs;
            Request(client.GetStream(), request);
            return ReadText(client.GetStream());
        }

        public void Reverse(string serial, string deviceSocket, int hostPort)
        {
            using var client = OpenDevice(serial, 3000);
            var stream = client.GetStream();
            Request(stream, $"reverse:forward:{deviceSocket};tcp:{hostPort}");
            Expect(stream);
        }

        /// <summary>The host port (0 without a tunnel) and the connection that carries it, when recognized.</summary>
        public (int Port, bool? IsWireless) FindReverse(string serial, string deviceSocket)
        {
            using var client = OpenDevice(serial, 1000);
            var stream = client.GetStream();
            Request(stream, "reverse:list-forward");
            return ParseReverse(ReadText(stream), deviceSocket);
        }

        internal static (int Port, bool? IsWireless) ParseReverse(string list, string deviceSocket)
        {
            foreach (var line in list.Split('\n'))
            {
                var fields = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length != 3 || fields[1] != deviceSocket || !fields[2].StartsWith("tcp:", StringComparison.Ordinal))
                    continue;
                if (!ushort.TryParse(fields[2].Substring(4), out var port) || port == 0)
                    continue;
                // adbd lists the same tunnels over both connections. Only the first field identifies the transport.
                if (fields[0] == "UsbFfs")
                    return (port, false);
                if (fields[0].StartsWith("host-", StringComparison.Ordinal))
                    return (port, true);
                return (port, null);
            }
            return default;
        }

        /// <summary>Leaves the tunnel alone when it meanwhile leads to another editor.</summary>
        public void RemoveReverse(string serial, string deviceSocket, int hostPort)
        {
            if (FindReverse(serial, deviceSocket).Port != hostPort)
                return;
            using var client = OpenDevice(serial, 1000);
            Request(client.GetStream(), "reverse:killforward:" + deviceSocket);
            Expect(client.GetStream());
        }

        public string Shell(string serial, string command, int timeoutMs = 5000)
        {
            using var client = OpenShell(serial, command, timeoutMs);
            using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
            return reader.ReadToEnd();
        }

        /// <summary>Starts a command on the phone; its input and output are the connection.</summary>
        public TcpClient OpenShell(string serial, string command, int timeoutMs)
        {
            var client = OpenDevice(serial, timeoutMs);
            try
            {
                Request(client.GetStream(), "exec:" + command);
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        TcpClient OpenDevice(string serial, int timeoutMs)
        {
            var client = Connect();
            client.ReceiveTimeout = client.SendTimeout = timeoutMs;
            try
            {
                Request(client.GetStream(), "host:transport:" + serial);
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        static void Request(Stream stream, string service)
        {
            var body = Encoding.UTF8.GetBytes(service);
            var message = new byte[body.Length + 4];
            Encoding.ASCII.GetBytes(body.Length.ToString("x4"), 0, 4, message, 0);
            body.CopyTo(message, 4);
            stream.Write(message, 0, message.Length);
            Expect(stream);
        }

        static void Expect(Stream stream)
        {
            var status = Encoding.ASCII.GetString(ReadExactly(stream, 4));
            if (status == "FAIL")
                throw new IOException("adb: " + ReadText(stream));
            if (status != "OKAY")
                throw new IOException("adb: unexpected answer");
        }

        static string ReadText(Stream stream)
        {
            var length = Convert.ToInt32(Encoding.ASCII.GetString(ReadExactly(stream, 4)), 16);
            return Encoding.UTF8.GetString(ReadExactly(stream, length));
        }

        static byte[] ReadExactly(Stream stream, int count)
        {
            var data = new byte[count];
            for (var read = 0; read < count;)
            {
                var n = stream.Read(data, read, count - read);
                if (n <= 0)
                    throw new EndOfStreamException("adb closed the connection");
                read += n;
            }
            return data;
        }
    }
}
