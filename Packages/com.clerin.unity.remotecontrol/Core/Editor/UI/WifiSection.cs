using System.Threading.Tasks;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>Whether the current phone is also used over Wi-Fi, and what is missing for that.</summary>
    sealed class WifiSection : VisualElement
    {
        readonly Toggle m_Use;
        readonly Label m_Note = Ui.Note();
        readonly Button m_Help = Ui.WideButton("Show developer options on the phone", () => Task.Run(RemoteHost.Phone.ShowDeveloperOptions));

        public WifiSection()
        {
            m_Use = Ui.Setting("Also use over Wi-Fi", "Connects to this phone by itself when it is not on a cable. The phone needs Android 11 and wireless debugging. " +
                "The picture is less smooth than over a cable.", false, use =>
            {
                if (RemoteHost.Phone is { Id: { Length: > 0 } id })
                    RemoteHost.UseWifi(id, use);
                Refresh(RemoteHost.Phone);
            });
            m_Use.style.marginTop = 10;
            m_Note.style.marginLeft = 3;
            m_Help.style.marginTop = 4;
            Add(m_Use);
            Add(m_Note);
            Add(m_Help);
        }

        /// <summary>For the current phone, and for the last one while there is none.</summary>
        public void Refresh(PhoneLink link)
        {
            var known = !string.IsNullOrEmpty(link?.Id) && RemoteHost.Wifi != null;
            var status = known ? RemoteHost.Wifi.Status(link.Id) : WifiStatus.Off;
            m_Use.Show(known);
            m_Use.SetValueWithoutNotify(status != WifiStatus.Off);
            m_Note.ShowText(NoteFor(status, link));
            m_Help.Show(status == WifiStatus.SwitchedOff);
        }

        static string NoteFor(WifiStatus status, PhoneLink link)
        {
            var gone = link?.Status == PhoneStatus.NoPhone;
            return status switch
            {
                WifiStatus.Searching => "Looking for the phone…",
                WifiStatus.Connected when !link.IsWireless && !gone => "Wi-Fi is ready. You can unplug the cable.",
                WifiStatus.AndroidTooOld => "This phone is too old for it: wireless debugging needs Android 11.",
                WifiStatus.SwitchedOff => "Turn on Wireless debugging in the phone's developer options. The rest happens by itself.",
                WifiStatus.NotFound when gone => "The phone is not on this network, or its wireless debugging is off. Android may turn that off " +
                    "when the phone restarts or changes the network.",
                WifiStatus.NotFound => "The phone is not visible on this network. Connect it to the same one as this computer. " +
                    "Some company and guest networks keep devices apart; use the cable there.",
                WifiStatus.Refused => "The phone did not let this computer in. Unplug the cable, plug it in again and choose " +
                    "\"Always allow from this computer\".",
                _ => "",
            };
        }
    }
}
