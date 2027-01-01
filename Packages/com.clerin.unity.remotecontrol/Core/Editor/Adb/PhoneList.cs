using System;
using System.Collections.Generic;
using System.Linq;

namespace Clerin.UnityRemote
{
    /// <summary>One way to a phone: a line of adb's list. The same phone has two when it is plugged in and on Wi-Fi.</summary>
    sealed class PhoneRoute
    {
        /// <summary>One lost answer can be a hiccup of the network.</summary>
        const int k_MissesUntilGone = 2;

        int m_Misses = k_MissesUntilGone;

        public PhoneRoute(AdbDevice device)
        {
            Device = device;
            IsWireless = device.Serial.Contains(':') || device.Serial.Contains("._adb");
        }

        /// <summary>As adb listed it. A phone that was plugged in again has the same serial, but another connection.</summary>
        public AdbDevice Device { get; }
        public string Serial => Device.Serial;
        public bool IsWireless { get; }

        /// <summary>The phone behind it, or null until it answered once.</summary>
        public string PhoneId { get; private set; }

        /// <summary>
        /// Whether the phone itself answers. adb goes on listing a phone that left the Wi-Fi for minutes, so its list
        /// alone does not count.
        /// </summary>
        public bool Answers => m_Misses < k_MissesUntilGone;

        /// <summary>One more missing answer, and it counts as gone.</summary>
        public bool IsDoubtful => m_Misses == k_MissesUntilGone - 1;

        /// <summary>It was asked and is not there, in contrast to one that is new.</summary>
        public bool HasFailed => m_Misses > k_MissesUntilGone;

        /// <summary>The app behind it may still reach this editor, from a time when this was the phone in use.</summary>
        public bool MayHaveTunnel { get; set; } = true;

        public void Answered(string phoneId)
        {
            PhoneId = phoneId;
            m_Misses = 0;
        }

        public void Missed() => m_Misses++;
    }

    /// <summary>A phone that answers now, for the user to choose.</summary>
    sealed class Phone
    {
        public readonly string Id;
        public readonly string Model;
        public readonly PhoneRoute Route;

        public Phone(string id, PhoneRoute route)
        {
            Id = id;
            Model = route.Device.Model;
            Route = route;
        }
    }

    /// <summary>
    /// Turns adb's list into phones: each once, however it is connected, and only while it answers. Nothing is
    /// remembered about a connection that adb no longer lists.
    /// </summary>
    sealed class PhoneList
    {
        List<PhoneRoute> m_Routes = new List<PhoneRoute>();

        /// <summary>A phone waits for its owner to allow this computer.</summary>
        public bool HasUnauthorized { get; private set; }

        /// <summary>The connections that should be asked for an answer, cables first because they answer at once.</summary>
        public IReadOnlyList<PhoneRoute> Routes => m_Routes;

        public void Update(List<AdbDevice> devices)
        {
            HasUnauthorized = devices.Exists(d => d.State == AdbDeviceState.Unauthorized);
            m_Routes = devices.Where(d => d.State == AdbDeviceState.Ready)
                .Select(d => m_Routes.Find(r => r.Serial == d.Serial && r.Device.Connection == d.Connection) ?? new PhoneRoute(d))
                .OrderBy(r => r.IsWireless).ToList();
        }

        /// <param name="current">Keeps its connection while there is no better one.</param>
        public List<Phone> Phones(PhoneRoute current) => m_Routes.Where(r => r.Answers).GroupBy(r => r.PhoneId)
            .Select(g => new Phone(g.Key, g.FirstOrDefault(r => r == current && r.IsWireless == g.First().IsWireless) ?? g.First())).ToList();

        /// <summary>The phone to use, or null.</summary>
        /// <param name="chosen">The phone that the user chose, now or some time ago.</param>
        /// <param name="current">The phone used so far.</param>
        /// <param name="keep">Somebody plays on the current phone, and the user did not choose another one just now.</param>
        public static Phone Select(List<Phone> phones, string chosen, string current, bool keep)
        {
            var used = phones.Find(p => p.Id == current);
            if (keep && used != null)
                return used;
            return phones.Find(p => p.Id == chosen) ?? used ?? phones.FirstOrDefault();
        }
    }
}
