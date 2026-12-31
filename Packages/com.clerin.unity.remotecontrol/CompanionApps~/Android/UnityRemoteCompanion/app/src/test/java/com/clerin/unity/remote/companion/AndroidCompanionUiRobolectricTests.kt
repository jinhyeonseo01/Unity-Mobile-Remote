package com.clerin.unity.remote.companion

import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.Button
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.ui.CompanionFullscreenConnectionPopupContent
import com.clerin.unity.remote.companion.ui.QuickActionOverlayController
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner

@RunWith(RobolectricTestRunner::class)
class AndroidCompanionUiRobolectricTests {
    @Test
    fun activityMain_inflatesExpectedDefaultTextsAndManualSectionState() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        activity.setTheme(R.style.Theme_UnityRemoteCompanion)
        val root = LayoutInflater.from(activity).inflate(R.layout.activity_main, null, false)

        val topPanelScrollContainer = root.findViewById<View>(R.id.topPanelScrollContainer)
        val statusText = root.findViewById<TextView>(R.id.statusText)
        val advancedToggleButton = root.findViewById<Button>(R.id.advancedToggleButton)
        val manualSection = root.findViewById<LinearLayout>(R.id.manualSection)

        assertNotNull(topPanelScrollContainer)
        assertEquals(View.VISIBLE, topPanelScrollContainer.visibility)
        assertEquals(activity.getString(R.string.status_standby_waiting), statusText.text.toString())
        assertEquals(activity.getString(R.string.action_advanced_expand), advancedToggleButton.text.toString())
        assertEquals(View.GONE, manualSection.visibility)
    }

    @Test
    fun quickActionOverlay_requiresFullscreenAndCanHideUntilExit() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        activity.setTheme(R.style.Theme_UnityRemoteCompanion)
        val overlayLayer = FrameLayout(activity).apply {
            layout(0, 0, 1080, 1920)
        }
        val callbacks = TestQuickActionCallbacks()
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val controller = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = callbacks
        )

        try {
            controller.showMenu(positionPopup = {})
            assertFalse(controller.isMenuVisible())

            assertTrue(controller.onFullscreenEntered())
            controller.showMenu(positionPopup = {})
            assertTrue(controller.isMenuVisible())

            val hideButton = findButtonByText(
                root = overlayLayer,
                text = activity.getString(R.string.quick_action_hide_overlay_until_exit)
            )
            assertNotNull(hideButton)
            hideButton!!.performClick()

            assertTrue(controller.isOverlayHiddenUntilFullscreenExitActive())
            assertFalse(controller.isMenuVisible())
            assertEquals(1, callbacks.hideUntilExitRequests)

            controller.onFullscreenExited()
            assertFalse(controller.isOverlayHiddenUntilFullscreenExitActive())
        } finally {
            scope.cancel()
        }
    }

    @Test
    fun fullscreenConnectionPopup_staysVisibleWhenOverlayIsHidden_andMenuRemainsAboveIt() {
        val activity = Robolectric.buildActivity(AppCompatActivity::class.java).setup().get()
        activity.setTheme(R.style.Theme_UnityRemoteCompanion)
        val overlayLayer = FrameLayout(activity).apply {
            layout(0, 0, 1080, 1920)
        }
        val callbacks = TestQuickActionCallbacks()
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val controller = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = callbacks
        )

        try {
            assertTrue(controller.onFullscreenEntered())
            controller.setFullscreenConnectionPopup(
                CompanionFullscreenConnectionPopupContent(
                    title = activity.getString(R.string.popup_fullscreen_connection_waiting_title),
                    message = activity.getString(R.string.popup_fullscreen_connection_waiting_message)
                )
            )

            val popupTitle = findTextViewByText(
                root = overlayLayer,
                text = activity.getString(R.string.popup_fullscreen_connection_waiting_title)
            )
            val popupRoot = findDirectChildOf(overlayLayer, popupTitle)
            assertNotNull(popupRoot)
            assertEquals(View.VISIBLE, popupRoot!!.visibility)

            controller.showMenu(positionPopup = {})
            assertTrue(controller.isMenuVisible())

            val disconnectButton = findButtonByText(
                root = overlayLayer,
                text = activity.getString(R.string.quick_action_disconnect)
            )
            val menuRoot = findDirectChildOf(overlayLayer, disconnectButton)
            assertNotNull(menuRoot)
            assertTrue(overlayLayer.indexOfChild(menuRoot) > overlayLayer.indexOfChild(popupRoot))

            val hideButton = findButtonByText(
                root = overlayLayer,
                text = activity.getString(R.string.quick_action_hide_overlay_until_exit)
            )
            assertNotNull(hideButton)
            hideButton!!.performClick()

            assertTrue(controller.isOverlayHiddenUntilFullscreenExitActive())
            assertEquals(1, callbacks.hideUntilExitRequests)
            assertEquals(View.VISIBLE, popupRoot.visibility)
        } finally {
            scope.cancel()
        }
    }

    private fun findButtonByText(root: View, text: String): Button? {
        if (root is Button && root.text?.toString() == text) {
            return root
        }

        if (root !is ViewGroup) {
            return null
        }

        for (index in 0 until root.childCount) {
            val found = findButtonByText(root.getChildAt(index), text)
            if (found != null) {
                return found
            }
        }

        return null
    }

    private fun findTextViewByText(root: View, text: String): TextView? {
        if (root is TextView && root.text?.toString() == text) {
            return root
        }

        if (root !is ViewGroup) {
            return null
        }

        for (index in 0 until root.childCount) {
            val found = findTextViewByText(root.getChildAt(index), text)
            if (found != null) {
                return found
            }
        }

        return null
    }

    private fun findDirectChildOf(root: ViewGroup, view: View?): View? {
        var current = view ?: return null
        while (current.parent is ViewGroup) {
            val parent = current.parent as ViewGroup
            if (parent === root) {
                return current
            }
            current = parent
        }
        return null
    }

    private class TestQuickActionCallbacks : QuickActionOverlayController.Callbacks {
        var hideUntilExitRequests: Int = 0

        override fun onResetAnchorRequested() = Unit

        override fun onExitFullscreenRequested() = Unit

        override fun onDisconnectRequested() = Unit

        override fun onOverlayHiddenUntilFullscreenExit() {
            hideUntilExitRequests++
        }

        override fun buildPerformanceOverlayText(): String = "perf"
    }
}
