package com.clerin.unity.remote

/** Three quick presses of the back button close the app. The game gets the first two at once, as waiting would slow it down. */
class BackPresses {
    private var count = 0
    private var lastMs = 0L

    /** Whether one more press closes the app. */
    fun isLastWarning(nowMs: Long) = count == 2 && nowMs - lastMs <= WARNING_MS

    /** Returns whether this press closes the app. */
    fun press(nowMs: Long): Boolean {
        if (isLastWarning(nowMs)) {
            count = 0
            return true
        }
        count = if (count == 1 && nowMs - lastMs <= QUICK_MS) 2 else 1
        lastMs = nowMs
        return false
    }

    private companion object {
        const val QUICK_MS = 500
        /** Long enough to read the notice. */
        const val WARNING_MS = 1500
    }
}
