using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// The phones that were connected to this PC, one per model and as each last described itself. The Device
    /// Simulator lists them, also while none is connected. Main thread only.
    /// </summary>
    [NoAutoStaticsCleanup]
    static class PhoneProfiles
    {
        const double k_CheckSeconds = 0.25;
        /// <summary>In SessionState: the phone that <see cref="s_Arrival"/> takes for connected, so that it survives a script reload.</summary>
        const string k_ArrivedKey = "Clerin.UnityRemote.Arrived";

        /// <summary>Never changed, only replaced.</summary>
        static IReadOnlyList<DeviceInfo> s_Phones;
        static DeviceInfo s_Connected;
        static string s_ConnectedId;
        static readonly Arrival s_Arrival = new Arrival(SessionState.GetString(k_ArrivedKey, ""));
        static double s_NextCheck;

        public static IReadOnlyList<DeviceInfo> Phones => s_Phones ??= Read(RemoteSettings.Profiles);

        /// <summary>Call on every editor update.</summary>
        /// <param name="connected">The connected phone, or null.</param>
        public static void Update(DeviceInfo connected)
        {
            if (connected != null && connected != s_Connected)
                Add(connected);
            if (connected != s_Connected)
                s_ConnectedId = connected == null ? null : connected.Manufacturer + " " + connected.Model;
            s_Connected = connected;
            var before = s_Arrival.Phone;
            var arrived = s_Arrival.Update(s_ConnectedId, EditorApplication.timeSinceStartup);
            if (s_Arrival.Phone != before)
                SessionState.SetString(k_ArrivedKey, s_Arrival.Phone);
            if (arrived && RemoteSettings.View == RemoteView.DeviceSimulator)
                Introduce(connected);
            if (EditorApplication.timeSinceStartup < s_NextCheck)
                return;
            s_NextCheck = EditorApplication.timeSinceStartup + k_CheckSeconds;
            Show();
        }

        /// <summary>Lists the phones in every open Simulator that does not have them yet.</summary>
        public static void Show()
        {
            if (PhoneView.SimulatorError != null)
                return;
            try
            {
                SimulatorView.SetPhones(Phones);
            }
            catch (Exception e)
            {
                PhoneView.GiveUpSimulator(e);
            }
        }

        /// <summary>
        /// Selects a phone in the open Simulator when it arrives. What the user selects afterwards stays. This comes before
        /// <see cref="PhoneView"/> looks at the selection, so a phone that arrives during Play also stays selected after it.
        /// </summary>
        static void Introduce(DeviceInfo phone)
        {
            Show();
            if (PhoneView.SimulatorError != null)
                return;
            try
            {
                if (SimulatorView.IsOpen)
                    SimulatorView.Select(NameOf(phone));
            }
            catch (Exception e)
            {
                PhoneView.GiveUpSimulator(e);
            }
        }

        /// <summary>Remembers the phone, in place of what it said before.</summary>
        public static void Add(DeviceInfo phone)
        {
            if (!Phones.Any(p => IsSame(p, phone)))
                Change(phones => With(phones, phone));
        }

        public static void Remove(DeviceInfo phone)
        {
            Change(phones => phones.Where(p => !SameModel(p, phone)).ToArray());
            Show();
        }

        static void Change(Func<IReadOnlyList<DeviceInfo>, IReadOnlyList<DeviceInfo>> change)
        {
            // Tests that act as the phone leave no trace.
            var keep = RemoteHost.Phone != null;
            // Another editor may have added one meanwhile.
            s_Phones = change(keep ? Read(RemoteSettings.Profiles) : Phones);
            if (keep)
                RemoteSettings.Profiles = Write(s_Phones);
        }

        /// <summary>How the Simulator calls it. Unity tells devices apart by their names.</summary>
        public static string NameOf(DeviceInfo phone) => NameOf(phone, Phones);

        internal static string NameOf(DeviceInfo phone, IEnumerable<DeviceInfo> all)
        {
            var taken = all.Any(p => p.Model == phone.Model && p.Manufacturer != phone.Manufacturer);
            return $"{(taken ? phone.Manufacturer + " " : "")}{phone.Model} (Mobile Remote)";
        }

        public static bool SameModel(DeviceInfo a, DeviceInfo b) => a != null && b != null && a.Manufacturer == b.Manufacturer && a.Model == b.Model;

        /// <summary>Whether the Simulator would show the same. How the phone is held makes no difference.</summary>
        internal static bool IsSame(DeviceInfo a, DeviceInfo b) =>
            SameModel(a, b) && ScreenGeometry.PortraitSize(a) == ScreenGeometry.PortraitSize(b) && a.Dpi == b.Dpi &&
            a.Cutouts.Length == b.Cutouts.Length && a.CutoutShapes.Length == b.CutoutShapes.Length && a.CornerRadius == b.CornerRadius &&
            a.Os == b.Os && a.MemoryMb == b.MemoryMb && a.Sensors == b.Sensors &&
            a.ProcessorCount == b.ProcessorCount && a.ProcessorMhz == b.ProcessorMhz && a.ProcessorModel == b.ProcessorModel;

        internal static IReadOnlyList<DeviceInfo> With(IReadOnlyList<DeviceInfo> phones, DeviceInfo phone) =>
            phones.Where(p => !SameModel(p, phone)).Append(phone).OrderBy(p => p.Model, StringComparer.Ordinal).ToArray();

        /// <summary>
        /// Tells a phone that arrives from one that only comes back: every script reload ends the connection, and so does
        /// a short loss of the network. The app then connects again by itself.
        /// </summary>
        internal sealed class Arrival
        {
            const double k_GapSeconds = 3;
            /// <summary>After a reload the way to the phone is checked again first.</summary>
            const double k_ReloadSeconds = 15;

            double m_Allowed = k_ReloadSeconds;
            double? m_GoneAt;

            /// <param name="phone">The value of <see cref="Phone"/> before the script reload, or empty.</param>
            public Arrival(string phone) => Phone = phone;

            /// <summary>The phone that counts as connected, or empty.</summary>
            public string Phone { get; private set; }

            /// <summary>Call on every editor update. True once for each phone that arrives.</summary>
            /// <param name="connected">The connected phone, or null.</param>
            /// <param name="now">In seconds.</param>
            public bool Update(string connected, double now)
            {
                if (connected == null)
                {
                    m_GoneAt ??= now + m_Allowed;
                    if (now > m_GoneAt)
                        Phone = "";
                    return false;
                }
                m_GoneAt = null;
                m_Allowed = k_GapSeconds;
                if (Phone == connected)
                    return false;
                Phone = connected;
                return true;
            }
        }

        internal static string Write(IEnumerable<DeviceInfo> phones) => string.Join(",", phones.Select(p => Convert.ToBase64String(p.Message)));

        internal static IReadOnlyList<DeviceInfo> Read(string text)
        {
            var phones = new List<DeviceInfo>();
            foreach (var message in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    phones.Add(DeviceInfo.Read(new WireReader(Convert.FromBase64String(message))));
                }
                catch (Exception e) when (e is FormatException or ProtocolException)
                {
                    // Another version wrote it. The phone is back as soon as it connects.
                }
            }
            return phones;
        }
    }
}
