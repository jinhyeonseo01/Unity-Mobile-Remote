using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>The phones that the Device Simulator lists, to remove those no longer needed. Empty without any.</summary>
    sealed class ProfileSection : VisualElement
    {
        readonly Foldout m_Foldout = new Foldout
        {
            value = false,
            tooltip = "Phones that were connected to this PC. Choose one in the Device Simulator's list to see the game in its shape without the phone.",
        };
        readonly List<(DeviceInfo phone, Button remove)> m_Rows = new List<(DeviceInfo, Button)>();
        IReadOnlyList<DeviceInfo> m_Shown;

        public ProfileSection() => Add(m_Foldout);

        public void Refresh()
        {
            var phones = PhoneProfiles.Phones;
            if (phones != m_Shown)
                List(phones);
            foreach (var (phone, remove) in m_Rows)
            {
                var connected = PhoneProfiles.SameModel(phone, RemoteHost.Device);
                remove.SetEnabled(!connected);
                remove.text = connected ? "Connected" : "Remove";
            }
        }

        void List(IReadOnlyList<DeviceInfo> phones)
        {
            m_Shown = phones;
            m_Foldout.Show(phones.Count > 0);
            m_Foldout.text = $"Phones in the Device Simulator: {phones.Count}";
            m_Foldout.Clear();
            m_Rows.Clear();
            foreach (var phone in phones)
            {
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                var name = Ui.Text($"{phone.Manufacturer} {phone.Model}");
                name.style.flexGrow = name.style.flexShrink = 1;
                var remove = new Button(() =>
                {
                    PhoneProfiles.Remove(phone);
                    Refresh();
                });
                row.Add(name);
                row.Add(remove);
                m_Foldout.Add(row);
                m_Rows.Add((phone, remove));
            }
        }
    }
}
