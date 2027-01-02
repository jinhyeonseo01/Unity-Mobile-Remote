package com.clerin.unity.remote

import android.location.Location
import java.nio.ByteBuffer

/** Distances from each edge, or the edges of a rectangle, in pixels. */
data class Edges(val left: Int, val top: Int, val right: Int, val bottom: Int) {
    companion object {
        val NONE = Edges(0, 0, 0, 0)
    }
}

/** The highest frequency of any core. Model and manufacturer are empty before Android 12. */
data class Processor(val count: Int, val mhz: Int, val type: String, val model: String, val manufacturer: String)

/** The phone, and its screen the way it is held now. */
data class DeviceInfo(
    val width: Int,
    val height: Int,
    val dpi: Float,
    /** The highest one the display can do. */
    val refreshRate: Float,
    /** Quarter turns: 0 portrait, 1 landscape left, 2 upside down, 3 landscape right. */
    val rotation: Int,
    val insets: Edges,
    val cutouts: List<Edges>,
    val manufacturer: String,
    val model: String,
    val os: String,
    val memoryMb: Int,
    val decoder: String,
    val lowLatency: Boolean,
    val decoderFps: Float,
    /** A bit for each sensor the phone has. */
    val sensors: Int,
    val processor: Processor,
    /** Of the display, in pixels. -1 before Android 12, which does not tell. */
    val cornerRadius: Int,
    /** Outlines of the cutouts, each as x, y, x, y... Empty before Android 12. Many phones only have a rectangle here too. */
    val cutoutShapes: List<List<Float>>,
)

/** One finger, relative to the video: 0..1 from its top left. The radius is a fraction of its width. */
class Touch(val id: Int, val phase: Int, val x: Float, val y: Float, val pressure: Float, val radius: Float) {
    companion object {
        const val BEGAN = 1
        const val MOVED = 2
        const val ENDED = 3
        const val CANCELED = 4
    }
}

enum class PlayState { EDITING, PLAYING, PAUSED }

/** What the editor says about the game. */
class GameState(val play: PlayState, val orientations: Int, private val flags: Int, val project: String, val error: String) {
    /** The game does not draw beside the camera cutout. */
    val insideSafeArea get() = flags and 1 != 0
    /** Another tab covers the game in the editor. */
    val viewHidden get() = flags and 2 != 0
    /** The phone should play the game's sound. */
    val hasSound get() = flags and 4 != 0
    /** The game turns even if the user locked the phone's rotation. */
    val ignoresRotationLock get() = flags and 8 != 0
    /** Only the editor knows which adb connection carries the tunnel. */
    val isWireless get() = flags and 16 != 0
}

/** The sensors the game has enabled, and how it wants them. [accuracy] and [distance] are for the location, in meters. */
data class SensorRequest(val mask: Int, val accuracy: Float, val distance: Float, private val rates: List<Float>) {
    fun has(sensor: Int) = mask and (1 shl sensor) != 0

    fun periodUs(sensor: Int) = (1_000_000 / rates[sensor].coerceIn(1f, 1000f)).toInt()

    companion object {
        /** For an editor that does not say how often. */
        const val DEFAULT_RATE = 100f
        val NONE = SensorRequest(0, 10f, 10f, List(32) { DEFAULT_RATE })
    }
}

/** A text field of the game that has focus in the editor. */
class GameField(
    val id: Int,
    val revision: Int,
    val type: Int,
    val multiline: Boolean,
    val secure: Boolean,
    val limit: Int,
    val text: String,
    val placeholder: String,
)

/** The layout of every message the app sends. Docs/Protocol.md describes the fields; the package reads them in PhoneMessages.cs. */
object AppMessages {
    fun hello(role: Int, clientId: Long, appVersion: String) = Message(Protocol.HELLO)
        .i32(Protocol.MAGIC).u16(Protocol.VERSION).u16(Protocol.MIN_VERSION).u8(role).i64(clientId).str(appVersion)

    fun deviceInfo(info: DeviceInfo): Message {
        val message = Message(Protocol.DEVICE_INFO).i32(info.width).i32(info.height).f32(info.dpi).f32(info.refreshRate)
            .u8(info.rotation).edges(info.insets).u8(info.cutouts.size)
        info.cutouts.forEach { message.edges(it) }
        val gpu = "" // reserved
        return message.str(info.manufacturer).str(info.model).str(info.os).i32(info.memoryMb).str(gpu)
            .str(info.decoder).flag(info.lowLatency).f32(info.decoderFps).i32(info.sensors)
            .i32(info.processor.count).i32(info.processor.mhz)
            .str(info.processor.type).str(info.processor.model).str(info.processor.manufacturer).i32(info.cornerRadius)
            .u8(info.cutoutShapes.size).also { w ->
                info.cutoutShapes.forEach { shape ->
                    w.u8(shape.size / 2)
                    shape.forEach(w::f32)
                }
            }
    }

    fun environment(locale: String, network: Int, powerSave: Boolean, refreshRate: Float) =
        Message(Protocol.ENVIRONMENT).str(locale).u8(network).flag(powerSave).f32(refreshRate)

    /** All fingers that changed at one moment. */
    fun touches(timeUs: Long, touches: List<Touch>): Message {
        val message = Message(Protocol.TOUCH).i64(timeUs).u8(touches.size)
        for (t in touches) message.u8(t.id).u8(t.phase).f32(t.x).f32(t.y).f32(t.pressure).f32(t.radius)
        return message
    }

    fun sensor(sensor: Int, timeUs: Long, x: Float, y: Float = 0f, z: Float = 0f, w: Float = 0f) =
        Message(Protocol.SENSOR).u8(sensor).i64(timeUs).f32(x).f32(y).f32(z).f32(w)

    /** [field] is the magnetic field around the phone. The accuracy is in degrees like the headings. */
    fun compass(timeUs: Long, magneticHeading: Float, trueHeading: Float, accuracy: Float, field: FloatArray) =
        sensor(Protocol.SENSOR_COMPASS, timeUs, magneticHeading, trueHeading, accuracy).f32(field[0]).f32(field[1]).f32(field[2])

    fun location(status: Int, switchedOn: Boolean, location: Location?) = location(
        status, switchedOn, location?.time ?: 0, location?.latitude?.toFloat() ?: 0f, location?.longitude?.toFloat() ?: 0f,
        location?.altitude?.toFloat() ?: 0f, location?.accuracy ?: 0f, location?.verticalAccuracyMeters ?: 0f,
    )

    fun location(status: Int, switchedOn: Boolean, timeMs: Long, latitude: Float, longitude: Float, altitude: Float, accuracy: Float, verticalAccuracy: Float) =
        Message(Protocol.LOCATION).u8(status).flag(switchedOn).i64(timeMs).f32(latitude).f32(longitude).f32(altitude).f32(accuracy).f32(verticalAccuracy)

    fun back() = Message(Protocol.KEY).u8(Protocol.KEY_BACK)

    fun text(field: Int, revision: Int, status: Int, caret: Int, text: String) =
        Message(Protocol.TEXT).i32(field).i32(revision).u8(status).i32(caret).str(text)

    fun appState(left: Boolean) = Message(Protocol.APP_STATE).flag(left)

    fun pong(editorUs: Long, nowUs: Long) = Message(Protocol.PONG).i64(editorUs).i64(nowUs)

    fun videoReceived(frameId: Long, nowUs: Long) = Message(Protocol.VIDEO_RECEIVED).i64(frameId).i64(nowUs)

    fun videoShown(frameId: Long, decodedUs: Long, shownUs: Long) =
        Message(Protocol.VIDEO_SHOWN).i64(frameId).i64(decodedUs).i64(shownUs)

    /** A sample that was mixed at [mixedUs] on the editor's clock leaves the speaker at [heardUs] on the phone's. */
    fun soundPlayed(mixedUs: Long, heardUs: Long, gaps: Int) = Message(Protocol.SOUND_PLAYED).i64(mixedUs).i64(heardUs).i32(gaps)

    fun needKeyFrame() = Message(Protocol.VIDEO_NEED_KEY_FRAME)

    private fun Message.edges(e: Edges) = i32(e.left).i32(e.top).i32(e.right).i32(e.bottom)
    private fun Message.flag(value: Boolean) = u8(if (value) 1 else 0)
}

/** Reads what the editor sends; the package writes it in EditorMessages.cs. */
object EditorMessages {
    fun state(body: ByteBuffer) =
        GameState(PlayState.entries.getOrElse(body.u8()) { PlayState.EDITING }, body.u8(), body.u8(), body.str(), body.str())

    fun sensors(body: ByteBuffer): SensorRequest {
        val mask = body.getInt()
        // Editors before 0.9.3 end here.
        if (body.remaining() < 8) return SensorRequest.NONE.copy(mask = mask)
        return SensorRequest(mask, body.getFloat(), body.getFloat(), List(32) { sensor ->
            if (mask and (1 shl sensor) != 0 && body.remaining() >= 4) body.getFloat() else SensorRequest.DEFAULT_RATE
        })
    }

    /** Null when no text field has focus. */
    fun keyboard(body: ByteBuffer): GameField? {
        val visible = body.u8() != 0
        val id = body.getInt()
        if (!visible) return null
        val revision = body.getInt()
        val type = body.u8()
        val flags = body.u8()
        return GameField(id, revision, type, flags and 1 != 0, flags and 2 != 0, body.getInt(), body.str(), body.str())
    }
}
