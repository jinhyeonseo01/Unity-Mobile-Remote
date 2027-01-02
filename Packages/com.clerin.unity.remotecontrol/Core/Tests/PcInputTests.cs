using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Clerin.UnityRemote.Tests
{
    sealed class PcInputTests
    {
        Mouse m_Mouse;
        Mouse m_Added;
        Keyboard m_Keyboard;
        Gamepad m_Gamepad;
        PcInput m_Input;
        bool m_GameHasFocus;

        [SetUp]
        public void SetUp()
        {
            m_GameHasFocus = true;
            m_Mouse = InputSystem.AddDevice<Mouse>("TestMouse");
            m_Keyboard = InputSystem.AddDevice<Keyboard>("TestKeyboard");
            m_Gamepad = InputSystem.AddDevice<Gamepad>("TestGamepad");
            m_Input = new PcInput(() => m_GameHasFocus, device => device.name.StartsWith("Test") && device is Pointer or Keyboard);
        }

        [TearDown]
        public void TearDown()
        {
            m_Input.Dispose();
            foreach (var device in new InputDevice[] { m_Mouse, m_Added, m_Keyboard, m_Gamepad })
                if (device is { added: true })
                    InputSystem.RemoveDevice(device);
            m_Added = null;
        }

        void Focus(bool game)
        {
            m_GameHasFocus = game;
            m_Input.FollowFocus();
        }

        [Test]
        public void OffOnlyWhileAnotherWindowHasFocus()
        {
            Assert.IsTrue(m_Mouse.enabled && m_Keyboard.enabled);
            Focus(false);
            Assert.IsFalse(m_Mouse.enabled || m_Keyboard.enabled);
            Assert.IsTrue(m_Gamepad.enabled, "A gamepad was switched off.");
            Focus(true);
            Assert.IsTrue(m_Mouse.enabled && m_Keyboard.enabled);
        }

        [Test]
        public void HeldButtonsAreLetGo()
        {
            InputState.Change(m_Mouse, new MouseState().WithButton(MouseButton.Left));
            Assert.IsTrue(m_Mouse.leftButton.isPressed);
            Focus(false);
            Assert.IsFalse(m_Mouse.leftButton.isPressed);
        }

        [Test]
        public void TheEndOfPlaySwitchesThemOn()
        {
            Focus(false);
            m_Input.Dispose();
            Assert.IsTrue(m_Mouse.enabled && m_Keyboard.enabled);
        }

        [Test]
        public void DevicesThatTheGameSwitchedOffStayOff()
        {
            InputSystem.DisableDevice(m_Mouse);
            Focus(false);
            Focus(true);
            Assert.IsFalse(m_Mouse.enabled);
            Assert.IsTrue(m_Keyboard.enabled);
        }

        [Test]
        public void DevicesThatTheGameSwitchesOnStayOn()
        {
            Focus(false);
            m_Input.Update();
            m_Input.Update();
            InputSystem.EnableDevice(m_Mouse);
            m_Input.Update();
            Assert.IsTrue(m_Mouse.enabled);
            Assert.IsFalse(m_Keyboard.enabled);
        }

        [Test]
        public void TheMouseIsTakenOverFromTheSimulator()
        {
            // What the Simulator does with focus, and right after it lost it.
            InputSystem.DisableDevice(m_Mouse);
            Focus(false);
            InputSystem.EnableDevice(m_Mouse);
            Assert.IsFalse(m_Mouse.enabled);
            Focus(true);
            Assert.IsTrue(m_Mouse.enabled);
        }

        [Test]
        public void DevicesPluggedInMeanwhileAreOffToo()
        {
            Focus(false);
            m_Added = InputSystem.AddDevice<Mouse>("TestMouseAdded");
            Assert.IsFalse(m_Added.enabled);
            Focus(true);
            Assert.IsTrue(m_Added.enabled);
        }
    }
}
