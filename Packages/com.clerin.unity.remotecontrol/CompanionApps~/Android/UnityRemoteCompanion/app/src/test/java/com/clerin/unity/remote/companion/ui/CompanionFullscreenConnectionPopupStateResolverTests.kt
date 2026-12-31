package com.clerin.unity.remote.companion.ui

import com.clerin.unity.remote.companion.session.CompanionStandbyLoop
import org.junit.Assert.assertEquals
import org.junit.Test

class CompanionFullscreenConnectionPopupStateResolverTests {
    @Test
    fun resolve_hidesWhenFullscreenIsInactive() {
        val state = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = false,
            hasActiveRtcSession = false,
            standbyPhase = CompanionStandbyLoop.Phase.IDLE,
            isControlConnectInFlight = false,
            isSessionClientConnected = false,
            isAwaitingHostHandshake = false,
            isFastReconnectWindow = false
        )

        assertEquals(CompanionFullscreenConnectionPopupState.HIDDEN, state)
    }

    @Test
    fun resolve_hidesWhenRtcSessionIsActive() {
        val state = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = true,
            hasActiveRtcSession = true,
            standbyPhase = CompanionStandbyLoop.Phase.SEARCHING,
            isControlConnectInFlight = true,
            isSessionClientConnected = true,
            isAwaitingHostHandshake = true,
            isFastReconnectWindow = true
        )

        assertEquals(CompanionFullscreenConnectionPopupState.HIDDEN, state)
    }

    @Test
    fun resolve_waitingForStandbySearchAndHandshakeStates() {
        val standbySearch = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = true,
            hasActiveRtcSession = false,
            standbyPhase = CompanionStandbyLoop.Phase.SEARCHING,
            isControlConnectInFlight = false,
            isSessionClientConnected = false,
            isAwaitingHostHandshake = false,
            isFastReconnectWindow = false
        )
        val handshakeWait = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = true,
            hasActiveRtcSession = false,
            standbyPhase = CompanionStandbyLoop.Phase.IDLE,
            isControlConnectInFlight = false,
            isSessionClientConnected = true,
            isAwaitingHostHandshake = true,
            isFastReconnectWindow = false
        )

        assertEquals(CompanionFullscreenConnectionPopupState.WAITING, standbySearch)
        assertEquals(CompanionFullscreenConnectionPopupState.WAITING, handshakeWait)
    }

    @Test
    fun resolve_retryingWinsDuringFastReconnectWindow() {
        val state = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = true,
            hasActiveRtcSession = false,
            standbyPhase = CompanionStandbyLoop.Phase.SEARCHING,
            isControlConnectInFlight = true,
            isSessionClientConnected = false,
            isAwaitingHostHandshake = false,
            isFastReconnectWindow = true
        )

        assertEquals(CompanionFullscreenConnectionPopupState.RETRYING, state)
    }

    @Test
    fun resolve_disconnectedWhenFullscreenIsIdleAndSessionIsDown() {
        val state = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = true,
            hasActiveRtcSession = false,
            standbyPhase = CompanionStandbyLoop.Phase.IDLE,
            isControlConnectInFlight = false,
            isSessionClientConnected = false,
            isAwaitingHostHandshake = false,
            isFastReconnectWindow = false
        )

        assertEquals(CompanionFullscreenConnectionPopupState.DISCONNECTED, state)
    }

    @Test
    fun resolve_hidesWhenControlRouteIsConnectedAndIdle() {
        val state = CompanionFullscreenConnectionPopupStateResolver.resolve(
            fullscreenActive = true,
            hasActiveRtcSession = false,
            standbyPhase = CompanionStandbyLoop.Phase.IDLE,
            isControlConnectInFlight = false,
            isSessionClientConnected = true,
            isAwaitingHostHandshake = false,
            isFastReconnectWindow = false
        )

        assertEquals(CompanionFullscreenConnectionPopupState.HIDDEN, state)
    }
}
