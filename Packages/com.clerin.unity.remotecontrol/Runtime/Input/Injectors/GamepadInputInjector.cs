using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Clerin.UnityRemoteControl
{
    public sealed class GamepadInputInjector
    {
        private const string RemoteGamepadName = "RemoteGamepad";

        private Gamepad _gamepad;

        public void Inject(in RemoteGamepadFrame frame)
        {
            EnsureDevice();
            if (_gamepad == null)
            {
                return;
            }

            var leftStick = new Vector2(
                Mathf.Clamp(frame.LeftStickX, -1f, 1f),
                Mathf.Clamp(frame.LeftStickY, -1f, 1f));
            var rightStick = new Vector2(
                Mathf.Clamp(frame.RightStickX, -1f, 1f),
                Mathf.Clamp(frame.RightStickY, -1f, 1f));

            InputSystem.QueueDeltaStateEvent(_gamepad.leftStick, leftStick);
            InputSystem.QueueDeltaStateEvent(_gamepad.rightStick, rightStick);
            InputSystem.QueueDeltaStateEvent(_gamepad.leftTrigger, Mathf.Clamp01(frame.LeftTrigger));
            InputSystem.QueueDeltaStateEvent(_gamepad.rightTrigger, Mathf.Clamp01(frame.RightTrigger));

            ApplyButtonState(_gamepad.buttonSouth, frame.Buttons, RemoteGamepadButtons.South);
            ApplyButtonState(_gamepad.buttonEast, frame.Buttons, RemoteGamepadButtons.East);
            ApplyButtonState(_gamepad.buttonWest, frame.Buttons, RemoteGamepadButtons.West);
            ApplyButtonState(_gamepad.buttonNorth, frame.Buttons, RemoteGamepadButtons.North);
            ApplyButtonState(_gamepad.leftShoulder, frame.Buttons, RemoteGamepadButtons.LeftShoulder);
            ApplyButtonState(_gamepad.rightShoulder, frame.Buttons, RemoteGamepadButtons.RightShoulder);
            ApplyButtonState(_gamepad.leftStickButton, frame.Buttons, RemoteGamepadButtons.LeftStick);
            ApplyButtonState(_gamepad.rightStickButton, frame.Buttons, RemoteGamepadButtons.RightStick);
            ApplyButtonState(_gamepad.startButton, frame.Buttons, RemoteGamepadButtons.Start);
            ApplyButtonState(_gamepad.selectButton, frame.Buttons, RemoteGamepadButtons.Select);

            ApplyButtonState(_gamepad.dpad.up, frame.Buttons, RemoteGamepadButtons.DpadUp);
            ApplyButtonState(_gamepad.dpad.down, frame.Buttons, RemoteGamepadButtons.DpadDown);
            ApplyButtonState(_gamepad.dpad.left, frame.Buttons, RemoteGamepadButtons.DpadLeft);
            ApplyButtonState(_gamepad.dpad.right, frame.Buttons, RemoteGamepadButtons.DpadRight);
        }

        private void EnsureDevice()
        {
            if (_gamepad == null)
            {
                _gamepad = InputSystem.GetDevice<Gamepad>(RemoteGamepadName) ??
                           InputSystem.AddDevice<Gamepad>(RemoteGamepadName);
            }

            if (_gamepad != null && !_gamepad.enabled)
            {
                InputSystem.EnableDevice(_gamepad);
            }
        }

        private static void ApplyButtonState(ButtonControl control, RemoteGamepadButtons buttons, RemoteGamepadButtons mask)
        {
            if (control == null)
            {
                return;
            }

            var pressed = (buttons & mask) != 0 ? 1f : 0f;
            InputSystem.QueueDeltaStateEvent(control, pressed);
        }
    }
}
