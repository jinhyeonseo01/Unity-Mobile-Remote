using System.Collections.Generic;
using System.Threading;
using Unity.Multiplayer.PlayMode;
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
        const long k_HiddenUs = 700_000;
        const long k_UnseenUs = 100_000;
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
        static volatile PhoneEnvironment s_Environment;
        static float s_FrameUs;
        static bool s_StateDirty;
        static long s_LastHeardUs;
        static ManualResetEventSlim s_VideoAttached = new ManualResetEventSlim();

        static Heartbeat s_Heartbeat;
        static long s_LastUpdateUs;
        static int s_CapturedFrame;
        static int s_SeenFrame;
        static RemotePlayState s_SentState;
        static RemoteOrientations s_SentOrientations;
        static RemoteStateFlags s_SentFlags;
        static string s_SentError;
        static readonly PhoneKeyboard s_Keyboard = new PhoneKeyboard();
        /// <summary>Set by the connection when the app went to the background.</summary>
        static volatile bool s_AppLeft;
        static long s_LastRenderUs;
        static uint s_SentSensors;

        static RemoteHost()
        {
            // Virtual players of Multiplayer Play Mode are editors too; the phone belongs to the main one.
            if (AssetDatabase.IsAssetImportWorkerProcess() || Application.isBatchMode || !CurrentPlayer.IsMainEditor)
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
                s_AppLeft = false;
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
                        case MessageType.Key:
                            s_Input?.Enqueue((RemoteKey)payload.U8());
                            break;
                        case MessageType.Text:
                            s_Keyboard.Receive(TextInput.Read(payload));
                            break;
                        case MessageType.Environment:
                            s_Environment = PhoneEnvironment.Read(payload);
                            break;
                        case MessageType.AppState:
                            s_AppLeft = payload.U8() != 0;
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
                    s_AppLeft = false;
                    s_FrameUs = 0;
                    // Another editor may have taken over the phone's tunnel meanwhile.
                    if (!IsConnected && s_Phone != null)
                        ThreadPool.QueueUserWorkItem(_ => s_Phone?.OpenTunnel());
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    EndPlay();
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    PhoneView.Restore();
                    break;
            }
        }

        static void EndPlay()
        {
            FrameHook.FrameRendered -= OnFrameRendered;
            FrameHook.Uninstall();
            s_Keyboard.Hide(s_Control);
            AppSwitch.Forget();
            s_AppLeft = false;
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
            else
                ViewHidden = false;
            UpdatePlaying();
            if (control != null && EditorApplication.isPlaying && !EditorApplication.isPaused && UnseenFor(k_UnseenUs))
                CoveredGameLimit.Wait();
        }

        /// <summary>Whether frames pass without a picture because another tab covers the game.</summary>
        static bool UnseenFor(long us) => ClockSync.NowUs() - s_LastRenderUs > us && Time.frameCount - s_CapturedFrame > 5;

        static void UpdatePlaying()
        {
            if (!EditorApplication.isPlaying)
                return;
            var control = s_Control;
            var connected = control != null;
            if (s_AppLeft)
                AppSwitch.Leave();
            else if (connected)
                AppSwitch.Return();
            if (connected && !EditorApplication.isPaused)
                s_Keyboard.Update(control);
            if (s_Input != null && s_Input.HasSensors != RemoteSettings.Sensors && s_Input.CanClose)
                CloseInput();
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
                s_Video = new VideoStream(pending, s_Clock, VideoFor(s_Device));
                s_VideoAttached.Set();
            }
            if (s_Video != null)
                s_Video.Settings = VideoFor(s_Device);
            // The details of the last phone outlive its connection; without a phone the editor stays as it is.
            if (connected && device != null)
                PhoneView.Apply(device);
            PhoneView.Update(s_Environment);
            if (EditorApplication.isPaused)
                CaptureStep();
        }

        /// <summary>Another tab covers the game, so Unity does not render it.</summary>
        public static bool ViewHidden { get; private set; }

        /// <summary>Call after changing how the editor should show the phone.</summary>
        public static void RefreshView() => s_DeviceChanged = true;

        /// <summary>How fast the game itself renders; 0 when unknown.</summary>
        public static float GameFps => s_FrameUs > 0 ? 1_000_000 / s_FrameUs : 0;

        static VideoSettings VideoFor(DeviceInfo device) => device == null ? RemoteSettings.Video : RemoteSettings.Video.LimitTo(device.RefreshRate);

        /// <summary>What the phone last said about its settings.</summary>
        public static PhoneEnvironment Environment => s_Environment;

        static void SendState(Connection control)
        {
            var state = !EditorApplication.isPlaying ? RemotePlayState.Editing
                : EditorApplication.isPaused ? RemotePlayState.Paused : RemotePlayState.Playing;
            var orientations = PhoneView.Orientations;
            var flags = PlayerSettings.Android.renderOutsideSafeArea ? 0 : RemoteStateFlags.InsideSafeArea;
            // Frames that pass without a picture. After a stall or pause the first picture is only a frame away.
            if (state != RemotePlayState.Playing)
                s_LastRenderUs = ClockSync.NowUs();
            else if (UnseenFor(k_HiddenUs))
                flags |= RemoteStateFlags.ViewHidden;
            ViewHidden = (flags & RemoteStateFlags.ViewHidden) != 0;
            var error = s_Video?.Error;
            var sensors = s_Input?.EnabledSensors ?? 0;
            if (s_StateDirty || state != s_SentState || orientations != s_SentOrientations || flags != s_SentFlags || error != s_SentError)
                control.Send(new WireWriter().Begin(MessageType.State).U8((byte)state).U8((byte)orientations).U8((byte)flags)
                    .Str(PlayerSettings.productName).Str(error).End());
            if (s_StateDirty || sensors != s_SentSensors)
                control.Send(new WireWriter().Begin(MessageType.SensorRequest).U32(sensors).End());
            s_StateDirty = false;
            s_SentState = state;
            s_SentOrientations = orientations;
            s_SentFlags = flags;
            s_SentError = error;
            s_SentSensors = sensors;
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
            var now = ClockSync.NowUs();
            var frameUs = (float)(now - s_LastRenderUs);
            // A pause or an import says nothing about the game's speed.
            if (frameUs < 500_000)
                s_FrameUs = s_FrameUs == 0 ? frameUs : Mathf.Lerp(s_FrameUs, frameUs, 0.02f);
            s_LastRenderUs = now;
            s_Input?.FrameRendered();
            PhoneView.FrameRendered();
            s_Video?.Capture();
        }
    }
}
