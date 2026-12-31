package com.clerin.unity.remote.companion

internal object CompanionErrorTelemetryFormatter {
    fun buildPayload(
        scope: String,
        throwable: Throwable,
        fatal: Boolean,
        threadName: String,
        maxChars: Int = CompanionAppConfig.maxErrorTelemetryPayloadChars
    ): String {
        val shortMessage = throwable.message
            ?.replace('\n', ' ')
            ?.replace('\r', ' ')
            ?.trim()
            .orEmpty()
        val compactStack = throwable.stackTrace
            ?.take(6)
            ?.joinToString(" | ") { "${it.className}.${it.methodName}:${it.lineNumber}" }
            .orEmpty()

        return buildString(256) {
            append("scope=").append(scope)
            append(",fatal=").append(if (fatal) 1 else 0)
            append(",thread=").append(threadName)
            append(",type=").append(throwable.javaClass.simpleName)
            if (shortMessage.isNotEmpty()) {
                append(",msg=").append(shortMessage)
            }
            if (compactStack.isNotEmpty()) {
                append(",stack=").append(compactStack)
            }
        }.take(maxChars)
    }
}

internal class CompanionCrashSafetyNet(
    private val onUncaughtException: (Thread, Throwable) -> Unit
) {
    private var previousHandler: Thread.UncaughtExceptionHandler? = null
    private var installed = false

    fun install() {
        if (installed) {
            return
        }

        val current = Thread.getDefaultUncaughtExceptionHandler()
        previousHandler = current
        Thread.setDefaultUncaughtExceptionHandler { thread, throwable ->
            try {
                onUncaughtException(thread, throwable)
            } finally {
                current?.uncaughtException(thread, throwable)
            }
        }
        installed = true
    }

    fun uninstall() {
        if (!installed) {
            return
        }

        Thread.setDefaultUncaughtExceptionHandler(previousHandler)
        previousHandler = null
        installed = false
    }
}
