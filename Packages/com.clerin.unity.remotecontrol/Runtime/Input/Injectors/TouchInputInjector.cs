using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Clerin.UnityRemoteControl
{
    internal sealed class RemoteTouchEventTimeTranslator
    {
        private readonly Func<double> _nowRealtimeProvider;
        private readonly double _futureLeadToleranceSeconds;

        private bool _hasAnchor;
        private ulong _anchorRemoteTimestampMs;
        private double _anchorLocalTime;
        private bool _hasLastRemoteTimestamp;
        private ulong _lastRemoteTimestampMs;
        private bool _hasLastQueuedLocalTime;
        private double _lastQueuedLocalTime;

        internal RemoteTouchEventTimeTranslator(
            Func<double> nowRealtimeProvider,
            double futureLeadToleranceSeconds = 0.016d)
        {
            _nowRealtimeProvider = nowRealtimeProvider ?? throw new ArgumentNullException(nameof(nowRealtimeProvider));
            _futureLeadToleranceSeconds = futureLeadToleranceSeconds;
        }

        internal double Translate(ulong remoteTimestampMs)
        {
            var nowRealtime = _nowRealtimeProvider();
            double translatedTime;

            if (!_hasAnchor || (_hasLastRemoteTimestamp && remoteTimestampMs < _lastRemoteTimestampMs))
            {
                translatedTime = Reanchor(remoteTimestampMs, nowRealtime);
            }
            else
            {
                translatedTime = _anchorLocalTime + ((remoteTimestampMs - _anchorRemoteTimestampMs) / 1000d);
                if (translatedTime > nowRealtime + _futureLeadToleranceSeconds)
                {
                    translatedTime = Reanchor(remoteTimestampMs, nowRealtime);
                }
            }

            if (_hasLastQueuedLocalTime)
            {
                translatedTime = Math.Max(translatedTime, _lastQueuedLocalTime);
            }

            _hasLastRemoteTimestamp = true;
            _lastRemoteTimestampMs = remoteTimestampMs;
            _hasLastQueuedLocalTime = true;
            _lastQueuedLocalTime = translatedTime;
            return translatedTime;
        }

        internal void Reset()
        {
            _hasAnchor = false;
            _anchorRemoteTimestampMs = 0;
            _anchorLocalTime = 0d;
            _hasLastRemoteTimestamp = false;
            _lastRemoteTimestampMs = 0;
            _hasLastQueuedLocalTime = false;
            _lastQueuedLocalTime = 0d;
        }

        private double Reanchor(ulong remoteTimestampMs, double nowRealtime)
        {
            _hasAnchor = true;
            _anchorRemoteTimestampMs = remoteTimestampMs;
            _anchorLocalTime = nowRealtime;
            return nowRealtime;
        }
    }

    public sealed class TouchInputInjector
    {
        private Touchscreen _touchscreen;
        private readonly RemoteTouchEventTimeTranslator _eventTimeTranslator;

        public TouchInputInjector()
            : this(() => Time.realtimeSinceStartupAsDouble)
        {
        }

        internal TouchInputInjector(Func<double> nowRealtimeProvider)
        {
            _eventTimeTranslator = new RemoteTouchEventTimeTranslator(nowRealtimeProvider);
        }

        /// <summary>
        /// Maps normalized remote touches to current game view pixel coordinates.
        /// </summary>
        public void Inject(in RemoteTouchBatch batch)
        {
            EnsureDevice();
            if (_touchscreen == null || batch.Touches == null)
            {
                return;
            }

            var translatedEventTime = _eventTimeTranslator.Translate(batch.TimestampMs);
            var screenWidth = Mathf.Max(Screen.width, 1);
            var screenHeight = Mathf.Max(Screen.height, 1);
            for (var i = 0; i < batch.Touches.Length; i++)
            {
                var touch = batch.Touches[i];
                var state = new TouchState
                {
                    touchId = touch.TouchId,
                    phase = ToInputSystemPhase(touch.Phase),
                    position = RemoteInputCoordinateMapper.ToUnityScreenPosition(touch.XNorm, touch.YNorm),
                    pressure = touch.Pressure,
                    radius = new Vector2(
                        touch.RadiusXNorm * screenWidth,
                        touch.RadiusYNorm * screenHeight),
                };
                state.isIndirectTouch = (touch.Flags & RemoteTouchFlags.Indirect) != 0;
                InputSystem.QueueStateEvent(_touchscreen, state, translatedEventTime);
            }
        }

        internal void Reset()
        {
            _eventTimeTranslator.Reset();
        }

        private void EnsureDevice()
        {
            if (_touchscreen != null)
            {
                return;
            }

            _touchscreen = InputSystem.GetDevice<Touchscreen>();
            if (_touchscreen == null)
            {
                _touchscreen = InputSystem.AddDevice<Touchscreen>("RemoteTouchscreen");
            }

            if (_touchscreen != null && !_touchscreen.enabled)
            {
                InputSystem.EnableDevice(_touchscreen);
            }
        }

        private static UnityEngine.InputSystem.TouchPhase ToInputSystemPhase(UnityEngine.TouchPhase phase)
        {
            switch (phase)
            {
                case UnityEngine.TouchPhase.Began:
                    return UnityEngine.InputSystem.TouchPhase.Began;
                case UnityEngine.TouchPhase.Moved:
                    return UnityEngine.InputSystem.TouchPhase.Moved;
                case UnityEngine.TouchPhase.Stationary:
                    return UnityEngine.InputSystem.TouchPhase.Stationary;
                case UnityEngine.TouchPhase.Ended:
                    return UnityEngine.InputSystem.TouchPhase.Ended;
                case UnityEngine.TouchPhase.Canceled:
                    return UnityEngine.InputSystem.TouchPhase.Canceled;
                default:
                    return UnityEngine.InputSystem.TouchPhase.None;
            }
        }
    }
}
