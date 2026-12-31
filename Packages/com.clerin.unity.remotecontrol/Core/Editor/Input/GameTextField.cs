using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
#if UNITY_REMOTE_UGUI
using TMPro;
using UnityEngine.EventSystems;
#endif

namespace Clerin.UnityRemote
{
    /// <summary>One kind of text field, reduced to what the phone's keyboard needs.</summary>
    [NoAutoStaticsCleanup]
    abstract class GameTextField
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

        /// <summary>The field that has focus and wants a keyboard, or null.</summary>
        public static GameTextField FindFocused()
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
            ?.GetMethod("GetSortedPlayerPanels", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, System.Type.EmptyTypes, null);

        static IEnumerable<IPanel> Panels() => s_PlayerPanels?.Invoke(null, null) is IEnumerable<IPanel> panels
            ? panels.ToArray()
            : Object.FindObjectsByType<UIDocument>().Select(d => d.rootVisualElement?.panel).Where(p => p != null);

#if UNITY_REMOTE_UGUI
        // On a PC the public property always says yes, whatever is set in the Inspector.
        static readonly FieldInfo s_HideSoftKeyboard = typeof(TMP_InputField).GetField("m_HideSoftKeyboard", BindingFlags.Instance | BindingFlags.NonPublic);

        static bool HidesKeyboard(TMP_InputField field) => s_HideSoftKeyboard?.GetValue(field) is true;
#endif
    }

    sealed class ToolkitField : GameTextField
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
    [NoAutoStaticsCleanup]
    sealed class TmpField : GameTextField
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

    sealed class UguiField : GameTextField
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
