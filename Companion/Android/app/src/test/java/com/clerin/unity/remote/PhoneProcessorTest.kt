package com.clerin.unity.remote

import org.junit.Assert.assertEquals
import org.junit.Test

class PhoneProcessorTest {
    @Test
    fun namesTheProcessorLikeUnity() {
        val features = "processor\t: 0\nFeatures\t: fp asimd evtstrm aes pmull sha1 crc32\nCPU part\t: 0x001\n"
        assertEquals("ARM64 FP ASIMD AES", PhoneProcessor.type("arm64-v8a", features))
        assertEquals("ARM64 FP ASIMD", PhoneProcessor.type("arm64-v8a", features.replace(" aes", "")))
        assertEquals("ARM64 FP ASIMD", PhoneProcessor.type("arm64-v8a", ""))
        assertEquals("ARMv7 VFPv3 NEON", PhoneProcessor.type("armeabi-v7a", features))
        assertEquals("x86_64", PhoneProcessor.type("x86_64", ""))
    }
}
