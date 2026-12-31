package com.clerin.unity.remote.companion

internal data class CompanionManualConnectViewState(
    val manualFallbackAllowed: Boolean,
    val advancedSectionExpanded: Boolean,
    val showAdvancedToggle: Boolean,
    val showManualSection: Boolean,
    val clearManualHost: Boolean,
    val advancedToggleText: String
)

internal data class CompanionManualConnectToggleResult(
    val viewState: CompanionManualConnectViewState,
    val statusMessage: String? = null
)

internal sealed interface CompanionManualConnectDecision {
    data class Connect(
        val host: String,
        val port: Int
    ) : CompanionManualConnectDecision

    data class Error(
        val message: String
    ) : CompanionManualConnectDecision
}

internal class CompanionManualConnectController(
    private val statusText: CompanionStatusText,
    private val defaultHostPort: Int = CompanionAppConfig.defaultHostPort,
    private val minAllowedManualPort: Int = CompanionAppConfig.minAllowedManualPort,
    private val maxAllowedManualPort: Int = CompanionAppConfig.maxAllowedManualPort
) {
    private var manualFallbackAllowed = true
    private var advancedManualSectionExpanded = false

    fun currentViewState(): CompanionManualConnectViewState {
        return buildViewState(clearManualHost = false)
    }

    fun applyManualFallbackAvailability(enabled: Boolean): CompanionManualConnectViewState {
        manualFallbackAllowed = enabled
        if (!enabled) {
            advancedManualSectionExpanded = false
        }
        return buildViewState(clearManualHost = !enabled)
    }

    fun toggleAdvanced(): CompanionManualConnectToggleResult {
        if (!manualFallbackAllowed) {
            return CompanionManualConnectToggleResult(
                viewState = buildViewState(clearManualHost = false),
                statusMessage = statusText.manualIpFallbackDisabled()
            )
        }

        advancedManualSectionExpanded = !advancedManualSectionExpanded
        return CompanionManualConnectToggleResult(
            viewState = buildViewState(clearManualHost = false)
        )
    }

    fun buildConnectDecision(rawHost: String): CompanionManualConnectDecision {
        if (!manualFallbackAllowed) {
            return CompanionManualConnectDecision.Error(statusText.manualIpFallbackDisabled())
        }

        val host = rawHost.trim()
        if (host.isEmpty()) {
            return CompanionManualConnectDecision.Error(statusText.enterManualHostFirst())
        }

        val (manualHost, manualPort) = parseHostAndPort(host)
        return CompanionManualConnectDecision.Connect(manualHost, manualPort)
    }

    internal fun parseHostAndPort(rawHost: String): Pair<String, Int> {
        val value = rawHost.trim()
        if (value.isEmpty()) {
            return Pair(value, defaultHostPort)
        }

        val lastColon = value.lastIndexOf(':')
        if (lastColon <= 0 || lastColon == value.length - 1) {
            return Pair(value, defaultHostPort)
        }

        val hostPart = value.substring(0, lastColon).trim()
        val portPart = value.substring(lastColon + 1).trim()
        val parsedPort = portPart.toIntOrNull()
        val normalizedPort =
            if (parsedPort != null && parsedPort in minAllowedManualPort..maxAllowedManualPort) {
                parsedPort
            } else {
                defaultHostPort
            }
        return Pair(if (hostPart.isNotEmpty()) hostPart else value, normalizedPort)
    }

    private fun buildViewState(clearManualHost: Boolean): CompanionManualConnectViewState {
        return CompanionManualConnectViewState(
            manualFallbackAllowed = manualFallbackAllowed,
            advancedSectionExpanded = advancedManualSectionExpanded,
            showAdvancedToggle = manualFallbackAllowed,
            showManualSection = manualFallbackAllowed && advancedManualSectionExpanded,
            clearManualHost = clearManualHost,
            advancedToggleText = statusText.advancedToggle(advancedManualSectionExpanded)
        )
    }
}
