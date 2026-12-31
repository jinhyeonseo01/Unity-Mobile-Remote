package com.clerin.unity.remote.companion

internal data class HostEndpoint(
    val host: String,
    val port: Int
) {
    val label: String
        get() = "$host:$port"
}
