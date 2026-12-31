package com.clerin.unity.remote.companion

internal object CompanionAppConfig {
    const val defaultHostPort = 19090
    const val minAllowedManualPort = 1024
    const val maxAllowedManualPort = 65535
    const val verboseControlLogs = false
    const val logTag = "UnityRemoteCompanion"
    const val maxErrorTelemetryPayloadChars = 1400

    object Timing {
        const val probeTimeoutMs = 140
        const val standbyHandshakeTimeoutMs = 900L
        const val streamingReconnectHandshakeTimeoutMs = 2500L
        const val loopbackHandshakeBackoffMs = 1800L
        const val loopbackConnectFailureBackoffMs = 240L
        const val standbyStartupBurstWindowMs = 1400L
        const val defaultHelloRefreshDelayMs = 120L
        const val configChangeHelloRefreshDelayMs = 180L
        const val fullscreenOrientationApplyTimeoutMs = 550L
        const val hiddenOverlayBackExitDoubleTapWindowMs = 450L
        const val standbyConnectedPollDelayMs = 240L
        const val standbyReconnectDelayMs = 260L
        const val standbyIdleDelayMs = 260L
        const val standbyErrorBackoffDelayMs = 450L
        const val expectedDisconnectSuppressionWindowMs = 2000L
        const val standbyHeartbeatIntervalMs = 500L
        const val streamingHeartbeatIntervalMs = 1000L
        const val controlRouteStaleTimeoutMs = 7000L
        const val streamingControlRouteStaleTimeoutMs = 12000L
        const val fastReconnectWindowMs = 4000L
        const val fastReconnectLoopDelayMs = 240L
        const val fastReconnectErrorBackoffDelayMs = 450L
        const val fastDiscoveryTimeoutMs = 320
        const val fastDiscoveryAttempts = 2
        const val pongRenderWaitTimeoutMs = 140L
        const val loopbackPortCandidateCount = 6
        const val discoveryPortOffset = 1
        const val discoveryPortCandidateCount = 6
        const val discoveryTimeoutMs = 320
        const val discoveryAttempts = 2
    }

    object Network {
        const val usbLoopbackHost = "127.0.0.1"
        const val emulatorLoopbackHost = "10.0.2.2"
    }

    object Runtime {
        const val minVideoBufferFrames = 0
        const val maxVideoBufferFrames = 8
        const val defaultTargetPlayoutFps = 60
        const val maxPendingRtcTelemetryEvents = 96
    }

    object Protocol {
        const val msgPing = "ping"
        const val msgPong = "pong"
        const val msgHeartbeat = "heartbeat"
        const val msgClientDisconnect = "client_disconnect"
        const val msgTelemetryEvent = "telemetry_event"
    }

    object Input {
        const val keyActionDown = 0
        const val keyActionUp = 1
        const val pointerActionMove = 0
        const val pointerActionButtonDown = 1
        const val pointerActionButtonUp = 2
        const val pointerActionScroll = 3
        const val pointerSourceUnknown = 0
        const val pointerSourceMouse = 1
        const val pointerSourceStylus = 2
        const val pointerSourceTouchpad = 3
        const val pointerButtonPrimary = 1 shl 0
        const val pointerButtonSecondary = 1 shl 1
        const val pointerButtonTertiary = 1 shl 2
        const val pointerButtonBack = 1 shl 3
        const val pointerButtonForward = 1 shl 4
        const val gamepadButtonSouth = 1 shl 0
        const val gamepadButtonEast = 1 shl 1
        const val gamepadButtonWest = 1 shl 2
        const val gamepadButtonNorth = 1 shl 3
        const val gamepadButtonLeftShoulder = 1 shl 4
        const val gamepadButtonRightShoulder = 1 shl 5
        const val gamepadButtonLeftStick = 1 shl 6
        const val gamepadButtonRightStick = 1 shl 7
        const val gamepadButtonStart = 1 shl 8
        const val gamepadButtonSelect = 1 shl 9
        const val gamepadButtonDpadUp = 1 shl 10
        const val gamepadButtonDpadDown = 1 shl 11
        const val gamepadButtonDpadLeft = 1 shl 12
        const val gamepadButtonDpadRight = 1 shl 13
    }

    object Preferences {
        const val deviceIdPrefsName = "unity_remote_companion_prefs"
        const val deviceIdPrefsKey = "stable_device_id"
        const val uiPrefsName = "unity_remote_companion_ui_prefs"
        const val floatingAnchorXRatioKey = "floating_anchor_x_ratio"
        const val floatingAnchorYRatioKey = "floating_anchor_y_ratio"
        const val lastFullscreenModeKey = "last_fullscreen_mode"
        const val legacyDefaultAnchorXRatio = 0.88f
        const val legacyDefaultAnchorYRatio = 0.78f
        const val defaultAnchorXRatio = 0.04f
        const val defaultAnchorYRatio = 0.06f
    }
}
