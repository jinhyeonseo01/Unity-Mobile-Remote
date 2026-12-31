package com.clerin.unity.remote.companion.input

/**
 * Responsibility: decide low-latency vs reliable input transport policy.
 * Inputs: normalized touch/pointer intent.
 * Outputs: transport policy decisions consumed by activity/RTC sender.
 * Threading: main-thread usage from input callbacks.
 * Failure handling: pure/stateless policy methods.
 */
class CompanionInputPolicy(
    private val pointerMoveAction: Int,
    private val pointerScrollAction: Int
) {
    fun shouldUseLowLatencyTouchChannel(touches: List<TouchSample>): Boolean {
        return touches.none { isCriticalTouchPhase(it.phase) }
    }

    fun shouldUseLowLatencyPointerAction(pointerAction: Int): Boolean {
        return pointerAction == pointerMoveAction || pointerAction == pointerScrollAction
    }

    fun mustDeliver(lowLatency: Boolean): Boolean {
        return !lowLatency
    }

    private fun isCriticalTouchPhase(phase: Int): Boolean {
        // Unity TouchPhase: Began=0, Moved=1, Stationary=2, Ended=3, Canceled=4
        return phase == 0 || phase == 3 || phase == 4
    }
}
