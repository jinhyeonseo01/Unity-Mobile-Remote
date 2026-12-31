package com.clerin.unity.remote.companion

import com.clerin.unity.remote.companion.protocol.ControlMessage
import org.junit.Assert.assertEquals
import org.junit.Test

class CompanionControlMessageDispatcherTests {
    @Test
    fun dispatch_postsNonPingMessagesToMainThreadBeforeRouting() {
        val events = mutableListOf<String>()
        var postedAction: (() -> Unit)? = null
        val dispatcher = CompanionControlMessageDispatcher(
            isMainThread = { false },
            runOnMainThread = { action ->
                events += "post"
                postedAction = action
            },
            noteControlMessageReceived = { events += "note" },
            completeHostHandshakeIfPending = { events += "handshake" },
            handlePingControlMessage = { events += "ping" },
            routeControlMessage = { events += "route:${it.type}" },
            onRuntimeThrowable = { scope, _ -> events += "error:$scope" }
        )

        dispatcher.dispatch(ControlMessage(type = "host_state"))
        postedAction?.invoke()

        assertEquals(listOf("note", "post", "handshake", "route:host_state"), events)
    }

    @Test
    fun dispatch_keepsPingFastPathAndPostsHandshake() {
        val events = mutableListOf<String>()
        var postedAction: (() -> Unit)? = null
        val dispatcher = CompanionControlMessageDispatcher(
            isMainThread = { false },
            runOnMainThread = { action ->
                events += "post"
                postedAction = action
            },
            noteControlMessageReceived = { events += "note" },
            completeHostHandshakeIfPending = { events += "handshake" },
            handlePingControlMessage = { events += "ping" },
            routeControlMessage = { events += "route:${it.type}" },
            onRuntimeThrowable = { scope, _ -> events += "error:$scope" }
        )

        dispatcher.dispatch(ControlMessage(type = CompanionAppConfig.Protocol.msgPing))
        postedAction?.invoke()

        assertEquals(listOf("note", "post", "ping", "handshake"), events)
    }
}
