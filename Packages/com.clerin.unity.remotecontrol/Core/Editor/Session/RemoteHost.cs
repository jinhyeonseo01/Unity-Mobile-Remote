using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unity.Multiplayer.PlayMode;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Clerin.UnityRemote
{
    enum RemoteStatus { AdbMissing, NoPhone, Unauthorized, AppMissing, AppOutdated, PackageOutdated, InOtherEditor, OpenApp, Connected, Streaming }

    /// <summary>
    /// Starts everything with the editor, stops it for script reloads, and brings the connected phone and the
    /// running game together. The work itself is done by the classes it holds.
    /// </summary>
    [NoAutoStaticsCleanup]
    [InitializeOnLoad]
    static class RemoteHost
    {
        const string k_PortKey = "Clerin.UnityRemote.Port";
        /// <summary>Set in SessionState to leave phones alone, for tests that act as the phone on <see cref="Port"/>.</summary>
        const string k_NoPhoneKey = "Clerin.UnityRemote.NoPhone";
        /// <summary>The phone in use, so that it stays the same one after a script reload.</summary>
        const string k_PhoneKey = "Clerin.UnityRemote.Phone";

        // Exist as long as the editor's scripts.
        static RemoteServer s_Server;
        static PhoneLink s_Phone;
        static WifiLink s_Wifi;
        static Heartbeat s_Heartbeat;
        static AppFile s_App;
        static Task s_Install;
        static volatile string s_InstallError;
        static readonly PlayInput s_Input = new PlayInput();
        static PlayWatch s_Play;
        static LinkTest s_Test;

        // Exists as long as the connection. Changed by the connections' threads, under the lock.
        static readonly object s_SessionLock = new object();
        static volatile PhoneSession s_Session;

        // Exist as long as the game plays; the streams only with a phone.
        static GameFrames s_Frames;
        static FrameEnd s_FrameEnd;
        static volatile VideoStream s_Video;
        static volatile SoundStream s_Sound;

        static RemoteHost()
        {
            // Virtual players of Multiplayer Play Mode are editors too; the phone belongs to the main one.
            if (AssetDatabase.IsAssetImportWorkerProcess() || Application.isBatchMode || !CurrentPlayer.IsMainEditor)
                return;
            AssemblyReloadEvents.beforeAssemblyReload += () => Stop(false);
            EditorApplication.quitting += () => Stop(true);
            EditorApplication.playModeStateChanged += _ => FollowPlay();
            EditorApplication.update += Update;
            EditorApplication.delayCall += Start;
        }

        /// <summary>The connected phone, or null.</summary>
        public static DeviceInfo Device => s_Session?.Device;

        /// <summary>What the connected phone last said about its settings, or null.</summary>
        public static PhoneEnvironment Environment => s_Session?.Environment;

        /// <summary>Where the app connects to, or 0.</summary>
        public static int Port => s_Server?.Port ?? 0;

        /// <summary>The adb side: which phones there are, and whether the current one has the app. Null before the first update.</summary>
        public static PhoneLink Phone => s_Phone;

        /// <summary>Connects to phones over Wi-Fi. Null before the first update and without adb.</summary>
        public static WifiLink Wifi => s_Wifi;

        /// <summary>Null unless the game plays on a phone.</summary>
        public static VideoStream Video => s_Video;

        /// <summary>Null unless the phone plays the game's sound.</summary>
        public static SoundStream Sound => s_Sound;

        /// <summary>Why the app on the phone should be updated although it still works, or null.</summary>
        public static string AppUpdateReason => s_App?.UpdateReason(s_Phone?.AppVersion, s_Phone?.AppHash);

        public static bool Installing => s_Install is { IsCompleted: false };

        /// <summary>Why the app could not be installed the last time, or null.</summary>
        public static string InstallError => s_InstallError;

        /// <summary>The last test of the connection, running or done, or null.</summary>
        public static LinkTest Test => s_Test;

        /// <summary>How fast the game itself renders; 0 when unknown.</summary>
        public static float GameFps => s_Frames?.Fps ?? 0;

        /// <summary>Another tab covers the game that plays on the phone, so Unity does not render it.</summary>
        public static bool ViewHidden => s_Session != null && s_Frames is { IsHidden: true };

        public static RemoteStatus Status
        {
            get
            {
                if (s_Session != null)
                    return s_Video != null ? RemoteStatus.Streaming : RemoteStatus.Connected;
                return s_Phone?.Status switch
                {
                    PhoneStatus.AdbMissing => RemoteStatus.AdbMissing,
                    PhoneStatus.Unauthorized => RemoteStatus.Unauthorized,
                    PhoneStatus.AppMissing => RemoteStatus.AppMissing,
                    PhoneStatus.InOtherEditor => RemoteStatus.InOtherEditor,
                    PhoneStatus.Ready => s_Server.LastGreeting switch
                    {
                        HelloResult.AppOutdated => RemoteStatus.AppOutdated,
                        HelloResult.EditorOutdated => RemoteStatus.PackageOutdated,
                        _ => RemoteStatus.OpenApp,
                    },
                    _ => RemoteStatus.NoPhone,
                };
            }
        }

        static void Start()
        {
            if (s_Server != null)
                return;
            var package = PackageInfo.FindForAssembly(typeof(RemoteHost).Assembly);
            s_App = new AppFile(Path.Combine(package.resolvedPath, "Companion~"), Path.GetFullPath("Library/UnityRemote"), package.version);
            s_Server = new RemoteServer(SessionState.GetInt(k_PortKey, 0), package.version, PlayerSettings.productName, Serve);
            SessionState.SetInt(k_PortKey, s_Server.Port);
            if (!SessionState.GetBool(k_NoPhoneKey, false))
            {
                var adb = new AdbClient();
                var phone = s_Phone = new PhoneLink(adb, AdbClient.FindExecutable(), s_Server.Port, RemoteSettings.Phone,
                    SessionState.GetString(k_PhoneKey, null), () => s_Session != null, PhoneMoved);
                if (phone.Status != PhoneStatus.AdbMissing)
                    s_Wifi = new WifiLink(adb, () => phone.Routes, RemoteSettings.WifiPhones);
            }
            s_Heartbeat = new Heartbeat(() => s_Session);
            s_Play = new PlayWatch(BeginPlay, EndPlay, PhoneView.Restore);
            FollowPlay();
        }

        /// <summary>Installs or updates the app on the phone in the background and opens it.</summary>
        public static void InstallApp()
        {
            if (Installing || s_Phone is not { } phone)
                return;
            var app = s_App;
            s_InstallError = null;
            s_Install = Task.Run(() =>
            {
                try
                {
                    if (!phone.InstallApp(app.Get(), out var error))
                        s_InstallError = error;
                }
                catch (IOException e)
                {
                    s_InstallError = e.Message;
                }
            });
        }

        /// <summary>Looks for phones again now.</summary>
        public static void RefreshDevices()
        {
            if (s_Phone is { } phone)
                Task.Run(phone.RefreshDevices);
            s_Wifi?.RefreshDevices();
        }

        /// <summary>Measures whether the way to the phone is good enough for the chosen video. Not while a game plays on it.</summary>
        public static void StartTest()
        {
            StopTest();
            if (s_Frames != null)
                return;
            var video = RemoteSettings.VideoFor(Device);
            // Without the app nobody knows the display; this is a large one.
            var size = video.EncodeSize(Device?.Width ?? 1440, Device?.Height ?? 3120);
            s_Test = s_Phone?.StartTest(video.MaxBitrate(size), video.Fps);
        }

        public static void StopTest()
        {
            s_Test?.Dispose();
            s_Test = null;
        }

        /// <summary>Plays on another phone from now on, and prefers it in the future.</summary>
        public static void ChoosePhone(string id)
        {
            StopTest();
            RemoteSettings.Phone = id;
            s_InstallError = null;
            s_Phone?.Choose(id);
        }

        /// <summary>Connects to this phone over Wi-Fi from now on, whenever it is not on a cable, or no longer.</summary>
        public static void UseWifi(string id, bool use)
        {
            RemoteSettings.WifiPhones = RemoteSettings.WifiPhones.Where(p => p != id).Concat(use ? new[] { id } : Array.Empty<string>()).ToArray();
            s_Wifi?.Use(id, use);
        }

        static void Stop(bool closeTunnel)
        {
            s_Play?.End();
            s_Play = null;
            StopTest();
            s_Heartbeat?.Dispose();
            s_Heartbeat = null;
            s_Server?.Dispose();
            s_Server = null;
            s_Wifi?.Dispose();
            s_Wifi = null;
            if (s_Phone != null)
                SessionState.SetString(k_PhoneKey, s_Phone.Id ?? "");
            s_Phone?.Dispose(closeTunnel);
            s_Phone = null;
        }

        // ---- other threads ----

        /// <summary>The app comes back by itself within a second, from the phone and over the connection used now.</summary>
        static void PhoneMoved()
        {
            if (s_Server is { } server)
                server.LastGreeting = HelloResult.Ok;
            s_Session?.Dispose();
        }

        static void Serve(Connection connection, HelloMessage hello)
        {
            switch (hello.Role)
            {
                case SocketRole.Control:
                    ServeControl(connection, hello.ClientId);
                    break;
                case SocketRole.Video:
                    ServeVideo(connection, hello.ClientId);
                    break;
                case SocketRole.Sound:
                    ServeSound(connection, hello.ClientId);
                    break;
                case SocketRole.TakePhone:
                    PhoneMoved();
                    break;
            }
        }

        static void ServeControl(Connection connection, ulong clientId)
        {
            var session = new PhoneSession(connection, clientId, s_Input);
            lock (s_SessionLock)
            {
                s_Session?.Dispose();
                s_Session = session;
                s_Input.Follow(session);
                AppSwitch.PhoneLeft = false;
            }
            // It may have been installed without this editor.
            if (s_Phone is { } phone)
                Task.Run(phone.RefreshApp);
            try
            {
                session.Run();
            }
            finally
            {
                session.Dispose();
                lock (s_SessionLock)
                {
                    if (s_Session == session)
                    {
                        s_Session = null;
                        s_Input.Follow(null);
                    }
                }
                // Another editor may have taken the phone, or the user removed the app.
                s_Phone?.Check();
            }
        }

        static void ServeVideo(Connection connection, ulong clientId)
        {
            var session = s_Session;
            if (session == null || session.ClientId != clientId)
                return;
            session.AttachVideo(connection);
            while (true)
            {
                var payload = new WireReader(connection.Read(out var type));
                // The main thread makes the stream when the game plays.
                if (s_Video is { } video && video.Owns(connection))
                    video.Receive(type, payload);
            }
        }

        static void ServeSound(Connection connection, ulong clientId)
        {
            var session = s_Session;
            if (session == null || session.ClientId != clientId)
                return;
            session.AttachSound(connection);
            while (true)
            {
                var payload = new WireReader(connection.Read(out var type));
                if (s_Sound is { } sound && sound.Owns(connection))
                    sound.Receive(type, payload);
            }
        }

        // ---- main thread ----

        static void FollowPlay() => s_Play?.Update(EditorApplication.isPlaying, EditorApplication.isPlayingOrWillChangePlaymode);

        static void BeginPlay()
        {
            // It would take the picture's place on the way to the phone.
            StopTest();
            s_Frames = new GameFrames();
            AppSwitch.Reset();
            s_FrameEnd = new FrameEnd(OnFrameRendered);
            // Unity's Android tools may have removed the phone's tunnel meanwhile.
            s_Phone?.Check();
        }

        static void EndPlay()
        {
            s_FrameEnd?.Dispose();
            s_FrameEnd = null;
            s_Frames = null;
            AppSwitch.Reset();
            s_Input.End(s_Session);
            CloseVideo();
            CloseSound();
        }

        static void CloseVideo()
        {
            // Forget the object before disposing it: an exception must not repeat on every editor update.
            var video = s_Video;
            s_Video = null;
            video?.Dispose();
        }

        static void CloseSound()
        {
            var sound = s_Sound;
            s_Sound = null;
            sound?.Dispose();
        }

        static void Update()
        {
            s_Heartbeat?.EditorUpdated();
            FollowPlay();
            var session = s_Session;
            var step = s_Frames?.TakeStep() ?? false;
            session?.Report(CurrentState(), s_Input.SensorRequest);
            if (s_Frames == null)
                return;
            AppSwitch.Update(session != null);
            s_Input.Update(session);
            UpdateVideo(session);
            UpdateSound(session);
            PhoneView.Update(session?.Device, session?.Environment);
            if (step)
                s_Video?.CaptureStep();
            if (session != null && s_Frames.IsCovered)
                CoveredGameLimit.Wait();
        }

        static GameState CurrentState()
        {
            var play = s_Frames == null ? RemotePlayState.Editing : EditorApplication.isPaused ? RemotePlayState.Paused : RemotePlayState.Playing;
            var flags = PlayerSettings.Android.renderOutsideSafeArea ? 0 : RemoteStateFlags.InsideSafeArea;
            if (PlayerSettings.Android.autoRotationBehavior == AndroidAutoRotationBehavior.Sensor)
                flags |= RemoteStateFlags.IgnoreRotationLock;
            if (ViewHidden)
                flags |= RemoteStateFlags.ViewHidden;
            if (s_Frames != null && RemoteSettings.Sound != RemoteSound.Computer)
                flags |= RemoteStateFlags.Sound;
            return new GameState(play, PhoneView.Orientations, flags, PlayerSettings.productName, s_Video?.Error);
        }

        static void UpdateVideo(PhoneSession session)
        {
            if (s_Video is { IsOpen: false })
                CloseVideo();
            // The phone's display limits the frame rate, so wait for its description.
            if (session?.Device is not { } device)
                return;
            var settings = RemoteSettings.VideoFor(device);
            if (session.Video is { IsOpen: true } connection && !(s_Video?.Owns(connection) ?? false))
            {
                CloseVideo();
                s_Video = new VideoStream(connection, session.Clock, settings, s_Phone?.IsWireless ?? false);
            }
            if (s_Video is { } video)
                video.Settings = settings;
        }

        static void UpdateSound(PhoneSession session)
        {
            var wanted = RemoteSettings.Sound;
            if (s_Sound is { } old && (!old.IsOpen || wanted == RemoteSound.Computer))
                CloseSound();
            if (wanted == RemoteSound.Computer || session == null)
                return;
            // The phone opens this socket when it reads that there is sound.
            if (session.Sound is { IsOpen: true } connection && !(s_Sound?.Owns(connection) ?? false))
            {
                CloseSound();
                s_Sound = new SoundStream(connection, session.Clock);
            }
            s_Sound?.Update(wanted == RemoteSound.Phone);
        }

        static void OnFrameRendered()
        {
            s_Frames.Rendered();
            s_Input.FrameRendered();
            PhoneView.FrameRendered();
            s_Video?.Capture();
        }
    }
}
