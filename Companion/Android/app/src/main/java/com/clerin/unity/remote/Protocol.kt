package com.clerin.unity.remote

import java.io.EOFException
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** Mirrors Wire.cs in the Unity package. */
object Protocol {
    const val MAGIC = 0x54524D43
    const val VERSION = 1
    const val MIN_VERSION = 1
    const val SOCKET = "com.clerin.unity.remote"
    const val HEADER = 6
    const val MAX_PAYLOAD = 16 * 1024 * 1024

    const val ROLE_CONTROL = 0
    const val ROLE_VIDEO = 1
    const val ROLE_SOUND = 2

    // The two handshake messages never change shape, whatever the protocol version.
    const val HELLO = 1
    const val HELLO_ACK = 2
    // Phone to editor, control socket.
    const val DEVICE_INFO = 10
    const val TOUCH = 11
    const val SENSOR = 12
    const val KEY = 13
    const val PONG = 14
    const val TEXT = 15
    const val APP_STATE = 16
    const val ENVIRONMENT = 17
    const val LOCATION = 18

    // Phone to editor, video socket.
    const val VIDEO_RECEIVED = 20
    const val VIDEO_SHOWN = 21
    const val VIDEO_NEED_KEY_FRAME = 22

    // Phone to editor, sound socket.
    const val SOUND_PLAYED = 30

    // Editor to phone, control socket.
    const val PING = 40
    const val STATE = 41
    const val SENSOR_REQUEST = 42
    const val KEYBOARD = 43

    // Editor to phone, video socket.
    const val VIDEO_CONFIG = 50
    const val VIDEO_FRAME = 51

    // Editor to phone, sound socket.
    const val SOUND = 60

    /** Bytes of a video frame before its H.264 data. */
    const val VIDEO_FRAME_HEADER = 17

    const val KEY_BACK = 1

    // Sensor numbers; the ones before are the phone's own sensors in the order of SensorSender.
    const val SENSOR_ORIENTATION = 10
    const val SENSOR_COMPASS = 11
    const val SENSOR_LOCATION = 12
}

/** Builds one message: [u16 type][u32 length][payload], little endian. */
class Message(type: Int) {
    private var buffer = ByteBuffer.allocate(128).order(ByteOrder.LITTLE_ENDIAN).putShort(type.toShort()).putInt(0)

    private fun reserve(count: Int): ByteBuffer {
        if (buffer.remaining() < count) {
            val old = buffer
            old.flip()
            buffer = ByteBuffer.allocate(maxOf(old.capacity() * 2, old.limit() + count)).order(ByteOrder.LITTLE_ENDIAN).put(old)
        }
        return buffer
    }

    fun u8(value: Int) = apply { reserve(1).put(value.toByte()) }
    fun u16(value: Int) = apply { reserve(2).putShort(value.toShort()) }
    fun i32(value: Int) = apply { reserve(4).putInt(value) }
    fun i64(value: Long) = apply { reserve(8).putLong(value) }
    fun f32(value: Float) = apply { reserve(4).putFloat(value) }
    fun str(value: String) = apply {
        val bytes = value.toByteArray()
        u16(bytes.size)
        reserve(bytes.size).put(bytes)
    }

    fun toByteArray(): ByteArray {
        buffer.putInt(2, buffer.position() - Protocol.HEADER)
        return buffer.array().copyOf(buffer.position())
    }
}

/** Reads framed messages into one reusable buffer. */
class MessageReader(private val input: InputStream) {
    var type = 0
        private set
    var length = 0
        private set
    var data = ByteArray(1024)
        private set

    /** Blocks for the next message. The returned buffer is valid until the next call. */
    fun next(): ByteBuffer {
        fill(Protocol.HEADER)
        val header = ByteBuffer.wrap(data).order(ByteOrder.LITTLE_ENDIAN)
        type = header.getShort().toInt() and 0xffff
        length = header.getInt()
        if (length < 0 || length > Protocol.MAX_PAYLOAD) throw EOFException("Bad message length")
        if (data.size < length) data = ByteArray(maxOf(length, data.size * 2))
        fill(length)
        return ByteBuffer.wrap(data, 0, length).order(ByteOrder.LITTLE_ENDIAN)
    }

    private fun fill(count: Int) {
        var read = 0
        while (read < count) {
            val n = input.read(data, read, count - read)
            if (n < 0) throw EOFException()
            read += n
        }
    }
}

fun ByteBuffer.u8() = get().toInt() and 0xff

fun ByteBuffer.str(): String {
    val bytes = ByteArray(getShort().toInt() and 0xffff)
    get(bytes)
    return String(bytes)
}

fun OutputStream.send(message: Message) = write(message.toByteArray())
