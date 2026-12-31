package com.clerin.unity.remote.companion.net

import com.clerin.unity.remote.companion.protocol.HostDiscoveryResponse
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.Inet4Address
import java.net.NetworkInterface
import java.net.SocketTimeoutException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext

class DiscoveryClient {
    /**
     * Broadcasts host-find probes across one or many UDP ports and collects responses until timeout.
     */
    suspend fun discover(
        discoveryPort: Int = 19091,
        discoveryPorts: List<Int> = emptyList(),
        timeoutMs: Int = 1200,
        attempts: Int = 2
    ): List<HostDiscoveryResponse> = withContext(Dispatchers.IO) {
        val results = mutableListOf<HostDiscoveryResponse>()
        val seenHosts = mutableSetOf<String>()
        val magic = "U6REMOTE_DISCOVER_V1".toByteArray()
        val targetAddresses = buildDiscoveryTargets()
        val targetPorts = buildDiscoveryPortTargets(discoveryPort, discoveryPorts)

        DatagramSocket().use { socket ->
            socket.broadcast = true
            socket.soTimeout = timeoutMs

            val safeAttempts = attempts.coerceIn(1, 4)
            repeat(safeAttempts) { index ->
                targetAddresses.forEach { target ->
                    targetPorts.forEach { port ->
                        try {
                            val packet = DatagramPacket(
                                magic,
                                magic.size,
                                target,
                                port
                            )
                            socket.send(packet)
                        } catch (_: Exception) {
                            // Ignore transient send failures per interface target/port.
                        }
                    }
                }

                if (index < safeAttempts - 1) {
                    delay(120)
                }
            }

            val buffer = ByteArray(2048)
            while (true) {
                try {
                    val response = DatagramPacket(buffer, buffer.size)
                    socket.receive(response)
                    val text = String(response.data, 0, response.length)
                    val host = HostDiscoveryResponse.fromJson(text) ?: continue
                    // Prefer UDP response source address over advertised hostAddress.
                    // Host can advertise a non-routable NIC when multiple adapters exist.
                    val sourceAddress = response.address?.hostAddress?.trim().orEmpty()
                    val resolvedHostAddress = if (sourceAddress.isNotBlank()) sourceAddress else host.hostAddress
                    val resolvedHost = host.copy(hostAddress = resolvedHostAddress)

                    val key = "${resolvedHost.hostAddress}:${resolvedHost.standbyPort}"
                    if (seenHosts.add(key)) {
                        results += resolvedHost
                    }
                } catch (_: SocketTimeoutException) {
                    break
                } catch (_: Exception) {
                    // Ignore transient malformed packets and continue waiting.
                }
            }
        }

        results
    }

    private fun buildDiscoveryPortTargets(
        fallbackPort: Int,
        explicitPorts: List<Int>
    ): List<Int> {
        val targets = linkedSetOf<Int>()
        explicitPorts.forEach { port ->
            if (port in 1..65535) {
                targets += port
            }
        }

        if (targets.isEmpty() && fallbackPort in 1..65535) {
            targets += fallbackPort
        }

        if (targets.isEmpty()) {
            targets += 19091
        }

        return targets.toList()
    }

    private fun buildDiscoveryTargets(): List<InetAddress> {
        val targets = linkedSetOf<InetAddress>()
        targets += InetAddress.getByName("255.255.255.255")

        try {
            val interfaces = NetworkInterface.getNetworkInterfaces() ?: return targets.toList()
            for (networkInterface in interfaces) {
                if (!networkInterface.isUp || networkInterface.isLoopback) {
                    continue
                }

                val interfaceAddresses = networkInterface.interfaceAddresses ?: continue
                for (interfaceAddress in interfaceAddresses) {
                    val address = interfaceAddress.address
                    val broadcast = interfaceAddress.broadcast
                    if (address !is Inet4Address || broadcast == null) {
                        continue
                    }

                    targets += broadcast
                }
            }
        } catch (_: Exception) {
            // Ignore adapter enumeration failures and keep default broadcast target.
        }

        return targets.toList()
    }
}
