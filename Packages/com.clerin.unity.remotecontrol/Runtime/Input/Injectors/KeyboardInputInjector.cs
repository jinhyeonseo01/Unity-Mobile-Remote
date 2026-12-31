using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Clerin.UnityRemoteControl
{
    public sealed class KeyboardInputInjector
    {
        private const string RemoteKeyboardName = "RemoteKeyboard";
        private const string UnsupportedNonTextKeyWarningFormat = "Remote keyboard input ignored unsupported non-text Android key code {0}.";

        private Keyboard _keyboard;
        private readonly HashSet<int> _unsupportedNonTextKeyCodesThisSession = new HashSet<int>();

        public void Inject(in RemoteKeyFrame frame)
        {
            if (frame.IsGamepad)
            {
                return;
            }

            EnsureDevice();
            if (_keyboard == null)
            {
                return;
            }

            if (!TryMapAndroidKeyCode(frame.AndroidKeyCode, out var key))
            {
                if (TryQueuePrintableCharacter(frame))
                {
                    return;
                }

                HandleUnsupportedNonTextKey(frame);
                return;
            }

            var isDown = frame.Action == RemoteKeyAction.Down;
            var keyControl = _keyboard[key];
            if (keyControl != null)
            {
                InputSystem.QueueDeltaStateEvent(keyControl, isDown ? 1f : 0f);
            }

            TryQueuePrintableCharacter(frame);
        }

        internal void Reset()
        {
            _unsupportedNonTextKeyCodesThisSession.Clear();

            if (_keyboard == null)
            {
                return;
            }

            if (!_keyboard.enabled)
            {
                InputSystem.EnableDevice(_keyboard);
            }

            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
        }

        private void EnsureDevice()
        {
            if (_keyboard == null)
            {
                _keyboard = InputSystem.GetDevice(RemoteKeyboardName) as Keyboard ??
                            InputSystem.AddDevice<Keyboard>(RemoteKeyboardName);
            }

            if (_keyboard != null && !_keyboard.enabled)
            {
                InputSystem.EnableDevice(_keyboard);
            }
        }

        private bool TryQueuePrintableCharacter(in RemoteKeyFrame frame)
        {
            if (_keyboard == null || frame.Action != RemoteKeyAction.Down || frame.UnicodeChar <= 0 || frame.UnicodeChar > char.MaxValue)
            {
                return false;
            }

            var character = (char)frame.UnicodeChar;
            if (char.IsControl(character))
            {
                return false;
            }

            InputSystem.QueueTextEvent(_keyboard, character);
            return true;
        }

        private void HandleUnsupportedNonTextKey(in RemoteKeyFrame frame)
        {
            if (frame.Action != RemoteKeyAction.Down)
            {
                return;
            }

            if (_unsupportedNonTextKeyCodesThisSession.Add(frame.AndroidKeyCode))
            {
                Debug.LogWarningFormat(UnsupportedNonTextKeyWarningFormat, frame.AndroidKeyCode);
            }
        }

        private static bool TryMapAndroidKeyCode(int androidKeyCode, out Key key)
        {
            if (androidKeyCode >= 144 && androidKeyCode <= 153)
            {
                key = (Key)((int)Key.Numpad0 + (androidKeyCode - 144));
                return true;
            }

            if (androidKeyCode >= 183 && androidKeyCode <= 194)
            {
                key = (Key)((int)Key.F13 + (androidKeyCode - 183));
                return true;
            }

            key = androidKeyCode switch
            {
                4 => Key.Escape,
                7 => Key.Digit0,
                8 => Key.Digit1,
                9 => Key.Digit2,
                10 => Key.Digit3,
                11 => Key.Digit4,
                12 => Key.Digit5,
                13 => Key.Digit6,
                14 => Key.Digit7,
                15 => Key.Digit8,
                16 => Key.Digit9,
                19 => Key.UpArrow,
                20 => Key.DownArrow,
                21 => Key.LeftArrow,
                22 => Key.RightArrow,
                23 => Key.Enter,
                29 => Key.A,
                30 => Key.B,
                31 => Key.C,
                32 => Key.D,
                33 => Key.E,
                34 => Key.F,
                35 => Key.G,
                36 => Key.H,
                37 => Key.I,
                38 => Key.J,
                39 => Key.K,
                40 => Key.L,
                41 => Key.M,
                42 => Key.N,
                43 => Key.O,
                44 => Key.P,
                45 => Key.Q,
                46 => Key.R,
                47 => Key.S,
                48 => Key.T,
                49 => Key.U,
                50 => Key.V,
                51 => Key.W,
                52 => Key.X,
                53 => Key.Y,
                54 => Key.Z,
                55 => Key.Comma,
                56 => Key.Period,
                57 => Key.LeftAlt,
                58 => Key.RightAlt,
                59 => Key.LeftShift,
                60 => Key.RightShift,
                61 => Key.Tab,
                62 => Key.Space,
                66 => Key.Enter,
                67 => Key.Backspace,
                68 => Key.Backquote,
                69 => Key.Minus,
                70 => Key.Equals,
                71 => Key.LeftBracket,
                72 => Key.RightBracket,
                73 => Key.Backslash,
                74 => Key.Semicolon,
                75 => Key.Quote,
                76 => Key.Slash,
                82 => Key.ContextMenu,
                85 => Key.MediaPlayPause,
                89 => Key.MediaRewind,
                90 => Key.MediaForward,
                92 => Key.PageUp,
                93 => Key.PageDown,
                111 => Key.Escape,
                112 => Key.Delete,
                113 => Key.LeftCtrl,
                114 => Key.RightCtrl,
                115 => Key.CapsLock,
                116 => Key.ScrollLock,
                117 => Key.LeftMeta,
                118 => Key.RightMeta,
                120 => Key.PrintScreen,
                121 => Key.Pause,
                122 => Key.Home,
                123 => Key.End,
                124 => Key.Insert,
                131 => Key.F1,
                132 => Key.F2,
                133 => Key.F3,
                134 => Key.F4,
                135 => Key.F5,
                136 => Key.F6,
                137 => Key.F7,
                138 => Key.F8,
                139 => Key.F9,
                140 => Key.F10,
                141 => Key.F11,
                142 => Key.F12,
                143 => Key.NumLock,
                154 => Key.NumpadDivide,
                155 => Key.NumpadMultiply,
                156 => Key.NumpadMinus,
                157 => Key.NumpadPlus,
                158 => Key.NumpadPeriod,
                160 => Key.NumpadEnter,
                161 => Key.NumpadEquals,
                _ => Key.None,
            };

            return key != Key.None;
        }
    }
}
