using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Clerin.UnityRemoteControl.Tests.PlayMode
{
    public sealed class TouchInputInjectionPlayModeTests
    {
        [UnityTest]
        public IEnumerator TouchInjection_CreatesTouchscreenDevice()
        {
            var injector = new TouchInputInjector();
            var batch = new RemoteTouchBatch
            {
                Sequence = 1,
                TimestampMs = 100,
                Touches = new[]
                {
                    new RemoteTouchPoint
                    {
                        TouchId = 1,
                        Phase = UnityEngine.TouchPhase.Began,
                        XNorm = 0.2f,
                        YNorm = 0.4f,
                        Pressure = 0.7f,
                    },
                },
            };

            injector.Inject(batch);
            InputSystem.Update();
            Assert.That(InputSystem.GetDevice<Touchscreen>(), Is.Not.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SensorInjection_DoesNotThrow()
        {
            var injector = new SensorInputInjector();
            var frame = new RemoteSensorFrame
            {
                Sequence = 2,
                TimestampMs = 200,
                HasAccel = true,
                HasGyro = true,
                HasAttitude = true,
                Accel = new UnityEngine.Vector3(1, 0, 0),
                Gyro = new UnityEngine.Vector3(0, 1, 0),
                Attitude = UnityEngine.Quaternion.identity,
            };

            injector.Inject(frame);
            InputSystem.Update();
            yield return null;
            Assert.Pass();
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_SensorFrames_UsesLatestPerUpdate()
        {
            var router = new RemoteInputRouter();

            var frame1 = new RemoteSensorFrame
            {
                Sequence = 10,
                TimestampMs = 100,
                HasAccel = true,
                Accel = new UnityEngine.Vector3(1f, 0f, 0f),
            };
            var frame2 = new RemoteSensorFrame
            {
                Sequence = 11,
                TimestampMs = 101,
                HasAccel = true,
                Accel = new UnityEngine.Vector3(2f, 0f, 0f),
            };

            router.EnqueueBinary(InputBinaryProtocol.EncodeSensorFrame(frame1));
            router.EnqueueBinary(InputBinaryProtocol.EncodeSensorFrame(frame2));
            router.Update();
            InputSystem.Update();

            var accelerometer = InputSystem.GetDevice<UnityEngine.InputSystem.Accelerometer>();
            Assert.That(accelerometer, Is.Not.Null);
            Assert.That(accelerometer.acceleration.ReadValue().x, Is.EqualTo(2f).Within(0.0001f));

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteHostService_FlushPendingInput_ProcessesQueuedTouchWithoutFullTick()
        {
            var service = new RemoteHostService();
            InvokePrivateMethod(service, "TransitionTo", HostRuntimeState.Standby);
            var router = GetPrivateField<RemoteInputRouter>(service, "_inputRouter");
            router.EnqueueBinary(CreateTouchBatchPayload(sequence: 21));

            var touchEventCount = 0;
            void CountTouchEvents(InputEventPtr eventPtr, InputDevice device)
            {
                if (device is Touchscreen)
                {
                    touchEventCount++;
                }
            }

            InputSystem.onEvent += CountTouchEvents;
            try
            {
                service.FlushPendingInput();
                InputSystem.Update();
            }
            finally
            {
                InputSystem.onEvent -= CountTouchEvents;
            }

            Assert.That(GetPrivateField<int>(router, "_queuedTouchCount"), Is.EqualTo(0));
            Assert.That(GetPrivateField<uint>(router, "_lastTouchSequence"), Is.EqualTo(21u));
            Assert.That(touchEventCount, Is.GreaterThan(0));

            yield return null;
        }

        [UnityTest]
        public IEnumerator TouchInjection_UsesTranslatedTouchEventTimes()
        {
            var injector = new TouchInputInjector();
            var eventTimes = new List<double>();

            void RecordTouchEventTimes(InputEventPtr eventPtr, InputDevice device)
            {
                if (device is Touchscreen)
                {
                    eventTimes.Add(eventPtr.time);
                }
            }

            InputSystem.onEvent += RecordTouchEventTimes;
            try
            {
                injector.Inject(CreateTouchBatch(sequence: 1, timestampMs: 1_000ul, phase: UnityEngine.TouchPhase.Began));
                injector.Inject(CreateTouchBatch(sequence: 2, timestampMs: 1_010ul, phase: UnityEngine.TouchPhase.Moved));
                InputSystem.Update();
            }
            finally
            {
                InputSystem.onEvent -= RecordTouchEventTimes;
            }

            Assert.That(eventTimes.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(eventTimes[1], Is.GreaterThan(eventTimes[0]));
            Assert.That(eventTimes[1] - eventTimes[0], Is.EqualTo(0.01d).Within(0.002d));

            yield return null;
        }

        [UnityTest]
        public IEnumerator TouchInjection_RichTouchMetadata_UpdatesTouchscreenWithoutCreatingPen()
        {
            var router = new RemoteInputRouter();
            var penEventCount = 0;

            void RecordPenEvents(InputEventPtr eventPtr, InputDevice device)
            {
                if (device is Pen)
                {
                    penEventCount++;
                }
            }

            InputSystem.onEvent += RecordPenEvents;
            try
            {
                router.EnqueueBinary(InputBinaryProtocol.EncodeTouchBatch(CreateTouchBatch(
                    sequence: 30,
                    timestampMs: 2_000ul,
                    phase: UnityEngine.TouchPhase.Began,
                    flags: RemoteTouchFlags.Indirect | RemoteTouchFlags.Stylus,
                    radiusXNorm: 0.05f,
                    radiusYNorm: 0.08f)));
                router.Update();
                InputSystem.Update();
            }
            finally
            {
                InputSystem.onEvent -= RecordPenEvents;
            }

            var touchscreen = InputSystem.GetDevice<Touchscreen>();
            Assert.That(touchscreen, Is.Not.Null);
            var touch = touchscreen.touches[0];
            AssertVector2Close(
                touch.radius.ReadValue(),
                new Vector2(Screen.width * 0.05f, Screen.height * 0.08f));
            Assert.That(touch.indirectTouch.isPressed, Is.True);
            Assert.That(penEventCount, Is.EqualTo(0));

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_ResetSessionState_ClearsTouchTimingAnchorAndAcceptsNewSessionTimestamp()
        {
            var router = new RemoteInputRouter();
            router.EnqueueBinary(CreateTouchBatchPayload(sequence: 1, timestampMs: 1_000ul));
            router.Update();
            InputSystem.Update();

            var touchInjector = GetPrivateField<object>(router, "_touchInjector");
            var translator = GetPrivateField<object>(touchInjector, "_eventTimeTranslator");
            Assert.That(GetPrivateField<bool>(translator, "_hasLastQueuedLocalTime"), Is.True);

            router.ResetSessionState();
            Assert.That(GetPrivateField<bool>(translator, "_hasLastQueuedLocalTime"), Is.False);

            var touchEventCount = 0;
            void CountTouchEvents(InputEventPtr eventPtr, InputDevice device)
            {
                if (device is Touchscreen)
                {
                    touchEventCount++;
                }
            }

            InputSystem.onEvent += CountTouchEvents;
            try
            {
                router.EnqueueBinary(CreateTouchBatchPayload(sequence: 1, timestampMs: 500ul));
                router.Update();
                InputSystem.Update();
            }
            finally
            {
                InputSystem.onEvent -= CountTouchEvents;
            }

            Assert.That(GetPrivateField<uint>(router, "_lastTouchSequence"), Is.EqualTo(1u));
            Assert.That(touchEventCount, Is.GreaterThan(0));

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_PointerFrames_StylusSourceUsesRemotePen()
        {
            var router = new RemoteInputRouter();
            router.EnqueueBinary(CreatePointerFramePayload(
                sequence: 1,
                source: RemotePointerSource.Stylus,
                xNorm: 0.6f,
                yNorm: 0.3f,
                action: RemotePointerAction.ButtonDown,
                buttons: RemotePointerButtons.Primary | RemotePointerButtons.Secondary));
            router.Update();
            InputSystem.Update();

            var pen = InputSystem.GetDevice("RemotePen") as Pen;
            Assert.That(pen, Is.Not.Null);
            AssertVector2Close(
                pen.position.ReadValue(),
                ToUnityScreenPosition(0.6f, 0.3f));
            Assert.That(pen.tip.isPressed, Is.True);
            Assert.That(pen.firstBarrelButton.isPressed, Is.True);
            Assert.That(pen.pressure.ReadValue(), Is.EqualTo(1f).Within(0.0001f));

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_PointerFrames_MouseAndTouchpadKeepIndependentDeltaHistory()
        {
            var router = new RemoteInputRouter();

            router.EnqueueBinary(CreatePointerFramePayload(sequence: 1, source: RemotePointerSource.Mouse, xNorm: 0.2f, yNorm: 0.4f));
            router.Update();
            InputSystem.Update();

            var mouse = InputSystem.GetDevice("RemoteMouse") as Mouse;
            Assert.That(mouse, Is.Not.Null);
            AssertVector2Close(mouse.delta.ReadValue(), Vector2.zero);

            router.EnqueueBinary(CreatePointerFramePayload(sequence: 2, source: RemotePointerSource.Touchpad, xNorm: 0.8f, yNorm: 0.4f));
            router.Update();
            InputSystem.Update();

            var touchpad = InputSystem.GetDevice("RemoteTouchpad") as Mouse;
            Assert.That(touchpad, Is.Not.Null);
            AssertVector2Close(touchpad.delta.ReadValue(), Vector2.zero);

            router.EnqueueBinary(CreatePointerFramePayload(sequence: 3, source: RemotePointerSource.Mouse, xNorm: 0.3f, yNorm: 0.4f));
            router.Update();
            InputSystem.Update();

            var expectedDelta = ToUnityScreenPosition(0.3f, 0.4f) -
                                ToUnityScreenPosition(0.2f, 0.4f);
            AssertVector2Close(mouse.delta.ReadValue(), expectedDelta);
            AssertVector2Close(touchpad.delta.ReadValue(), Vector2.zero);

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_ResetSessionState_ClearsPointerDeltaHistory()
        {
            var router = new RemoteInputRouter();
            router.EnqueueBinary(CreatePointerFramePayload(sequence: 1, source: RemotePointerSource.Mouse, xNorm: 0.2f, yNorm: 0.4f));
            router.Update();
            InputSystem.Update();

            router.ResetSessionState();
            router.EnqueueBinary(CreatePointerFramePayload(sequence: 1, source: RemotePointerSource.Mouse, xNorm: 0.9f, yNorm: 0.4f));
            router.Update();
            InputSystem.Update();

            var mouse = InputSystem.GetDevice("RemoteMouse") as Mouse;
            Assert.That(mouse, Is.Not.Null);
            AssertVector2Close(mouse.delta.ReadValue(), Vector2.zero);

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_KeyFrames_BackKeyMapsToEscapeDownAndUp()
        {
            var router = new RemoteInputRouter();
            var keyboard = GetOrCreateRemoteKeyboard();
            ResetRemoteKeyboardState(keyboard);

            router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: 4, action: RemoteKeyAction.Down));
            router.Update();
            InputSystem.Update();
            Assert.That(keyboard.escapeKey.isPressed, Is.True);

            router.EnqueueBinary(CreateKeyFramePayload(sequence: 2, androidKeyCode: 4, action: RemoteKeyAction.Up));
            router.Update();
            InputSystem.Update();
            Assert.That(keyboard.escapeKey.isPressed, Is.False);

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_KeyFrames_NumpadEnterMapsToNumpadEnter()
        {
            var router = new RemoteInputRouter();
            var keyboard = GetOrCreateRemoteKeyboard();
            ResetRemoteKeyboardState(keyboard);

            router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: 160, action: RemoteKeyAction.Down));
            router.Update();
            InputSystem.Update();
            Assert.That(keyboard.numpadEnterKey.isPressed, Is.True);

            router.EnqueueBinary(CreateKeyFramePayload(sequence: 2, androidKeyCode: 160, action: RemoteKeyAction.Up));
            router.Update();
            InputSystem.Update();
            Assert.That(keyboard.numpadEnterKey.isPressed, Is.False);

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_KeyFrames_UnmappedPrintableKeyQueuesTextWithoutHardwareState()
        {
            var router = new RemoteInputRouter();
            var keyboard = GetOrCreateRemoteKeyboard();
            ResetRemoteKeyboardState(keyboard);
            var textInput = new List<char>();

            void RecordText(char character)
            {
                textInput.Add(character);
            }

            keyboard.onTextInput += RecordText;
            try
            {
                router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: 999, action: RemoteKeyAction.Down, unicodeChar: 'x'));
                router.Update();
                InputSystem.Update();
            }
            finally
            {
                keyboard.onTextInput -= RecordText;
            }

            Assert.That(textInput, Is.EqualTo(new[] { 'x' }));
            Assert.That(keyboard.xKey.isPressed, Is.False);

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_KeyFrames_UnsupportedNonTextKeyWarnsOnceAndDoesNotInjectState()
        {
            const int unsupportedAndroidKeyCode = 24;

            var router = new RemoteInputRouter();
            var keyboard = GetOrCreateRemoteKeyboard();
            ResetRemoteKeyboardState(keyboard);
            var textInput = new List<char>();

            void RecordText(char character)
            {
                textInput.Add(character);
            }

            keyboard.onTextInput += RecordText;
            try
            {
                LogAssert.Expect(LogType.Warning, "Remote keyboard input ignored unsupported non-text Android key code 24.");
                router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: unsupportedAndroidKeyCode, action: RemoteKeyAction.Down));
                router.Update();
                InputSystem.Update();

                router.EnqueueBinary(CreateKeyFramePayload(sequence: 2, androidKeyCode: unsupportedAndroidKeyCode, action: RemoteKeyAction.Down));
                router.Update();
                InputSystem.Update();
            }
            finally
            {
                keyboard.onTextInput -= RecordText;
            }

            Assert.That(textInput, Is.Empty);
            Assert.That(keyboard.anyKey.isPressed, Is.False);
            LogAssert.NoUnexpectedReceived();

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_ResetSessionState_ClearsHeldKeyboardState()
        {
            var router = new RemoteInputRouter();
            var keyboard = GetOrCreateRemoteKeyboard();
            ResetRemoteKeyboardState(keyboard);

            router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: 29, action: RemoteKeyAction.Down, unicodeChar: 'a'));
            router.Update();
            InputSystem.Update();
            Assert.That(keyboard.aKey.isPressed, Is.True);

            router.ResetSessionState();
            InputSystem.Update();
            Assert.That(keyboard.aKey.isPressed, Is.False);

            router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: 29, action: RemoteKeyAction.Down, unicodeChar: 'a'));
            router.Update();
            InputSystem.Update();
            Assert.That(keyboard.aKey.isPressed, Is.True);

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteInputRouter_ResetSessionState_ClearsRestartLikeInputCarryOverAcrossTouchPointerAndKeyboard()
        {
            var router = new RemoteInputRouter();
            var keyboard = GetOrCreateRemoteKeyboard();
            ResetRemoteKeyboardState(keyboard);

            router.EnqueueBinary(CreateTouchBatchPayload(sequence: 1, timestampMs: 1_000ul));
            router.EnqueueBinary(CreatePointerFramePayload(sequence: 1, source: RemotePointerSource.Mouse, xNorm: 0.2f, yNorm: 0.4f));
            router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: 29, action: RemoteKeyAction.Down, unicodeChar: 'a'));
            router.Update();
            InputSystem.Update();

            var touchInjector = GetPrivateField<object>(router, "_touchInjector");
            var translator = GetPrivateField<object>(touchInjector, "_eventTimeTranslator");
            Assert.That(GetPrivateField<bool>(translator, "_hasLastQueuedLocalTime"), Is.True);
            Assert.That(keyboard.aKey.isPressed, Is.True);

            router.ResetSessionState();
            InputSystem.Update();

            Assert.That(GetPrivateField<bool>(translator, "_hasLastQueuedLocalTime"), Is.False);
            Assert.That(GetPrivateField<uint>(router, "_lastTouchSequence"), Is.Zero);
            Assert.That(GetPrivateField<uint>(router, "_lastPointerSequence"), Is.Zero);
            Assert.That(GetPrivateField<uint>(router, "_lastKeySequence"), Is.Zero);
            Assert.That(keyboard.aKey.isPressed, Is.False);

            router.EnqueueBinary(CreateTouchBatchPayload(sequence: 1, timestampMs: 500ul));
            router.EnqueueBinary(CreatePointerFramePayload(sequence: 1, source: RemotePointerSource.Mouse, xNorm: 0.9f, yNorm: 0.4f));
            router.EnqueueBinary(CreateKeyFramePayload(sequence: 1, androidKeyCode: 29, action: RemoteKeyAction.Down, unicodeChar: 'a'));
            router.Update();
            InputSystem.Update();

            var mouse = InputSystem.GetDevice("RemoteMouse") as Mouse;
            Assert.That(mouse, Is.Not.Null);
            Assert.That(GetPrivateField<uint>(router, "_lastTouchSequence"), Is.EqualTo(1u));
            Assert.That(GetPrivateField<uint>(router, "_lastPointerSequence"), Is.EqualTo(1u));
            Assert.That(GetPrivateField<uint>(router, "_lastKeySequence"), Is.EqualTo(1u));
            Assert.That(GetPrivateField<bool>(translator, "_hasLastQueuedLocalTime"), Is.True);
            AssertVector2Close(mouse.delta.ReadValue(), Vector2.zero);
            Assert.That(keyboard.aKey.isPressed, Is.True);

            yield return null;
        }

        private static byte[] CreateTouchBatchPayload(uint sequence, ulong timestampMs = 200ul)
        {
            return InputBinaryProtocol.EncodeTouchBatch(CreateTouchBatch(sequence, timestampMs, UnityEngine.TouchPhase.Began));
        }

        private static byte[] CreatePointerFramePayload(
            uint sequence,
            RemotePointerSource source,
            float xNorm,
            float yNorm,
            RemotePointerAction action = RemotePointerAction.Move,
            RemotePointerButtons buttons = RemotePointerButtons.None,
            float scrollX = 0f,
            float scrollY = 0f)
        {
            return InputBinaryProtocol.EncodePointerFrame(new RemotePointerFrame
            {
                Sequence = sequence,
                TimestampMs = sequence,
                Action = action,
                Source = source,
                Buttons = buttons,
                XNorm = xNorm,
                YNorm = yNorm,
                ScrollX = scrollX,
                ScrollY = scrollY,
            });
        }

        private static byte[] CreateKeyFramePayload(
            uint sequence,
            int androidKeyCode,
            RemoteKeyAction action,
            int unicodeChar = 0,
            bool isGamepad = false)
        {
            return InputBinaryProtocol.EncodeKeyFrame(new RemoteKeyFrame
            {
                Sequence = sequence,
                TimestampMs = sequence,
                AndroidKeyCode = androidKeyCode,
                Action = action,
                MetaState = 0,
                RepeatCount = 0,
                UnicodeChar = unicodeChar,
                IsGamepad = isGamepad,
            });
        }

        private static RemoteTouchBatch CreateTouchBatch(
            uint sequence,
            ulong timestampMs,
            UnityEngine.TouchPhase phase,
            RemoteTouchFlags flags = RemoteTouchFlags.None,
            float radiusXNorm = 0f,
            float radiusYNorm = 0f)
        {
            return new RemoteTouchBatch
            {
                Sequence = sequence,
                TimestampMs = timestampMs,
                Touches = new[]
                {
                    new RemoteTouchPoint
                    {
                        TouchId = 1,
                        Phase = phase,
                        Flags = flags,
                        XNorm = 0.2f,
                        YNorm = 0.4f,
                        Pressure = 0.7f,
                        RadiusXNorm = radiusXNorm,
                        RadiusYNorm = radiusYNorm,
                    },
                },
            };
        }

        private static Keyboard GetOrCreateRemoteKeyboard()
        {
            return InputSystem.GetDevice("RemoteKeyboard") as Keyboard ??
                   InputSystem.AddDevice<Keyboard>("RemoteKeyboard");
        }

        private static void ResetRemoteKeyboardState(Keyboard keyboard)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
        }

        private static T GetPrivateField<T>(object instance, string fieldName)
        {
            var field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private field: {fieldName}");
            return (T)field.GetValue(instance);
        }

        private static void AssertVector2Close(Vector2 actual, Vector2 expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.0001f));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.0001f));
        }

        private static Vector2 ToUnityScreenPosition(float xNorm, float yNorm)
        {
            var x = Mathf.Clamp01(xNorm) * Screen.width;
            var y = (1f - Mathf.Clamp01(yNorm)) * Screen.height;
            return new Vector2(x, y);
        }

        private static object InvokePrivateMethod(object instance, string methodName, params object[] args)
        {
            var methods = instance.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var method in methods)
            {
                if (method.Name != methodName)
                {
                    continue;
                }

                var parameters = method.GetParameters();
                if (parameters.Length != args.Length)
                {
                    continue;
                }

                var isMatch = true;
                for (var i = 0; i < parameters.Length; i++)
                {
                    if (args[i] == null)
                    {
                        continue;
                    }

                    if (!parameters[i].ParameterType.IsInstanceOfType(args[i]) &&
                        parameters[i].ParameterType != args[i].GetType())
                    {
                        isMatch = false;
                        break;
                    }
                }

                if (!isMatch)
                {
                    continue;
                }

                return method.Invoke(instance, args);
            }

            Assert.Fail($"Missing private method: {methodName}");
            return null;
        }
    }
}
