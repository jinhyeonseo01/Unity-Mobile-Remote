package com.clerin.unity.remote

import android.os.Build
import java.io.File

/** What a game built with Unity would read from SystemInfo. Its player looks at the same places. */
object PhoneProcessor {
    val info by lazy {
        val count = Runtime.getRuntime().availableProcessors()
        val is12 = Build.VERSION.SDK_INT >= 31
        Processor(
            count = count,
            mhz = (0 until count).maxOfOrNull(::maxKhz)?.div(1000) ?: 0,
            type = type(Build.SUPPORTED_ABIS.first(), read("/proc/cpuinfo")),
            model = known(if (is12) Build.SOC_MODEL else ""),
            manufacturer = known(if (is12) Build.SOC_MANUFACTURER else ""),
        )
    }

    /** Unity's own name for the kind of processor. */
    fun type(abi: String, cpuInfo: String) = when (abi) {
        "arm64-v8a" -> if (Regex("^Features.*\\baes\\b", RegexOption.MULTILINE).containsMatchIn(cpuInfo)) "ARM64 FP ASIMD AES" else "ARM64 FP ASIMD"
        "armeabi-v7a" -> "ARMv7 VFPv3 NEON"
        else -> abi
    }

    private fun known(value: String) = if (value == Build.UNKNOWN) "" else value

    // A core that is switched off has no such file.
    private fun maxKhz(core: Int) = read("/sys/devices/system/cpu/cpu$core/cpufreq/cpuinfo_max_freq").trim().toIntOrNull() ?: 0

    private fun read(path: String) = runCatching { File(path).readText() }.getOrDefault("")
}
