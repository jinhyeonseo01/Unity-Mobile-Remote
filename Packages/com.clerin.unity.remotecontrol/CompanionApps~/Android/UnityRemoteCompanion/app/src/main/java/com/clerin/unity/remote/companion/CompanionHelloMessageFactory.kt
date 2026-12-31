package com.clerin.unity.remote.companion

import android.content.Context
import android.os.Build
import android.provider.Settings
import android.util.DisplayMetrics
import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.protocol.ControlMessage
import com.clerin.unity.remote.companion.ui.CompanionFullscreenMode
import java.util.UUID

internal class CompanionHelloMessageFactory(
    private val resolveStableDeviceIdImpl: () -> String,
    private val resolveAppVersionNameImpl: () -> String,
    private val resolveScreenSizePixelsImpl: () -> Pair<Int, Int>,
    private val preferredStreamingModeProvider: () -> CompanionFullscreenMode,
    private val pairingTokenProvider: () -> String?,
    private val displayNameProvider: () -> String
) {
    companion object {
        fun createForActivity(
            activity: AppCompatActivity,
            preferredStreamingModeProvider: () -> CompanionFullscreenMode,
            pairingTokenProvider: () -> String?
        ): CompanionHelloMessageFactory {
            return CompanionHelloMessageFactory(
                resolveStableDeviceIdImpl = { defaultResolveStableDeviceId(activity) },
                resolveAppVersionNameImpl = { defaultResolveAppVersionName(activity) },
                resolveScreenSizePixelsImpl = { defaultResolveScreenSizePixels(activity) },
                preferredStreamingModeProvider = preferredStreamingModeProvider,
                pairingTokenProvider = pairingTokenProvider,
                displayNameProvider = { "${Build.MANUFACTURER} ${Build.MODEL}" }
            )
        }

        private fun defaultResolveStableDeviceId(context: Context): String {
            val androidId = Settings.Secure.getString(context.contentResolver, Settings.Secure.ANDROID_ID)
                ?.trim()
                .orEmpty()
            if (androidId.isNotBlank()) {
                return androidId
            }

            val prefs = context.getSharedPreferences(
                CompanionAppConfig.Preferences.deviceIdPrefsName,
                Context.MODE_PRIVATE
            )
            val cached =
                prefs.getString(CompanionAppConfig.Preferences.deviceIdPrefsKey, null)?.trim().orEmpty()
            if (cached.isNotBlank()) {
                return cached
            }

            val generated = UUID.randomUUID().toString()
            prefs.edit().putString(CompanionAppConfig.Preferences.deviceIdPrefsKey, generated).apply()
            return generated
        }

        private fun defaultResolveAppVersionName(activity: AppCompatActivity): String {
            return try {
                val info = activity.packageManager.getPackageInfo(activity.packageName, 0)
                info.versionName ?: "0.1.0"
            } catch (_: Throwable) {
                "0.1.0"
            }
        }

        private fun defaultResolveScreenSizePixels(activity: AppCompatActivity): Pair<Int, Int> {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                val bounds = activity.windowManager.currentWindowMetrics.bounds
                return Pair(bounds.width().coerceAtLeast(1), bounds.height().coerceAtLeast(1))
            }

            @Suppress("DEPRECATION")
            val display = activity.windowManager.defaultDisplay
            val realMetrics = DisplayMetrics()
            @Suppress("DEPRECATION")
            display.getRealMetrics(realMetrics)
            val width =
                realMetrics.widthPixels.takeIf { it > 0 } ?: activity.resources.displayMetrics.widthPixels
            val height =
                realMetrics.heightPixels.takeIf { it > 0 } ?: activity.resources.displayMetrics.heightPixels
            return Pair(width.coerceAtLeast(1), height.coerceAtLeast(1))
        }
    }

    fun resolveStableDeviceId(): String = resolveStableDeviceIdImpl()

    fun buildHelloMessage(deviceId: String = resolveStableDeviceId()): ControlMessage {
        val (screenWidth, screenHeight) = resolveScreenSizePixelsImpl()
        return ControlMessage(
            type = "hello",
            deviceId = deviceId,
            displayName = displayNameProvider(),
            platform = "android",
            appVersion = resolveAppVersionNameImpl(),
            supportsTouch = true,
            supportsSensors = true,
            screenWidth = screenWidth.coerceAtLeast(1),
            screenHeight = screenHeight.coerceAtLeast(1),
            pairingToken = pairingTokenProvider()
        )
    }
}
