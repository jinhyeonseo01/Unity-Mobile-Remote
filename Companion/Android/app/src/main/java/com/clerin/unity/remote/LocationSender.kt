package com.clerin.unity.remote

import android.Manifest
import android.annotation.SuppressLint
import android.app.Activity
import android.content.pm.PackageManager
import android.hardware.GeomagneticField
import android.location.Location
import android.location.LocationListener
import android.location.LocationManager
import android.location.LocationRequest
import android.os.Build
import android.os.Bundle

/**
 * Sends where the phone is while the game has its location sensor enabled. Android asks the user for permission then,
 * never earlier. Main thread only, apart from [message].
 */
class LocationSender(private val activity: Activity, private val send: (Message) -> Unit, private val declination: (Float) -> Unit) : LocationListener {
    private val manager by lazy { activity.getSystemService(LocationManager::class.java) }
    private var active = SensorRequest.NONE
    @Volatile private var status = STOPPED
    @Volatile private var last: Location? = null

    val isAvailable get() = activity.packageManager.hasSystemFeature(PackageManager.FEATURE_LOCATION)

    fun message() = AppMessages.location(status, isSwitchedOn(), last)

    fun request(request: SensorRequest) {
        val on = request.has(Protocol.SENSOR_LOCATION)
        val wasOn = active.has(Protocol.SENSOR_LOCATION)
        if (on == wasOn && (!on || request.accuracy == active.accuracy && request.distance == active.distance)) return
        active = request
        manager.removeUpdates(this)
        when {
            !on -> report(STOPPED)
            isAllowed(Manifest.permission.ACCESS_COARSE_LOCATION) -> start()
            else -> {
                report(INITIALIZING)
                activity.requestPermissions(arrayOf(Manifest.permission.ACCESS_FINE_LOCATION, Manifest.permission.ACCESS_COARSE_LOCATION), PERMISSION_REQUEST)
            }
        }
    }

    /** Call when the user answered Android's question. */
    fun permissionAnswered() {
        if (active.has(Protocol.SENSOR_LOCATION)) start()
    }

    @SuppressLint("MissingPermission")
    private fun start() {
        // With permission for the approximate location only, Android refuses GPS.
        if (!isAllowed(Manifest.permission.ACCESS_COARSE_LOCATION)) return report(FAILED)
        report(if (isSwitchedOn()) INITIALIZING else FAILED)
        val providers = manager.allProviders
        if (Build.VERSION.SDK_INT >= 31 && LocationManager.FUSED_PROVIDER in providers) {
            val quality = if (active.accuracy <= PRECISE_METERS) LocationRequest.QUALITY_HIGH_ACCURACY else LocationRequest.QUALITY_BALANCED_POWER_ACCURACY
            val request = LocationRequest.Builder(INTERVAL_MS).setQuality(quality).setMinUpdateDistanceMeters(active.distance).build()
            manager.requestLocationUpdates(LocationManager.FUSED_PROVIDER, request, activity.mainExecutor, this)
            return
        }
        if (LocationManager.NETWORK_PROVIDER in providers)
            manager.requestLocationUpdates(LocationManager.NETWORK_PROVIDER, INTERVAL_MS, active.distance, this, activity.mainLooper)
        if (LocationManager.GPS_PROVIDER in providers && isAllowed(Manifest.permission.ACCESS_FINE_LOCATION))
            manager.requestLocationUpdates(LocationManager.GPS_PROVIDER, INTERVAL_MS, active.distance, this, activity.mainLooper)
    }

    private fun report(status: Int) {
        this.status = status
        send(message())
    }

    private fun isAllowed(permission: String) = activity.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

    private fun isSwitchedOn() =
        manager.isProviderEnabled(LocationManager.GPS_PROVIDER) || manager.isProviderEnabled(LocationManager.NETWORK_PROVIDER)

    override fun onLocationChanged(location: Location) {
        last = location
        declination(GeomagneticField(location.latitude.toFloat(), location.longitude.toFloat(), location.altitude.toFloat(), location.time).declination)
        report(RUNNING)
    }

    override fun onProviderEnabled(provider: String) = report(if (status == FAILED) INITIALIZING else status)

    override fun onProviderDisabled(provider: String) = report(if (isSwitchedOn()) status else FAILED)

    @Deprecated("Android before 10 calls it")
    override fun onStatusChanged(provider: String?, status: Int, extras: Bundle?) = Unit

    private companion object {
        /** The numbers of Unity's LocationServiceStatus. */
        const val STOPPED = 0
        const val INITIALIZING = 1
        const val RUNNING = 2
        const val FAILED = 3

        const val INTERVAL_MS = 1000L
        /** A game that is content with less gets its location without GPS. */
        const val PRECISE_METERS = 100f
        const val PERMISSION_REQUEST = 1
    }
}
