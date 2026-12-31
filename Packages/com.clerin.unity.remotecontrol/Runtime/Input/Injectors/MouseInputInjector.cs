using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Clerin.UnityRemoteControl
{
    public sealed class MouseInputInjector
    {
        private const string RemoteMouseName = "RemoteMouse";
        private const string RemoteTouchpadName = "RemoteTouchpad";
        private const string RemotePenName = "RemotePen";

        private sealed class PointerRouteState
        {
            public Vector2 LastPosition;
            public bool HasLastPosition;

            public void Reset()
            {
                LastPosition = default;
                HasLastPosition = false;
            }
        }

        private Mouse _mouse;
        private Mouse _touchpad;
        private Pen _pen;

        // Unknown source falls back to the mouse device but must keep its own delta history.
        private readonly PointerRouteState _mouseRouteState = new PointerRouteState();
        private readonly PointerRouteState _touchpadRouteState = new PointerRouteState();
        private readonly PointerRouteState _unknownRouteState = new PointerRouteState();
        private readonly PointerRouteState _stylusRouteState = new PointerRouteState();

        public void Inject(in RemotePointerFrame frame)
        {
            var pixelPosition = RemoteInputCoordinateMapper.ToUnityScreenPosition(frame.XNorm, frame.YNorm);

            switch (frame.Source)
            {
                case RemotePointerSource.Stylus:
                    InjectStylus(frame, pixelPosition, EnsureDevice(ref _pen, RemotePenName), _stylusRouteState);
                    return;
                case RemotePointerSource.Touchpad:
                    InjectMouseLike(frame, pixelPosition, EnsureDevice(ref _touchpad, RemoteTouchpadName), _touchpadRouteState);
                    return;
                case RemotePointerSource.Unknown:
                    InjectMouseLike(frame, pixelPosition, EnsureDevice(ref _mouse, RemoteMouseName), _unknownRouteState);
                    return;
                case RemotePointerSource.Mouse:
                default:
                    InjectMouseLike(frame, pixelPosition, EnsureDevice(ref _mouse, RemoteMouseName), _mouseRouteState);
                    return;
            }
        }

        internal void Reset()
        {
            _mouseRouteState.Reset();
            _touchpadRouteState.Reset();
            _unknownRouteState.Reset();
            _stylusRouteState.Reset();
        }

        private void InjectMouseLike(in RemotePointerFrame frame, Vector2 pixelPosition, Mouse device, PointerRouteState routeState)
        {
            if (device == null)
            {
                return;
            }

            var delta = ComputeAndStoreDelta(pixelPosition, routeState);

            InputSystem.QueueDeltaStateEvent(device.position, pixelPosition);
            InputSystem.QueueDeltaStateEvent(device.delta, delta);

            if (!Mathf.Approximately(frame.ScrollX, 0f) || !Mathf.Approximately(frame.ScrollY, 0f))
            {
                InputSystem.QueueDeltaStateEvent(device.scroll, new Vector2(frame.ScrollX, frame.ScrollY));
            }

            ApplyButtonState(device.leftButton, frame.Buttons, RemotePointerButtons.Primary);
            ApplyButtonState(device.rightButton, frame.Buttons, RemotePointerButtons.Secondary);
            ApplyButtonState(device.middleButton, frame.Buttons, RemotePointerButtons.Tertiary);
            ApplyButtonState(device.backButton, frame.Buttons, RemotePointerButtons.Back);
            ApplyButtonState(device.forwardButton, frame.Buttons, RemotePointerButtons.Forward);
        }

        private void InjectStylus(in RemotePointerFrame frame, Vector2 pixelPosition, Pen device, PointerRouteState routeState)
        {
            if (device == null)
            {
                return;
            }

            var delta = ComputeAndStoreDelta(pixelPosition, routeState);
            var penState = new PenState
            {
                position = pixelPosition,
                delta = delta,
                pressure = HasButton(frame.Buttons, RemotePointerButtons.Primary) ? 1f : 0f,
            };

            penState = penState.WithButton(PenButton.Tip, HasButton(frame.Buttons, RemotePointerButtons.Primary));
            penState = penState.WithButton(PenButton.BarrelFirst, HasButton(frame.Buttons, RemotePointerButtons.Secondary));
            penState = penState.WithButton(PenButton.BarrelSecond, HasButton(frame.Buttons, RemotePointerButtons.Tertiary));
            penState = penState.WithButton(PenButton.BarrelThird, HasButton(frame.Buttons, RemotePointerButtons.Back));
            penState = penState.WithButton(PenButton.BarrelFourth, HasButton(frame.Buttons, RemotePointerButtons.Forward));

            InputSystem.QueueStateEvent(device, penState);
        }

        private static Vector2 ComputeAndStoreDelta(Vector2 pixelPosition, PointerRouteState routeState)
        {
            var delta = routeState.HasLastPosition ? pixelPosition - routeState.LastPosition : Vector2.zero;
            routeState.LastPosition = pixelPosition;
            routeState.HasLastPosition = true;
            return delta;
        }

        private static bool HasButton(RemotePointerButtons currentButtons, RemotePointerButtons mask)
        {
            return (currentButtons & mask) != 0;
        }

        private static TDevice EnsureDevice<TDevice>(ref TDevice device, string name) where TDevice : InputDevice
        {
            if (device == null)
            {
                device = InputSystem.GetDevice(name) as TDevice ??
                         InputSystem.AddDevice<TDevice>(name);
            }

            if (device != null && !device.enabled)
            {
                InputSystem.EnableDevice(device);
            }

            return device;
        }

        private static void ApplyButtonState(ButtonControl control, RemotePointerButtons currentButtons, RemotePointerButtons mask)
        {
            if (control == null)
            {
                return;
            }

            var pressed = (currentButtons & mask) != 0 ? 1f : 0f;
            InputSystem.QueueDeltaStateEvent(control, pressed);
        }
    }
}
