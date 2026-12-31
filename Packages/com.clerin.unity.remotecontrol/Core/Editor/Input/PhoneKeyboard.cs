using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
#if UNITY_REMOTE_UGUI
using TMPro;
using UnityEngine.EventSystems;
#endif

namespace Clerin.UnityRemote
{
    enum TextInputStatus : byte { Editing = 0, Done = 1, Canceled = 2 }

    struct TextInput
    {
        public uint Field;
        /// <summary>Counts edits on the phone; sent back so the phone can tell a correction from old news.</summary>
        public uint Revision;
        public TextInputStatus Status;
        public int Caret;
        public string Text;

        public static TextInput Read(WireReader r) => new TextInput
        {
            Field = r.U32(),
            Revision = r.U32(),
            Status = (TextInputStatus)r.U8(),
            Caret = r.I32(),
            Text = r.Str(),
        };
    }

    /// <summary>
    /// Shows the phone's keyboard while a text field of the game has focus, as a build on the phone would.
    /// Unity's TouchScreenKeyboard does not exist in the editor, so the fields themselves are watched instead;
    /// games that open TouchScreenKeyboard directly are not covered.
    /// </summary>
    sealed class PhoneKeyboard
    {
        const double k_PollSeconds = 0.05;

        /// <summary>One kind of text field, reduced to what the keyboard needs.</summary>
        abstract class Field
        {
            public abstract object Target { get; }
            public abstract string Text { get; set; }
            public abstract int Caret { set; }
            public virtual string Placeholder => "";
            public virtual TouchScreenKeyboardType Type => TouchScreenKeyboardType.Default;
            public virtual bool Multiline => false;
            public virtual bool Secure => false;
            public virtual int Limit => 0;
            public abstract void Finish(bool submit);
        }

        readonly ConcurrentQueue<TextInput> m_Received = new ConcurrentQueue<TextInput>();
        Field m_Field;
        uint m_Id;
        uint m_Revision;
        Connection m_Control;
        string m_PhoneText;
        double m_NextPoll;

        /// <summary>Call from any thread.</summary>
        public void Receive(in TextInput input) => m_Received.Enqueue(input);

        /// <summary>Call on the main thread while the game runs.</summary>
        public void Update(Connection control)
        {
            while (m_Received.TryDequeue(out var input))
                Apply(input);
            if (EditorApplication.timeSinceStartup < m_NextPoll)
                return;
            m_NextPoll = EditorApplication.timeSinceStartup + k_PollSeconds;
            // A new connection has not heard of the field yet.
            if (control != m_Control)
                m_Field = null;
            m_Control = control;

            var focused = FindFocused();
            if (!Equals(focused?.Target, m_Field?.Target))
            {
                m_Field = focused;
                m_Id++;
                m_Revision = 0;
                if (focused == null)
                    SendHidden(control);
                else
                    SendField(control);
            }
            // The game changed the text, or did not accept all of it.
            else if (m_Field != null && m_Field.Text != m_PhoneText)
                SendField(control);
        }

        public void Hide(Connection control)
        {
            if (m_Field == null)
                return;
            m_Field = null;
            m_Id++;
            if (control != null)
                SendHidden(control);
        }

        void Apply(in TextInput input)
        {
            if (m_Field == null || input.Field != m_Id)
                return;
            m_Revision = input.Revision;
            m_PhoneText = input.Text;
            if (m_Field.Text != input.Text)
                m_Field.Text = input.Text;
            m_Field.Caret = Mathf.Clamp(input.Caret, 0, m_Field.Text.Length);
            if (input.Status != TextInputStatus.Editing)
                m_Field.Finish(input.Status == TextInputStatus.Done);
        }

        void SendField(Connection control)
        {
            m_PhoneText = m_Field.Text;
            var flags = (m_Field.Multiline ? 1 : 0) | (m_Field.Secure ? 2 : 0);
            control.Send(new WireWriter().Begin(MessageType.Keyboard).U8(1).U32(m_Id).U32(m_Revision).U8((byte)m_Field.Type).U8((byte)flags)
                .I32(m_Field.Limit).Str(m_PhoneText, Wire.MaxText).Str(m_Field.Placeholder).End());
        }

        void SendHidden(Connection control) => control.Send(new WireWriter().Begin(MessageType.Keyboard).U8(0).U32(m_Id).End());

        static Field FindFocused()
        {
#if UNITY_REMOTE_UGUI
            var selected = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
            if (selected != null)
            {
                if (selected.TryGetComponent<TMP_InputField>(out var tmp) && tmp.isFocused && !tmp.readOnly && !HidesKeyboard(tmp))
                    return new TmpField(tmp);
                if (selected.TryGetComponent<UnityEngine.UI.InputField>(out var ugui) && ugui.isFocused && !ugui.readOnly)
                    return new UguiField(ugui);
            }
#endif
            foreach (var panel in Panels())
            {
                var element = panel.focusController?.focusedElement as VisualElement;
                var field = element as TextField ?? element?.GetFirstAncestorOfType<TextField>();
                if (field != null && !field.isReadOnly && !field.hideSoftKeyboard)
                    return new ToolkitField(field);
            }
            return null;
        }

        // Internal, but the only list that has the panels of every kind of UI Toolkit component.
        static readonly MethodInfo s_PlayerPanels = typeof(UIDocument).Assembly.GetType("UnityEngine.UIElements.UIElementsRuntimeUtility")
            ?.GetMethod("GetSortedPlayerPanels", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

        static IEnumerable<IPanel> Panels() => s_PlayerPanels?.Invoke(null, null) is IEnumerable<IPanel> panels
            ? panels.ToArray()
            : Object.FindObjectsByType<UIDocument>().Select(d => d.rootVisualElement?.panel).Where(p => p != null);

        sealed class ToolkitField : Field
        {
            readonly TextField m_Target;
            public ToolkitField(TextField target) => m_Target = target;
            public override object Target => m_Target;
            // While typing, `text` is current; `value` may wait for the end of the edit.
            public override string Text { get => m_Target.text ?? ""; set => m_Target.value = value; }
            public override int Caret { set => m_Target.SelectRange(value, value); }
            public override string Placeholder => m_Target.textEdition.placeholder;
            public override TouchScreenKeyboardType Type => m_Target.keyboardType;
            public override bool Multiline => m_Target.multiline;
            public override bool Secure => m_Target.isPasswordField;
            public override int Limit => Mathf.Max(0, m_Target.maxLength);

            public override void Finish(bool submit)
            {
                if (submit)
                    using (var e = NavigationSubmitEvent.GetPooled())
                    {
                        e.target = m_Target;
                        m_Target.SendEvent(e);
                    }
                m_Target.Blur();
            }
        }

#if UNITY_REMOTE_UGUI
        // On a PC the public property always says yes, whatever is set in the Inspector.
        static readonly FieldInfo s_HideSoftKeyboard = typeof(TMP_InputField).GetField("m_HideSoftKeyboard", BindingFlags.Instance | BindingFlags.NonPublic);

        static bool HidesKeyboard(TMP_InputField field) => s_HideSoftKeyboard?.GetValue(field) is true;

        sealed class TmpField : Field
        {
            readonly TMP_InputField m_Target;
            public TmpField(TMP_InputField target) => m_Target = target;
            public override object Target => m_Target;
            public override string Text { get => m_Target.text ?? ""; set => m_Target.text = Validate(value); }
            public override int Caret { set => m_Target.stringPosition = value; }
            static readonly MethodInfo s_Validate = typeof(TMP_InputField).GetMethod("Validate", BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(string), typeof(int), typeof(char) }, null);

            // Unlike InputField, TextMeshPro checks characters only while they are typed, not when text is set.
            string Validate(string text)
            {
                if (m_Target.lineType == TMP_InputField.LineType.SingleLine)
                    text = text.Replace("\n", "");
                var custom = m_Target.characterValidation == TMP_InputField.CharacterValidation.CustomValidator ? m_Target.inputValidator : null;
                if (m_Target.onValidateInput == null && m_Target.characterValidation == TMP_InputField.CharacterValidation.None)
                    return text;
                var result = "";
                foreach (var typed in text)
                {
                    var before = result;
                    var position = result.Length;
                    var accepted = m_Target.onValidateInput != null ? m_Target.onValidateInput(result, position, typed)
                        : custom != null ? custom.Validate(ref result, ref position, typed)
                        : s_Validate?.Invoke(m_Target, new object[] { result, position, typed }) is char c ? c : typed;
                    // Custom validators may insert the character themselves.
                    if (accepted != 0 && result == before)
                        result += accepted;
                }
                return result;
            }

            public override string Placeholder => m_Target.placeholder is TMP_Text text ? text.text : "";
            public override TouchScreenKeyboardType Type => m_Target.keyboardType;
            public override bool Multiline => m_Target.multiLine;
            public override bool Secure => m_Target.inputType == TMP_InputField.InputType.Password;
            public override int Limit => m_Target.characterLimit;

            public override void Finish(bool submit)
            {
                if (submit)
                    m_Target.onSubmit.Invoke(m_Target.text);
                m_Target.DeactivateInputField();
            }
        }

        sealed class UguiField : Field
        {
            readonly UnityEngine.UI.InputField m_Target;
            public UguiField(UnityEngine.UI.InputField target) => m_Target = target;
            public override object Target => m_Target;
            public override string Text { get => m_Target.text ?? ""; set => m_Target.text = value; }
            public override int Caret { set => m_Target.caretPosition = value; }
            public override string Placeholder => m_Target.placeholder is UnityEngine.UI.Text text ? text.text : "";
            public override TouchScreenKeyboardType Type => m_Target.keyboardType;
            public override bool Multiline => m_Target.multiLine;
            public override bool Secure => m_Target.inputType == UnityEngine.UI.InputField.InputType.Password;
            public override int Limit => m_Target.characterLimit;

            public override void Finish(bool submit)
            {
                if (submit)
                    m_Target.onSubmit.Invoke(m_Target.text);
                m_Target.DeactivateInputField();
            }
        }
#endif
    }
}
