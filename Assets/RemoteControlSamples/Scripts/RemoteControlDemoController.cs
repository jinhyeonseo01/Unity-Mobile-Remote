using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using InputTouchPhase = UnityEngine.InputSystem.TouchPhase;
using InputSystemGyroscope = UnityEngine.InputSystem.Gyroscope;

public sealed class RemoteControlDemoController : MonoBehaviour
{
    [Header("Scene References")]
    [SerializeField] private Transform focusObject;
    [SerializeField] private Transform orbitSphere;
    [SerializeField] private Transform orbitCapsule;
    [SerializeField] private Light directionalLight;
    [SerializeField] private Transform gyroVisualTarget;

    [Header("Animation")]
    [SerializeField] private float focusSpinSpeed = 24f;
    [SerializeField] private float orbitSpeedDeg = 28f;
    [SerializeField] private float orbitRadius = 2.2f;

    [Header("Locomotion")]
    [SerializeField] private float moveSpeed = 3.25f;
    [SerializeField] private float touchMoveRadiusRatio = 0.32f;
    [SerializeField] private float touchMoveDeadZone = 0.08f;

    [Header("Touch Camera Look")]
    [SerializeField] private float rightStickRadiusRatio = 0.24f;
    [SerializeField] private float rightStickDeadZone = 0.06f;
    [SerializeField] private float touchLookYawSpeed = 150f;
    [SerializeField] private float touchLookPitchSpeed = 110f;
    [SerializeField] private float minLookPitch = -35f;
    [SerializeField] private float maxLookPitch = 70f;

    [Header("Virtual Joystick UI")]
    [SerializeField] private bool showVirtualJoystickUi = true;
    [SerializeField] private bool showJoystickBaseWhenIdle = true;

    [Header("Virtual Joystick Scene References")]
    [SerializeField] private Canvas sceneJoystickCanvas;
    [SerializeField] private RectTransform sceneLeftBaseRect;
    [SerializeField] private RectTransform sceneLeftKnobRect;
    [SerializeField] private RectTransform sceneRightBaseRect;
    [SerializeField] private RectTransform sceneRightKnobRect;

    [Header("Sensor")]
    [SerializeField] private float lightTiltDegrees = 30f;
    [SerializeField] private float lightTiltLerp = 4f;
    [SerializeField] private float gyroRotationSpeed = 1f;
    [SerializeField] private float gyroRotationLerp = 10f;

    [Header("Camera Follow")]
    [SerializeField] private bool followFocusWithMainCamera = true;
    [SerializeField] private Vector3 cameraFollowOffset = new Vector3(0f, 3.4f, -8.5f);
    [SerializeField] private float cameraFollowLerp = 6f;
    [SerializeField] private float cameraLookHeight = 0.9f;

    private bool _enhancedTouchEnabledBySample;
    private Quaternion _lightBaseRotation;
    private Transform _mainCameraTransform;
    private Quaternion _gyroVisualRotation;
    private Vector2 _keyboardMoveInput;
    private Vector2 _touchMoveInput;
    private Vector2 _touchLookInput;
    private int _leftStickTouchId = -1;
    private int _rightStickTouchId = -1;
    private float _cameraOrbitYaw;
    private float _cameraOrbitPitch;
    private float _cameraOrbitRadius = 6f;
    private Canvas _joystickCanvas;
    private RectTransform _leftBaseRect;
    private RectTransform _leftKnobRect;
    private RectTransform _rightBaseRect;
    private RectTransform _rightKnobRect;
    private Image _leftBaseImage;
    private Image _leftKnobImage;
    private Image _rightBaseImage;
    private Image _rightKnobImage;

    private void Awake()
    {
        if (directionalLight != null)
        {
            _lightBaseRotation = directionalLight.transform.rotation;
        }

        _mainCameraTransform = Camera.main != null ? Camera.main.transform : null;
        InitializeCameraOrbitFromOffset(cameraFollowOffset);
        BindSceneJoystickUi();

        if (gyroVisualTarget != null)
        {
            _gyroVisualRotation = gyroVisualTarget.localRotation;
        }
    }

    private void OnEnable()
    {
        if (!EnhancedTouchSupport.enabled)
        {
            EnhancedTouchSupport.Enable();
            _enhancedTouchEnabledBySample = true;
        }
    }

    private void OnDisable()
    {
        if (_enhancedTouchEnabledBySample && EnhancedTouchSupport.enabled)
        {
            EnhancedTouchSupport.Disable();
            _enhancedTouchEnabledBySample = false;
        }
    }

    private void Update()
    {
        AnimateObjects();
        ReadKeyboardMoveInput();
        ReadTouchControlInput();
        ApplyTouchLookRotation();
        ApplyMovement();
        ApplySensorLightTilt();
        ApplyGyroscopeVisual();
        UpdateCameraFollow();
        UpdateVirtualJoystickUi();
    }

    private void AnimateObjects()
    {
        var center = focusObject != null ? focusObject.position : Vector3.zero;

        if (focusObject != null)
        {
            focusObject.Rotate(Vector3.up, focusSpinSpeed * Time.deltaTime, Space.World);
        }

        var t = Time.time * orbitSpeedDeg;
        var radians = t * Mathf.Deg2Rad;

        if (orbitSphere != null)
        {
            var y = center.y + 1.1f + Mathf.Sin(Time.time * 1.3f) * 0.25f;
            orbitSphere.position = center + new Vector3(Mathf.Cos(radians) * orbitRadius, y - center.y, Mathf.Sin(radians) * orbitRadius);
        }

        if (orbitCapsule != null)
        {
            var opposite = radians + Mathf.PI;
            var y = center.y + 1.1f + Mathf.Sin(Time.time * 1.1f + 1.7f) * 0.25f;
            orbitCapsule.position = center + new Vector3(Mathf.Cos(opposite) * orbitRadius, y - center.y, Mathf.Sin(opposite) * orbitRadius);

            if (!HasGyroSignal())
            {
                orbitCapsule.Rotate(Vector3.up, (focusSpinSpeed * 0.75f) * Time.deltaTime, Space.World);
            }
        }
    }

    private void ReadKeyboardMoveInput()
    {
        _keyboardMoveInput = Vector2.zero;
        var keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed)
        {
            _keyboardMoveInput.y += 1f;
        }

        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed)
        {
            _keyboardMoveInput.y -= 1f;
        }

        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed)
        {
            _keyboardMoveInput.x += 1f;
        }

        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed)
        {
            _keyboardMoveInput.x -= 1f;
        }

        _keyboardMoveInput = Vector2.ClampMagnitude(_keyboardMoveInput, 1f);
    }

    private void ReadTouchControlInput()
    {
        _touchMoveInput = Vector2.zero;
        _touchLookInput = Vector2.zero;

        var touches = Touch.activeTouches;
        if (touches.Count == 0)
        {
            ClearTouchStickState();
            return;
        }

        for (var i = 0; i < touches.Count; i++)
        {
            var touch = touches[i];
            if (touch.phase != InputTouchPhase.Ended && touch.phase != InputTouchPhase.Canceled)
            {
                continue;
            }

            if (touch.touchId == _leftStickTouchId)
            {
                _leftStickTouchId = -1;
            }

            if (touch.touchId == _rightStickTouchId)
            {
                _rightStickTouchId = -1;
            }
        }

        var horizontalSplit = Screen.width * 0.5f;
        for (var i = 0; i < touches.Count; i++)
        {
            var touch = touches[i];
            if (touch.phase == InputTouchPhase.Ended || touch.phase == InputTouchPhase.Canceled)
            {
                continue;
            }

            if (_leftStickTouchId < 0 && touch.screenPosition.x <= horizontalSplit)
            {
                _leftStickTouchId = touch.touchId;
                continue;
            }

            if (_rightStickTouchId < 0 && touch.screenPosition.x > horizontalSplit)
            {
                _rightStickTouchId = touch.touchId;
            }
        }

        if (_leftStickTouchId >= 0)
        {
            var leftTouchFound = false;
            for (var i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId != _leftStickTouchId)
                {
                    continue;
                }

                if (touch.phase == InputTouchPhase.Ended || touch.phase == InputTouchPhase.Canceled)
                {
                    break;
                }

                leftTouchFound = true;
                _touchMoveInput = EvaluateVirtualStick(
                    touch.screenPosition,
                    ResolveSceneJoystickOrigin(_leftBaseRect, isLeft: true),
                    touchMoveRadiusRatio,
                    touchMoveDeadZone,
                    _leftBaseRect);
                break;
            }

            if (!leftTouchFound)
            {
                _leftStickTouchId = -1;
            }
        }

        if (_rightStickTouchId >= 0)
        {
            var rightTouchFound = false;
            for (var i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId != _rightStickTouchId)
                {
                    continue;
                }

                if (touch.phase == InputTouchPhase.Ended || touch.phase == InputTouchPhase.Canceled)
                {
                    break;
                }

                rightTouchFound = true;
                _touchLookInput = EvaluateVirtualStick(
                    touch.screenPosition,
                    ResolveSceneJoystickOrigin(_rightBaseRect, isLeft: false),
                    rightStickRadiusRatio,
                    rightStickDeadZone,
                    _rightBaseRect);
                break;
            }

            if (!rightTouchFound)
            {
                _rightStickTouchId = -1;
            }
        }
    }

    private void ApplyTouchLookRotation()
    {
        if (!followFocusWithMainCamera || _touchLookInput.sqrMagnitude <= 0.0001f || focusObject == null)
        {
            return;
        }

        _cameraOrbitYaw += _touchLookInput.x * touchLookYawSpeed * Time.deltaTime;
        _cameraOrbitPitch -= _touchLookInput.y * touchLookPitchSpeed * Time.deltaTime;
        _cameraOrbitPitch = Mathf.Clamp(_cameraOrbitPitch, minLookPitch, maxLookPitch);
        UpdateCameraOrbitOffset();
    }

    private void ApplyMovement()
    {
        if (focusObject == null)
        {
            return;
        }

        var input = Vector2.ClampMagnitude(_keyboardMoveInput + _touchMoveInput, 1f);
        if (input.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        var move = ResolveMovementVector(input);
        focusObject.position += move * (moveSpeed * Time.deltaTime);
    }

    private Vector3 ResolveMovementVector(Vector2 input)
    {
        if (_mainCameraTransform == null)
        {
            return new Vector3(input.x, 0f, input.y);
        }

        var forward = _mainCameraTransform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            forward = Vector3.forward;
        }
        else
        {
            forward.Normalize();
        }

        var right = _mainCameraTransform.right;
        right.y = 0f;
        if (right.sqrMagnitude <= 0.0001f)
        {
            right = Vector3.right;
        }
        else
        {
            right.Normalize();
        }

        return right * input.x + forward * input.y;
    }

    private void ApplySensorLightTilt()
    {
        if (directionalLight == null)
        {
            return;
        }

        var accelerometer = Accelerometer.current;
        if (accelerometer == null)
        {
            return;
        }

        var accel = accelerometer.acceleration.ReadValue();
        var pitch = Mathf.Clamp(-accel.y * lightTiltDegrees, -lightTiltDegrees, lightTiltDegrees);
        var roll = Mathf.Clamp(accel.x * lightTiltDegrees, -lightTiltDegrees, lightTiltDegrees);
        var target = _lightBaseRotation * Quaternion.Euler(pitch, 0f, roll);

        directionalLight.transform.rotation = Quaternion.Slerp(
            directionalLight.transform.rotation,
            target,
            Mathf.Clamp01(lightTiltLerp * Time.deltaTime));
    }

    private void ApplyGyroscopeVisual()
    {
        if (gyroVisualTarget == null)
        {
            return;
        }

        var gyroscope = InputSystemGyroscope.current;
        if (gyroscope == null)
        {
            return;
        }

        var angularVelocity = gyroscope.angularVelocity.ReadValue();
        if (angularVelocity.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        var deltaDegrees = angularVelocity * Mathf.Rad2Deg * Mathf.Max(0.01f, gyroRotationSpeed) * Time.deltaTime;
        var deltaRotation = Quaternion.Euler(-deltaDegrees.x, -deltaDegrees.y, deltaDegrees.z);
        _gyroVisualRotation = deltaRotation * _gyroVisualRotation;

        gyroVisualTarget.localRotation = Quaternion.Slerp(
            gyroVisualTarget.localRotation,
            _gyroVisualRotation,
            Mathf.Clamp01(gyroRotationLerp * Time.deltaTime));
    }

    private bool HasGyroSignal()
    {
        var gyroscope = InputSystemGyroscope.current;
        if (gyroscope == null)
        {
            return false;
        }

        return gyroscope.angularVelocity.ReadValue().sqrMagnitude > 0.0004f;
    }

    private void UpdateCameraFollow()
    {
        if (!followFocusWithMainCamera || focusObject == null)
        {
            return;
        }

        if (_mainCameraTransform == null)
        {
            var mainCamera = Camera.main;
            if (mainCamera == null)
            {
                return;
            }

            _mainCameraTransform = mainCamera.transform;
        }

        var targetPosition = focusObject.position + cameraFollowOffset;
        _mainCameraTransform.position = Vector3.Lerp(
            _mainCameraTransform.position,
            targetPosition,
            Mathf.Clamp01(cameraFollowLerp * Time.deltaTime));

        var lookTarget = focusObject.position + Vector3.up * cameraLookHeight;
        var lookDirection = lookTarget - _mainCameraTransform.position;
        if (lookDirection.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        var targetRotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
        _mainCameraTransform.rotation = Quaternion.Slerp(
            _mainCameraTransform.rotation,
            targetRotation,
            Mathf.Clamp01(cameraFollowLerp * Time.deltaTime));
    }

    private void ClearTouchStickState()
    {
        _leftStickTouchId = -1;
        _rightStickTouchId = -1;
    }

    private static Vector2 EvaluateVirtualStick(
        Vector2 currentPosition,
        Vector2 stickOrigin,
        float radiusRatio,
        float deadZone,
        RectTransform baseRect = null)
    {
        var radius = ResolveStickRadiusPx(radiusRatio, baseRect);
        var normalized = Vector2.ClampMagnitude((currentPosition - stickOrigin) / radius, 1f);
        var magnitude = normalized.magnitude;
        if (magnitude <= deadZone)
        {
            return Vector2.zero;
        }

        var remapped = (magnitude - deadZone) / Mathf.Max(0.0001f, 1f - deadZone);
        return normalized.normalized * Mathf.Clamp01(remapped);
    }

    private void InitializeCameraOrbitFromOffset(Vector3 offset)
    {
        if (offset.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        _cameraOrbitRadius = Mathf.Max(1f, offset.magnitude);
        var planar = new Vector2(offset.x, offset.z);
        _cameraOrbitYaw = Mathf.Atan2(planar.x, planar.y) * Mathf.Rad2Deg;
        var planarMagnitude = Mathf.Max(0.0001f, planar.magnitude);
        _cameraOrbitPitch = Mathf.Atan2(offset.y, planarMagnitude) * Mathf.Rad2Deg;
        _cameraOrbitPitch = Mathf.Clamp(_cameraOrbitPitch, minLookPitch, maxLookPitch);
        UpdateCameraOrbitOffset();
    }

    private void UpdateCameraOrbitOffset()
    {
        var orbitRotation = Quaternion.Euler(_cameraOrbitPitch, _cameraOrbitYaw, 0f);
        cameraFollowOffset = orbitRotation * (Vector3.back * _cameraOrbitRadius);
    }

    private void BindSceneJoystickUi()
    {
        if (sceneJoystickCanvas == null || sceneLeftBaseRect == null || sceneLeftKnobRect == null || sceneRightBaseRect == null || sceneRightKnobRect == null)
        {
            return;
        }

        var leftBaseImage = sceneLeftBaseRect.GetComponent<Image>();
        var leftKnobImage = sceneLeftKnobRect.GetComponent<Image>();
        var rightBaseImage = sceneRightBaseRect.GetComponent<Image>();
        var rightKnobImage = sceneRightKnobRect.GetComponent<Image>();
        if (leftBaseImage == null || leftKnobImage == null || rightBaseImage == null || rightKnobImage == null)
        {
            return;
        }

        _joystickCanvas = sceneJoystickCanvas;
        _leftBaseRect = sceneLeftBaseRect;
        _leftKnobRect = sceneLeftKnobRect;
        _rightBaseRect = sceneRightBaseRect;
        _rightKnobRect = sceneRightKnobRect;
        _leftBaseImage = leftBaseImage;
        _leftKnobImage = leftKnobImage;
        _rightBaseImage = rightBaseImage;
        _rightKnobImage = rightKnobImage;
        ConfigureBoundJoystickUi();
    }

    private void ConfigureBoundJoystickUi()
    {
        _leftBaseImage.raycastTarget = false;
        _leftKnobImage.raycastTarget = false;
        _rightBaseImage.raycastTarget = false;
        _rightKnobImage.raycastTarget = false;
    }

    private void UpdateVirtualJoystickUi()
    {
        BindSceneJoystickUi();
        if (_joystickCanvas == null)
        {
            return;
        }

        _joystickCanvas.enabled = showVirtualJoystickUi;
        if (!showVirtualJoystickUi)
        {
            return;
        }

        UpdateSingleJoystickUi(
            active: _leftStickTouchId >= 0,
            currentInput: _touchMoveInput,
            ratio: touchMoveRadiusRatio,
            baseRect: _leftBaseRect,
            knobRect: _leftKnobRect,
            baseImage: _leftBaseImage,
            knobImage: _leftKnobImage);

        UpdateSingleJoystickUi(
            active: _rightStickTouchId >= 0,
            currentInput: _touchLookInput,
            ratio: rightStickRadiusRatio,
            baseRect: _rightBaseRect,
            knobRect: _rightKnobRect,
            baseImage: _rightBaseImage,
            knobImage: _rightKnobImage);
    }

    private void UpdateSingleJoystickUi(
        bool active,
        Vector2 currentInput,
        float ratio,
        RectTransform baseRect,
        RectTransform knobRect,
        Image baseImage,
        Image knobImage)
    {
        if (baseRect == null || knobRect == null || baseImage == null || knobImage == null)
        {
            return;
        }

        var shouldShow = active || showJoystickBaseWhenIdle;
        baseRect.gameObject.SetActive(shouldShow);
        knobRect.gameObject.SetActive(shouldShow);
        if (!shouldShow)
        {
            return;
        }

        var travelRadius = ResolveStickTravelRadiusPx(ratio, baseRect, knobRect);
        knobRect.anchoredPosition = ResolveKnobAnchoredOrigin(baseRect, knobRect) + (currentInput * travelRadius);
    }

    private static Vector2 ResolveSceneJoystickOrigin(RectTransform baseRect, bool isLeft)
    {
        if (baseRect != null)
        {
            return RectTransformUtility.WorldToScreenPoint(null, baseRect.position);
        }

        var x = isLeft ? Screen.width * 0.22f : Screen.width * 0.78f;
        var y = Screen.height * 0.22f;
        return new Vector2(x, y);
    }

    private static float ResolveStickRadiusPx(float ratio, RectTransform baseRect = null)
    {
        if (baseRect != null)
        {
            var rect = baseRect.rect;
            if (rect.width > 0f && rect.height > 0f)
            {
                return Mathf.Min(rect.width, rect.height) * 0.5f;
            }
        }

        var safeRatio = Mathf.Clamp(ratio, 0.1f, 0.45f);
        return Mathf.Max(90f, Mathf.Min(Screen.width, Screen.height) * safeRatio);
    }

    private static float ResolveStickTravelRadiusPx(float ratio, RectTransform baseRect, RectTransform knobRect)
    {
        var baseRadius = ResolveStickRadiusPx(ratio, baseRect);
        if (knobRect == null)
        {
            return baseRadius;
        }

        var knobRectSize = knobRect.rect;
        if (knobRectSize.width <= 0f || knobRectSize.height <= 0f)
        {
            return baseRadius;
        }

        var knobRadius = Mathf.Min(knobRectSize.width, knobRectSize.height) * 0.5f;
        return Mathf.Max(0f, baseRadius - knobRadius);
    }

    private static Vector2 ResolveKnobAnchoredOrigin(RectTransform baseRect, RectTransform knobRect)
    {
        if (baseRect == null || knobRect == null)
        {
            return Vector2.zero;
        }

        if (knobRect.parent == baseRect)
        {
            return Vector2.zero;
        }

        return baseRect.anchoredPosition;
    }

}
