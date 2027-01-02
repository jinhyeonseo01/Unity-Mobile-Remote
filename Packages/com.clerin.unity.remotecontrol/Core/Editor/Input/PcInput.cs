using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.InputSystem;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Switches the PC's own mouse, pen, touchscreen and keyboard off while another window than the game's has focus,
    /// as the Input System itself does when a player loses focus. <see cref="RemoteInput"/> has to turn that off for
    /// the phone's touches. Devices that scripts made, such as on-screen controls, are left alone.
    /// </summary>
    sealed class PcInput : IDisposable
    {
        // The Simulator switches the mouse off while it has focus, and on again in the update after it lost focus.
        const int k_HandoverUpdates = 2;

        readonly Func<bool> m_GameHasFocus;
        readonly Func<InputDevice, bool> m_IsOfPc;
        readonly List<InputDevice> m_Off = new List<InputDevice>();
        bool m_Focused = true;
        int m_Handover;

        public PcInput() : this(() => EditorInternals.GameHasFocus, device => device.native && device is Pointer or Keyboard)
        {
        }

        internal PcInput(Func<bool> gameHasFocus, Func<InputDevice, bool> isOfPc)
        {
            m_GameHasFocus = gameHasFocus;
            m_IsOfPc = isOfPc;
            InputSystem.onDeviceChange += OnDeviceChange;
            // The event comes before the Simulator looks at the focus, so it finds the mouse on when it gains focus.
            EditorWindow.windowFocusChanged += FollowFocus;
            EditorApplication.update += Update;
            FollowFocus();
        }

        internal void Update()
        {
            FollowFocus();
            if (m_Handover > 0)
                m_Handover--;
        }

        internal void FollowFocus()
        {
            var focused = m_GameHasFocus();
            if (focused == m_Focused)
                return;
            m_Focused = focused;
            if (focused)
            {
                Restore();
                return;
            }
            m_Handover = k_HandoverUpdates;
            foreach (var device in InputSystem.devices.ToArray())
                SwitchOff(device);
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (m_Focused)
                return;
            if (change == InputDeviceChange.Added || change == InputDeviceChange.Enabled && m_Handover > 0)
                SwitchOff(device);
            else if (change == InputDeviceChange.Enabled)
                // Somebody wants this device without focus.
                m_Off.Remove(device);
        }

        // Also lets go of everything that is held. A device that is off already belongs to whoever did that.
        void SwitchOff(InputDevice device)
        {
            if (!m_IsOfPc(device) || !device.enabled)
                return;
            if (!m_Off.Contains(device))
                m_Off.Add(device);
            InputSystem.DisableDevice(device);
        }

        void Restore()
        {
            var off = m_Off.ToArray();
            m_Off.Clear();
            foreach (var device in off)
                if (device.added)
                    InputSystem.EnableDevice(device);
        }

        public void Dispose()
        {
            EditorApplication.update -= Update;
            EditorWindow.windowFocusChanged -= FollowFocus;
            InputSystem.onDeviceChange -= OnDeviceChange;
            Restore();
        }
    }
}
