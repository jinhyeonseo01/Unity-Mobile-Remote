package com.clerin.unity.remote.companion.session

internal object CompanionSessionIdentityPolicy {
    fun shouldRestartRtcForIncomingSession(
        currentSessionId: String?,
        incomingSessionId: String?,
        hasRtcClient: Boolean,
        sessionLeaseActive: Boolean
    ): Boolean {
        if (incomingSessionId.isNullOrBlank()) {
            return false
        }

        if (currentSessionId == incomingSessionId) {
            return false
        }

        return hasRtcClient || sessionLeaseActive
    }
}
