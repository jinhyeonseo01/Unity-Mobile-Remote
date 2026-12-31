using System.Collections.Generic;
using System.Threading;
using Clerin.UnityRemote.PlayMode;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Clerin.UnityRemote
{
    enum RemoteStatus { AdbMissing, NoPhone, Unauthorized, AppMissing, Incompatible, OpenApp, Connected, Streaming }

    /// <summary>
    /// Owns everything about the connected phone. Starts with the editor, stops for script reloads,
    /// and turns received data into game input and frames into video while the game plays.
    /// </summary>
    [InitializeOnLoad]
    static class RemoteHost
    {
        const string k_PortKey = "Clerin.UnityRemote.Port";
        /// <summary>Set in SessionState to leave USB phones alone, for tests that act as the phone.</summary>
        internal const string NoPhoneKey = "Clerin.UnityRemote.NoPhone";
        const long k_SilenceUs = 3_000_000;
        const int k_HeartbeatMs = 250;
        const long k_TunnelCheckUs = 3_000_000;

        static RemoteServer s_Server;
        static PhoneLink s_Phone;
        static ClockSync s_Clock = new ClockSync();
        static RemoteInput s_Input;
        static VideoStream s_Video;

        // Written by connection threads, read on the main thread.
        static readonly object s_Lock = new object();
        static Connection s_Control;
        static ulong s_ClientId;
        static Connection s_PendingVideo;
        static DeviceInfo s_Device;
        static bool s_DeviceChanged;
        static bool s_StateDirty;
        static long s_LastHeardUs;
        static ManualResetEventSlim s_VideoAttached = new ManualResetEventSlim();

        static Heartbeat s_Heartbeat;
        static long s_LastUpdateUs;
        static int s_CapturedFrame;
        static int s_SeenFrame;
        static RemotePlayState s_SentState;
        static RemoteOrientation s_SentOrientation;
        static uint s_SentSensors;

        static RemoteHost()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || Application.isBatchMode)
                return;
            AssemblyReloadEvents.beforeAssemblyReload += () => Stop(false);
            EditorApplication.quitting += () => Stop(true);
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Update;
            EditorApplication.delayCall += Start;
        }

        public static DeviceInfo Device => s_Device;
        public static VideoStream Video => s_Video;
        public static PhoneLink Phone => s_Phone;
        public static bool IsConnected => s_Control != null;
        public static int Port => s_Server?.Port ?? 0;
        public static string IncompatibleReason => s_Server?.Incompatible;

        public static RemoteStatus Status
        {
            get
            {
                if (IsConnected)
                    return s_Video != null && EditorApplication.isPlaying ? RemoteStatus.Streaming : RemoteStatus.Connected;
                if (s_Phone == null)
                    return RemoteStatus.NoPhone;
                if (s_Phone.Status == PhoneStatus.Ready && s_Server?.Incompatible != null)
                    return RemoteStatus.Incompatible;
                return s_Phone.Status switch
                {
                    PhoneStatus.AdbMissing => RemoteStatus.AdbMissing,
                    PhoneStatus.Unauthorized => RemoteStatus.Unauthorized,
                    PhoneStatus.AppMissing => RemoteStatus.AppMissing,
                    PhoneStatus.Ready => RemoteStatus.OpenApp,
                    _ => RemoteStatus.NoPhone,
                };
            }
        }

        static void Start()
        {
            if (s_Server != null)
                return;
            var version = PackageInfo.FindForAssembly(typeof(RemoteHost).Assembly)?.version ?? "";
            s_Server = new RemoteServer(SessionState.GetInt(k_PortKey, 0), version, PlayerSettings.productName) { Connected = Serve };
            SessionState.SetInt(k_PortKey, s_Server.Port);
            if (!SessionState.GetBool(NoPhoneKey, false))
                s_Phone = new PhoneLink(s_Server.Port);
            s_LastUpdateUs = ClockSync.NowUs();
            s_Heartbeat = new Heartbeat();
            OnPlayModeChanged(EditorApplication.isPlaying ? PlayModeStateChange.EnteredPlayMode : PlayModeStateChange.EnteredEditMode);
        }

        static void Stop(bool closeTunnel)
        {
            EndPlay();
            s_Heartbeat?.Dispose();
            s_Heartbeat = null;
            s_Server?.Dispose();
            s_Server = null;
            s_Phone?.Dispose(closeTunnel);
            s_Phone = null;
        }

        // ---- connection threads ----

        /// <summary>
        /// Keeps the connection alive while the main thread is busy, for example during a long garbage
        /// collection or asset import, and tells the phone for how long the game has not moved.
        /// </summary>
        sealed class Heartbeat : System.IDisposable
        {
            readonly ManualResetEventSlim m_Stop = new ManualResetEventSlim();

            public Heartbeat() => new Thread(Run) { IsBackground = true, Name = "Unity Remote heartbeat" }.Start();

            void Run()
            {
                var message = new WireWriter();
                var last = ClockSync.NowUs();
                var nextTunnel = last + k_TunnelCheckUs;
                while (!m_Stop.Wait(k_HeartbeatMs))
                {
                    var now = ClockSync.NowUs();
                    // A breakpoint stops this thread as well; the phone was not silent, we were not listening.
                    if (now - last > 4 * k_HeartbeatMs * 1000)
                        Interlocked.Exchange(ref s_LastHeardUs, now);
                    last = now;
                    var control = s_Control;
                    if (control == null)
                    {
                        // Unity's Android tools or another editor may have removed the tunnel.
                        if (now >= nextTunnel)
                        {
                            s_Phone?.OpenTunnel();
                            nextTunnel = ClockSync.NowUs() + k_TunnelCheckUs;
                        }
                        continue;
                    }
                    nextTunnel = now + k_TunnelCheckUs;
                    if (now - Interlocked.Read(ref s_LastHeardUs) > k_SilenceUs)
                        control.Dispose();
                    var stalledMs = (uint)((now - Interlocked.Read(ref s_LastUpdateUs)) / 1000);
                    control.Send(message.Begin(MessageType.Ping).I64(ClockSync.NowUs()).U32(stalledMs).End());
                }
            }

            public void Dispose() => m_Stop.Set();
        }

        static void Serve(RemoteServer.Client client)
        {
            if (client.Hello.Role == SocketRole.Control)
                ServeControl(client);
            else
                ServeVideo(client);
        }

        static void ServeControl(RemoteServer.Client client)
        {
            var connection = client.Connection;
            lock (s_Lock)
            {
                s_Control?.Dispose();
                s_Control = connection;
                s_ClientId = client.Hello.ClientId;
                s_Clock = new ClockSync();
                s_Device = null;
                s_StateDirty = true;
                s_LastHeardUs = ClockSync.NowUs();
                s_Input?.ConnectionChanged(s_Clock);
            }
            var touches = new List<RemoteTouch>();
            try
            {
                while (true)
                {
                    var payload = new WireReader(connection.Read(out var type));
                    var now = ClockSync.NowUs();
                    Interlocked.Exchange(ref s_LastHeardUs, now);
                    switch (type)
                    {
                        case MessageType.Pong:
                            s_Clock.Add(payload.I64(), payload.I64(), now);
                            break;
                        case MessageType.DeviceInfo:
                            lock (s_Lock)
                            {
                                s_Device = DeviceInfo.Read(payload);
                                s_DeviceChanged = true;
                            }
                            break;
                        case MessageType.Touch:
                            TouchQueue.Read(payload, touches);
                            lock (s_Lock)
                            {
                                // Nothing may follow the cancel that ended this connection's touches.
                                if (s_Control != connection)
                                    return;
                                foreach (var touch in touches)
                                    s_Input?.Enqueue(touch);
                            }
                            break;
                        case MessageType.Sensor:
                            s_Input?.Enqueue(SensorSample.Read(payload));
                            break;
                    }
                }
            }
            finally
            {
                lock (s_Lock)
                {
                    if (s_Control == connection)
                    {
                        s_Control = null;
                        s_DeviceChanged = true;
                        s_Input?.ConnectionChanged(s_Clock);
                    }
                }
            }
        }

        static void ServeVideo(RemoteServer.Client client)
        {
            lock (s_Lock)
            {
                if (s_Control == null || s_ClientId != client.Hello.ClientId)
                    return;
                s_PendingVideo?.Dispose();
                s_PendingVideo = client.Connection;
            }
            // The main thread creates the stream; reading starts once it exists.
            while (client.Connection.IsOpen)
            {
                var video = s_Video;
                if (video != null && video.Owns(client.Connection))
                {
                    video.ReadLoop();
                    return;
                }
                s_VideoAttached.Wait(100);
            }
        }

        // ---- main thread ----

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            switch (change)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    FrameHook.FrameRendered += OnFrameRendered;
                    FrameHook.Install();
                    s_DeviceChanged = true;
                    // Another editor may have taken over the phone's tunnel meanwhile.
                    if (!IsConnected && s_Phone != null)
                        ThreadPool.QueueUserWorkItem(_ => s_Phone?.OpenTunnel());
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    EndPlay();
                    break;
            }
        }

        static void EndPlay()
        {
            FrameHook.FrameRendered -= OnFrameRendered;
            FrameHook.Uninstall();
            CloseInput();
            CloseVideo();
        }

        // Forget the object before disposing it: an exception must not repeat on every editor update.
        static void CloseInput()
        {
            var input = s_Input;
            s_Input = null;
            input?.Dispose();
        }

        static void CloseVideo()
        {
            var video = s_Video;
            s_Video = null;
            video?.Dispose();
            s_VideoAttached.Reset();
        }

        static void Update()
        {
            Interlocked.Exchange(ref s_LastUpdateUs, ClockSync.NowUs());
            var control = s_Control;
            if (control != null)
                SendState(control);
            UpdatePlaying();
        }

        static void UpdatePlaying()
        {
            if (!EditorApplication.isPlaying)
                return;
            var connected = s_Control != null;
            if (connected && s_Input == null)
                s_Input = new RemoteInput(s_Clock);
            else if (!connected && s_Input != null && s_Input.CanClose)
                CloseInput();
            if (s_Video != null && !s_Video.IsOpen)
                CloseVideo();

            Connection pending;
            DeviceInfo device = null;
            lock (s_Lock)
            {
                pending = s_PendingVideo;
                s_PendingVideo = null;
                if (s_DeviceChanged)
                    device = s_Device;
                s_DeviceChanged = false;
            }
            if (pending != null)
            {
                CloseVideo();
                s_Video = new VideoStream(pending, s_Clock, RemoteSettings.MaxBitrate);
                s_VideoAttached.Set();
            }
            if (device != null && RemoteSettings.MatchResolution)
                PlayModeWindow.SetCustomRenderingResolution((uint)device.Width, (uint)device.Height, "Unity Remote");
            if (EditorApplication.isPaused)
                CaptureStep();
        }

        static void SendState(Connection control)
        {
            var state = !EditorApplication.isPlaying ? RemotePlayState.Editing
                : EditorApplication.isPaused ? RemotePlayState.Paused : RemotePlayState.Playing;
            var orientation = PlayerSettings.defaultInterfaceOrientation switch
            {
                UIOrientation.Portrait or UIOrientation.PortraitUpsideDown => RemoteOrientation.Portrait,
                UIOrientation.LandscapeLeft or UIOrientation.LandscapeRight => RemoteOrientation.Landscape,
                _ => AutoOrientation(),
            };
            var sensors = s_Input?.EnabledSensors ?? 0;
            if (s_StateDirty || state != s_SentState || orientation != s_SentOrientation)
                control.Send(new WireWriter().Begin(MessageType.State).U8((byte)state).U8((byte)orientation)
                    .Str(PlayerSettings.productName).Str(s_Video?.Error).End());
            if (s_StateDirty || sensors != s_SentSensors)
                control.Send(new WireWriter().Begin(MessageType.SensorRequest).U32(sensors).End());
            s_StateDirty = false;
            s_SentState = state;
            s_SentOrientation = orientation;
            s_SentSensors = sensors;
        }

        static RemoteOrientation AutoOrientation()
        {
            var portrait = PlayerSettings.allowedAutorotateToPortrait || PlayerSettings.allowedAutorotateToPortraitUpsideDown;
            var landscape = PlayerSettings.allowedAutorotateToLandscapeLeft || PlayerSettings.allowedAutorotateToLandscapeRight;
            return portrait == landscape ? RemoteOrientation.Any : portrait ? RemoteOrientation.Portrait : RemoteOrientation.Landscape;
        }

        // One update after the step, so the view has certainly been drawn.
        static void CaptureStep()
        {
            var frame = Time.frameCount;
            if (frame == s_SeenFrame && frame != s_CapturedFrame && s_Video != null)
            {
                s_CapturedFrame = frame;
                s_Video.CaptureStep();
            }
            s_SeenFrame = frame;
        }

        static void OnFrameRendered()
        {
            s_CapturedFrame = Time.frameCount;
            s_Input?.FrameRendered();
            s_Video?.Capture();
        }
    }
}
