using System.Collections.Concurrent;
using System.Threading;

namespace Clerin.UnityRemoteControl
{
    /// <summary>
    /// Routes binary input frames to touch/sensor injectors with sequence de-duplication.
    /// </summary>
    public sealed class RemoteInputRouter : IInputInjectionService
    {
        private readonly ConcurrentQueue<RemoteTouchBatch> _touchQueue = new ConcurrentQueue<RemoteTouchBatch>();
        private readonly ConcurrentQueue<RemoteKeyFrame> _keyQueue = new ConcurrentQueue<RemoteKeyFrame>();
        private readonly ConcurrentQueue<RemotePointerFrame> _pointerQueue = new ConcurrentQueue<RemotePointerFrame>();
        private readonly TouchInputInjector _touchInjector = new TouchInputInjector();
        private readonly KeyboardInputInjector _keyboardInjector = new KeyboardInputInjector();
        private readonly MouseInputInjector _mouseInjector = new MouseInputInjector();
        private readonly GamepadInputInjector _gamepadInjector = new GamepadInputInjector();
        private readonly SensorInputInjector _sensorInjector = new SensorInputInjector();
        private readonly ITouchQueuePolicy _touchQueuePolicy = new DropOldestTouchQueuePolicy();
        private readonly IPointerQueuePolicy _pointerQueuePolicy = new PreserveButtonPointerQueuePolicy();
        private readonly LatestValueLatch<RemoteSensorFrame> _latestSensorFrame = new LatestValueLatch<RemoteSensorFrame>();
        private readonly LatestValueLatch<RemoteGamepadFrame> _latestGamepadFrame = new LatestValueLatch<RemoteGamepadFrame>();

        private int _maxQueuedTouchBatches = 128;
        private int _queuedTouchCount;
        private int _maxQueuedPointerFrames = 512;
        private int _queuedPointerCount;
        private int _queuedKeyCount;
        private uint _lastKeySequence;
        private uint _lastPointerSequence;
        private uint _lastGamepadSequence;
        private uint _lastTouchSequence;
        private uint _lastSensorSequence;
        private bool _sensorInjectionEnabled = true;

        public void EnqueueBinary(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
            {
                return;
            }

            if (!InputBinaryProtocol.TryParse(payload, out var parsed))
            {
                return;
            }

            if (parsed.Type == RemoteInputMessageType.TouchBatch)
            {
                EnqueueTouchPayload(parsed.TouchBatch);
            }
            else if (parsed.Type == RemoteInputMessageType.SensorFrame)
            {
                EnqueueLatestSensorPayload(parsed.SensorFrame);
            }
            else if (parsed.Type == RemoteInputMessageType.KeyEvent)
            {
                EnqueueKeyPayload(parsed.KeyFrame);
            }
            else if (parsed.Type == RemoteInputMessageType.PointerEvent)
            {
                EnqueuePointerPayload(parsed.PointerFrame);
            }
            else if (parsed.Type == RemoteInputMessageType.GamepadState)
            {
                EnqueueLatestGamepadPayload(parsed.GamepadFrame);
            }
        }

        public void EnqueueTouchBatch(RemoteTouchBatch batch)
        {
            if (batch.Sequence <= _lastTouchSequence)
            {
                return;
            }
            _lastTouchSequence = batch.Sequence;
            _touchInjector.Inject(batch);
        }

        public void EnqueueKeyFrame(RemoteKeyFrame frame)
        {
            if (frame.Sequence <= _lastKeySequence)
            {
                return;
            }

            _lastKeySequence = frame.Sequence;
            _keyboardInjector.Inject(frame);
        }

        public void EnqueuePointerFrame(RemotePointerFrame frame)
        {
            if (frame.Sequence <= _lastPointerSequence)
            {
                return;
            }

            _lastPointerSequence = frame.Sequence;
            _mouseInjector.Inject(frame);
        }

        public void EnqueueSensorFrame(RemoteSensorFrame frame)
        {
            if (!_sensorInjectionEnabled)
            {
                return;
            }

            if (frame.Sequence <= _lastSensorSequence)
            {
                return;
            }
            _lastSensorSequence = frame.Sequence;
            _sensorInjector.Inject(frame);
        }

        public void EnqueueGamepadFrame(RemoteGamepadFrame frame)
        {
            if (frame.Sequence <= _lastGamepadSequence)
            {
                return;
            }

            _lastGamepadSequence = frame.Sequence;
            _gamepadInjector.Inject(frame);
        }

        /// <summary>
        /// Enables/disables sensor injection at runtime based on host settings.
        /// </summary>
        public void SetSensorInjectionEnabled(bool enabled)
        {
            _sensorInjectionEnabled = enabled;
        }

        /// <summary>
        /// Sets touch queue capacity to bound latency under burst traffic.
        /// </summary>
        public void SetMaxQueuedTouchBatches(int maxQueuedTouchBatches)
        {
            _maxQueuedTouchBatches = maxQueuedTouchBatches < 16 ? 16 : maxQueuedTouchBatches;
        }

        /// <summary>
        /// Clears per-session sequencing so newly connected devices are not treated as stale.
        /// </summary>
        public void ResetSessionState()
        {
            _lastKeySequence = 0;
            _lastPointerSequence = 0;
            _lastGamepadSequence = 0;
            _lastTouchSequence = 0;
            _lastSensorSequence = 0;
            _keyboardInjector.Reset();
            _mouseInjector.Reset();
            _touchInjector.Reset();
            ClearQueuedKeys();
            ClearQueuedPointers();
            ClearQueuedTouches();
            _latestSensorFrame.Clear();
            _latestGamepadFrame.Clear();
        }

        public void Update()
        {
            while (_keyQueue.TryDequeue(out var keyFrame))
            {
                Interlocked.Decrement(ref _queuedKeyCount);
                EnqueueKeyFrame(keyFrame);
            }

            while (_pointerQueue.TryDequeue(out var pointerFrame))
            {
                Interlocked.Decrement(ref _queuedPointerCount);
                EnqueuePointerFrame(pointerFrame);
            }

            // Drain full touch queue each tick to keep interaction latency bounded.
            while (_touchQueue.TryDequeue(out var batch))
            {
                Interlocked.Decrement(ref _queuedTouchCount);
                EnqueueTouchBatch(batch);
            }

            if (TryConsumeLatestSensorFrame(out var latestSensorFrame))
            {
                EnqueueSensorFrame(latestSensorFrame);
            }

            if (TryConsumeLatestGamepadFrame(out var latestGamepadFrame))
            {
                EnqueueGamepadFrame(latestGamepadFrame);
            }
        }

        private void EnqueueTouchPayload(RemoteTouchBatch batch)
        {
            _touchQueuePolicy.Enqueue(_touchQueue, batch, _maxQueuedTouchBatches, ref _queuedTouchCount);
        }

        private void EnqueueKeyPayload(RemoteKeyFrame frame)
        {
            _keyQueue.Enqueue(frame);
            Interlocked.Increment(ref _queuedKeyCount);
        }

        private void EnqueuePointerPayload(RemotePointerFrame frame)
        {
            _pointerQueuePolicy.Enqueue(_pointerQueue, frame, _maxQueuedPointerFrames, ref _queuedPointerCount);
        }

        private void EnqueueLatestSensorPayload(RemoteSensorFrame frame)
        {
            // Sensor frames are high-rate; only the latest value is relevant for responsiveness.
            _latestSensorFrame.SetLatest(frame);
        }

        private void EnqueueLatestGamepadPayload(RemoteGamepadFrame frame)
        {
            // Gamepad axis stream is high-rate; latest state is sufficient.
            _latestGamepadFrame.SetLatest(frame);
        }

        private bool TryConsumeLatestSensorFrame(out RemoteSensorFrame frame)
        {
            return _latestSensorFrame.TryConsume(out frame);
        }

        private bool TryConsumeLatestGamepadFrame(out RemoteGamepadFrame frame)
        {
            return _latestGamepadFrame.TryConsume(out frame);
        }

        private void ClearQueuedKeys()
        {
            while (_keyQueue.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _queuedKeyCount);
            }
        }

        private void ClearQueuedPointers()
        {
            while (_pointerQueue.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _queuedPointerCount);
            }
        }

        private void ClearQueuedTouches()
        {
            while (_touchQueue.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _queuedTouchCount);
            }
        }
    }
}
