using System;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>The few kinds of elements that the window is made of.</summary>
    static class Ui
    {
        /// <summary>Text that wraps.</summary>
        public static Label Text(string text = "", float marginTop = 0) => new Label(text) { style = { marginTop = marginTop, whiteSpace = WhiteSpace.Normal } };

        /// <summary>A less important text that belongs to what is above it.</summary>
        public static Label Note(string text = "")
        {
            var note = Text(text);
            note.style.opacity = 0.7f;
            return note;
        }

        /// <summary>A button as wide as the window.</summary>
        public static Button WideButton(string text, Action clicked) => new Button(clicked) { text = text, style = { marginLeft = 0, marginRight = 0 } };

        public static Toggle Setting(string label, string tooltip, bool value, Action<bool> changed)
        {
            var toggle = new Toggle(label) { value = value, tooltip = tooltip };
            toggle.RegisterValueChangedCallback(e => changed(e.newValue));
            return toggle;
        }

        public static EnumField Setting<T>(string label, string tooltip, T value, Action<T> changed) where T : Enum
        {
            var field = new EnumField(label, value) { tooltip = tooltip };
            field.RegisterValueChangedCallback(e => changed((T)e.newValue));
            return field;
        }

        public static void Show(this VisualElement element, bool shown) => element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>Takes no room while there is nothing to say.</summary>
        public static void ShowText(this Label label, string text)
        {
            label.text = text;
            label.Show(!string.IsNullOrEmpty(text));
        }
    }
}
