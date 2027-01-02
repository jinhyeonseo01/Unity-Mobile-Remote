package com.clerin.unity.remote

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.EOFException
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** The same byte strings are checked by the package's ProtocolTests.cs. */
class ProtocolTest {
    private fun hex(text: String) = text.replace(" ", "").chunked(2).map { it.toInt(16).toByte() }.toByteArray()
    private fun payload(message: Message) = message.toByteArray().drop(Protocol.HEADER).toByteArray()

    @Test
    fun helloBytesMatchTheEditor() = assertArrayEquals(
        hex("434d5254 0100 0100 01 efcdab8967452301 0500 302e322e30"),
        payload(AppMessages.hello(Protocol.ROLE_VIDEO, 0x0123456789abcdef, "0.2.0")),
    )

    @Test
    fun touchBytesMatchTheEditor() = assertArrayEquals(
        hex("0807060504030201 01 03 02 0000803e 0000403f 0000003f 0ad7233c"),
        payload(AppMessages.touches(0x0102030405060708, listOf(Touch(3, Touch.MOVED, 0.25f, 0.75f, 0.5f, 0.01f)))),
    )

    @Test
    fun textBytesMatchTheEditor() = assertArrayEquals(
        hex("070000000300000001020000000400ed959c61"),
        payload(AppMessages.text(7, 3, 1, 2, "한a")),
    )

    @Test
    fun environmentBytesMatchTheEditor() =
        assertArrayEquals(hex("05006b6f2d4b5202010000f042"), payload(AppMessages.environment("ko-KR", 2, true, 120f)))

    @Test
    fun deviceInfoBytesMatchTheEditor() {
        val info = DeviceInfo(
            width = 3120, height = 1440, dpi = 500f, refreshRate = 120f, rotation = 1,
            insets = Edges(139, 1, 2, 3), cutouts = listOf(Edges(0, 680, 139, 760)),
            manufacturer = "Maker", model = "Phone", os = "Android OS 17 / API-37", memoryMb = 11264,
            decoder = "dec", lowLatency = true, decoderFps = 240f, sensors = 0x1dff,
            processor = Processor(8, 4740, "ARM64 FP ASIMD AES", "SoC1", "Chip"), cornerRadius = 150,
            cutoutShapes = listOf(listOf(700f, 40f, 740f, 40f, 720f, 80f)),
        )
        assertArrayEquals(
            hex(
                "300c0000 a0050000 0000fa43 0000f042 01 8b000000 01000000 02000000 03000000 01 00000000 a8020000 8b000000 f8020000 " +
                    "0500 4d616b6572 0500 50686f6e65 1600 416e64726f6964204f53203137202f204150492d3337 002c0000 0000 0300 646563 01 00007043 ff1d0000 " +
                    "08000000 84120000 1200 41524d3634204650204153494d4420414553 0400 536f4331 0400 43686970 96000000 01 03 00002f44 00002042 00003944 00002042 00003444 0000a042"
            ),
            payload(AppMessages.deviceInfo(info)),
        )
    }

    @Test
    fun sensorBytesMatchTheEditor() = assertArrayEquals(
        hex("04 0807060504030201 0000803e 0000403f 0000003f 0000803f"),
        payload(AppMessages.sensor(4, 0x0102030405060708, 0.25f, 0.75f, 0.5f, 1f)),
    )

    @Test
    fun compassBytesMatchTheEditor() = assertArrayEquals(
        hex("0b 0807060504030201 0000b442 0000be42 00004040 00000000 0000803f 00000040 00004040"),
        payload(AppMessages.compass(0x0102030405060708, 90f, 95f, 3f, floatArrayOf(1f, 2f, 3f))),
    )

    @Test
    fun locationBytesMatchTheEditor() = assertArrayEquals(
        hex("02 01 0807060504030201 00001642 0000fe42 00002041 00004040 0000a040"),
        payload(AppMessages.location(2, true, 0x0102030405060708, 37.5f, 127f, 10f, 3f, 5f)),
    )

    @Test
    fun sensorRequestBytesMatchTheEditor() {
        val request = EditorMessages.sensors(body("01100000 0000a040 00000040 00007042 0000c842"))
        assertTrue(request.has(Protocol.SENSOR_LOCATION) && request.has(0) && !request.has(1))
        assertEquals(5f, request.accuracy)
        assertEquals(2f, request.distance)
        assertEquals(16666, request.periodUs(0))
        assertEquals(10000, EditorMessages.sensors(body("01000000")).periodUs(0)) // from an older editor
    }

    @Test
    fun soundPlayedBytesMatchTheEditor() = assertArrayEquals(
        hex("0807060504030201 1817161514131211 02000000"),
        payload(AppMessages.soundPlayed(0x0102030405060708, 0x1112131415161718, 2)),
    )

    private fun body(text: String) = ByteBuffer.wrap(hex(text)).order(ByteOrder.LITTLE_ENDIAN)

    @Test
    fun stateBytesMatchTheEditor() {
        val state = EditorMessages.state(body("010506040044656d6f0000"))
        assertEquals(PlayState.PLAYING, state.play)
        assertEquals(5, state.orientations)
        assertTrue(state.viewHidden && state.hasSound && !state.insideSafeArea && !state.ignoresRotationLock)
        assertTrue(!state.isWireless)
        val wireless = EditorMessages.state(body("010114040044656d6f0000"))
        assertTrue(wireless.isWireless && wireless.hasSound && !wireless.viewHidden)
        assertEquals("Demo", state.project)
        assertEquals("", state.error)
    }

    @Test
    fun keyboardBytesMatchTheEditor() {
        val field = EditorMessages.keyboard(body("0107000000030000000401140000000400ed959c6104004e616d65"))!!
        assertEquals(listOf(7, 3, 4, 20), listOf(field.id, field.revision, field.type, field.limit))
        assertTrue(field.multiline && !field.secure)
        assertEquals("한a", field.text)
        assertEquals("Name", field.placeholder)
        assertNull(EditorMessages.keyboard(body("00 07000000")))
    }

    @Test
    fun readerSplitsMessagesAndGrows() {
        val big = Message(99).apply { repeat(5000) { u8(it) } }
        val bytes = Message(Protocol.STATE).u8(1).u8(2).str("프로젝트").toByteArray() + big.toByteArray()
        val reader = MessageReader(ByteArrayInputStream(bytes))
        val state = reader.next()
        assertEquals(Protocol.STATE, reader.type)
        assertEquals(1, state.u8())
        assertEquals(2, state.u8())
        assertEquals("프로젝트", state.str())
        reader.next()
        assertEquals(99, reader.type)
        assertEquals(5000, reader.length)
        assertThrows(EOFException::class.java) { reader.next() }
    }

    @Test
    fun parameterSetsAreFoundInAKeyFrame() {
        // access unit delimiter, SPS, PPS, SEI, slice
        val frame = hex("00000001 09 10  00000001 67 64 00 2a  00000001 68 ee 3c  000001 06 05 01  00000001 65 88 84 00 00 01 02")
        val sets = VideoDecoder.parameterSets(frame, 0, frame.size)
        assertEquals(2, sets.size)
        assertArrayEquals(hex("00000001 67 64 00 2a"), sets[0].array())
        assertArrayEquals(hex("00000001 68 ee 3c"), sets[1].array())
        assertTrue(VideoDecoder.parameterSets(hex("00000001 41 9a 00"), 0, 7).isEmpty())
    }
}
