package com.clerin.unity.remote.companion.ui

import com.clerin.unity.remote.companion.session.CompanionStandbyLoop

internal enum class CompanionFullscreenConnectionPopupState {
    HIDDEN,
    DISCONNECTED,
    WAITING,
    RETRYING
}

internal data class CompanionFullscreenConnectionPopupContent(
    val title: String,
    val message: String
)

internal object CompanionFullscreenConnectionPopupStateResolver {
    fun resolve(
        fullscreenActive: Boolean,
        hasActiveRtcSession: Boolean,
        standbyPhase: CompanionStandbyLoop.Phase,
        isControlConnectInFlight: Boolean,
        isSessionClientConnected: Boolean,
        isAwaitingHostHandshake: Boolean,
        isFastReconnectWindow: Boolean
    ): CompanionFullscreenConnectionPopupState {
        if (!fullscreenActive || hasActiveRtcSession) {
            return CompanionFullscreenConnectionPopupState.HIDDEN
        }

        if (isSessionClientConnected &&
            !isAwaitingHostHandshake &&
            !isControlConnectInFlight &&
            standbyPhase == CompanionStandbyLoop.Phase.IDLE &&
            !isFastReconnectWindow
        ) {
            return CompanionFullscreenConnectionPopupState.HIDDEN
        }

        if (isFastReconnectWindow) {
            return CompanionFullscreenConnectionPopupState.RETRYING
        }

        if (standbyPhase == CompanionStandbyLoop.Phase.SEARCHING ||
            isControlConnectInFlight ||
            (isSessionClientConnected && isAwaitingHostHandshake)
        ) {
            return CompanionFullscreenConnectionPopupState.WAITING
        }

        return CompanionFullscreenConnectionPopupState.DISCONNECTED
    }
}
