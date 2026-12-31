package com.clerin.unity.remote

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.EOFException

/** The same byte strings are checked by the package's ProtocolTests.cs. */
class ProtocolTest {
    private fun hex(text: String) = text.replace(" ", "").chunked(2).map { it.toInt(16).toByte() }.toByteArray()
    private fun payload(message: Message) = message.toByteArray().drop(Protocol.HEADER).toByteArray()

    @Test
    fun helloBytesMatchTheEditor() = assertArrayEquals(
        hex("434d5254 0100 0100 01 efcdab8967452301 0500 302e322e30"),
        payload(Protocol.hello(Protocol.ROLE_VIDEO, 0x0123456789abcdef, "0.2.0")),
    )

    @Test
    fun touchBytesMatchTheEditor() = assertArrayEquals(
        hex("0807060504030201 01 03 02 0000803e 0000403f 0000003f 0ad7233c"),
        payload(Message(Protocol.TOUCH).i64(0x0102030405060708).u8(1).u8(3).u8(2).f32(0.25f).f32(0.75f).f32(0.5f).f32(0.01f)),
    )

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
