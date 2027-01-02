using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>Lets the user choose between phones. Empty without a choice to make.</summary>
    sealed class PhoneSection : VisualElement
    {
        readonly Label m_Waiting = Ui.Note("Another phone waits for you to allow USB debugging on it.");
        readonly PopupField<string> m_Phones;
        IReadOnlyList<Phone> m_Shown;

        public PhoneSection()
        {
            m_Waiting.style.marginTop = 4;
            m_Phones = new PopupField<string>("Phone")
            {
                formatSelectedValueCallback = NameOf,
                formatListItemCallback = NameOf,
                tooltip = "Which phone to play on. The editor remembers it. A phone on a cable and on Wi-Fi is listed once and uses the cable.",
                style = { marginTop = 10, marginLeft = 0, marginRight = 0 },
            };
            m_Phones.RegisterValueChangedCallback(e => RemoteHost.ChoosePhone(e.newValue));
            Add(m_Waiting);
            Add(m_Phones);
        }

        public void Refresh(PhoneLink link)
        {
            var phones = link?.Phones ?? Array.Empty<Phone>();
            m_Waiting.Show(phones.Count > 0 && link.HasUnauthorized);
            m_Phones.Show(phones.Count > 1);
            m_Phones.SetEnabled(RemoteHost.App is not { IsInstalling: true });
            if (phones.Count < 2)
                return;
            if (phones != m_Shown)
            {
                m_Shown = phones;
                m_Phones.choices = phones.Select(p => p.Id).ToList();
            }
            m_Phones.SetValueWithoutNotify(link.Id);
        }

        string NameOf(string id)
        {
            if (m_Shown?.FirstOrDefault(p => p.Id == id) is not { } phone)
                return "";
            var name = phone.Model;
            // Two phones of the same model.
            if (m_Shown.Count(p => p.Model == phone.Model) > 1)
                name += $" (…{id.Substring(Math.Max(0, id.Length - 4))})";
            return $"{name}, {(phone.Route.IsWireless ? "Wi-Fi" : "USB")}";
        }
    }
}
