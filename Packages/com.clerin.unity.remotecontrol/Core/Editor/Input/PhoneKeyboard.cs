using System.Collections.Concurrent;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Shows the phone's keyboard while a text field of the game has focus, as a build on the phone would.
    /// Unity's TouchScreenKeyboard does not exist in the editor, so the fields themselves are watched instead;
    /// games that open TouchScreenKeyboard directly are not covered.
    /// </summary>
    sealed class PhoneKeyboard
    {
        const double k_PollSeconds = 0.05;

        readonly ConcurrentQueue<TextInput> m_Received = new ConcurrentQueue<TextInput>();
        readonly WireWriter m_Message = new WireWriter();
        GameTextField m_Field;
        uint m_Id;
        uint m_Revision;
        PhoneSession m_Session;
        string m_PhoneText;
        double m_NextPoll;

        /// <summary>Call from any thread.</summary>
        public void Receive(in TextInput input) => m_Received.Enqueue(input);

        /// <summary>Call on the main thread while the game runs.</summary>
        public void Update(PhoneSession session)
        {
            while (m_Received.TryDequeue(out var input))
                Apply(input);
            if (EditorApplication.timeSinceStartup < m_NextPoll)
                return;
            m_NextPoll = EditorApplication.timeSinceStartup + k_PollSeconds;
            // A new connection has not heard of the field yet.
            if (session != m_Session)
                m_Field = null;
            m_Session = session;

            var focused = GameTextField.FindFocused();
            if (!Equals(focused?.Target, m_Field?.Target))
            {
                m_Field = focused;
                m_Id++;
                m_Revision = 0;
                if (focused == null)
                    session.Send(m_Message.HideKeyboard(m_Id));
                else
                    SendField(session);
            }
            // The game changed the text, or did not accept all of it.
            else if (m_Field != null && m_Field.Text != m_PhoneText)
                SendField(session);
        }

        public void Hide(PhoneSession session)
        {
            if (m_Field == null)
                return;
            m_Field = null;
            m_Id++;
            if (session != null)
                session.Send(m_Message.HideKeyboard(m_Id));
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

        void SendField(PhoneSession session)
        {
            m_PhoneText = m_Field.Text;
            session.Send(m_Message.ShowKeyboard(new KeyboardField
            {
                Id = m_Id,
                Revision = m_Revision,
                Type = m_Field.Type,
                Multiline = m_Field.Multiline,
                Secure = m_Field.Secure,
                Limit = m_Field.Limit,
                Text = m_PhoneText,
                Placeholder = m_Field.Placeholder,
            }));
        }
    }
}
