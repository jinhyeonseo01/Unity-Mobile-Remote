package com.clerin.unity.remote.companion.session

import com.clerin.unity.remote.companion.protocol.ControlMessage
import org.junit.Assert.assertEquals
import org.junit.Test

class CompanionControlMessageRouterTests {
    @Test
    fun route_dispatchesTypedSessionMessagesToDedicatedCallbacks() {
        val routed = mutableListOf<String>()
        val router = createRouter(routed)

        router.route(ControlMessage(type = "host_state", hostState = "standby"))
        router.route(ControlMessage(type = "start_session", sessionId = "session-a"))
        router.route(ControlMessage(type = "lease_granted", sessionId = "session-a"))
        router.route(ControlMessage(type = "offer", sdp = "offer-sdp"))
        router.route(ControlMessage(type = "ice_candidate", candidate = "candidate-a"))
        router.route(ControlMessage(type = "error", error = "boom"))

        assertEquals(
            listOf(
                "host_state:standby",
                "start_session:session-a",
                "lease_granted:session-a",
                "offer:offer-sdp",
                "ice_candidate:candidate-a",
                "error:boom"
            ),
            routed
        )
    }

    @Test
    fun route_preservesCanonicalHostSessionOrdering_forLeaseStartAndOffer() {
        val routed = mutableListOf<String>()
        val router = createRouter(routed)

        router.route(ControlMessage(type = "lease_granted", sessionId = "session-a"))
        router.route(ControlMessage(type = "start_session", sessionId = "session-a"))
        router.route(ControlMessage(type = "offer", sessionId = "session-a", sdp = "offer-sdp"))

        assertEquals(
            listOf(
                "lease_granted:session-a",
                "start_session:session-a",
                "offer:offer-sdp"
            ),
            routed
        )
    }

    @Test
    fun route_groupsStopVariantsAndFallsBackToUnhandled() {
        val routed = mutableListOf<String>()
        val router = createRouter(routed)

        router.route(ControlMessage(type = "stop_session"))
        router.route(ControlMessage(type = "lease_revoked"))
        router.route(ControlMessage(type = "custom_event", telemetryType = "noop"))

        assertEquals(
            listOf(
                "stop_or_lease_revoked",
                "stop_or_lease_revoked",
                "unhandled:custom_event"
            ),
            routed
        )
    }

    private fun createRouter(routed: MutableList<String>): CompanionControlMessageRouter {
        return CompanionControlMessageRouter(
            onHostState = { message -> routed += "host_state:${message.hostState}" },
            onStartSession = { message -> routed += "start_session:${message.sessionId}" },
            onLeaseGranted = { message -> routed += "lease_granted:${message.sessionId}" },
            onStopOrLeaseRevoked = { routed += "stop_or_lease_revoked" },
            onOffer = { message -> routed += "offer:${message.sdp}" },
            onIceCandidate = { message -> routed += "ice_candidate:${message.candidate}" },
            onError = { message -> routed += "error:${message.error}" },
            onUnhandled = { message -> routed += "unhandled:${message.type}" }
        )
    }
}
