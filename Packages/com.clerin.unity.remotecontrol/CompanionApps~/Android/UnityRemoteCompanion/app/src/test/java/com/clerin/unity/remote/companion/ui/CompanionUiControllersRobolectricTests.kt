package com.clerin.unity.remote.companion.ui

import android.content.res.Configuration
import android.os.Looper
import android.view.KeyEvent
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.ImageButton
import android.widget.LinearLayout
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import com.clerin.unity.remote.companion.CompanionAppConfig
import com.clerin.unity.remote.companion.R
import com.clerin.unity.remote.companion.rtc.RtcVideoLayoutMode
import com.clerin.unity.remote.companion.rtc.RtcVideoLayoutPolicy
import com.clerin.unity.remote.companion.rtc.RtcVideoLayoutSettler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.shadows.ShadowAlertDialog
import java.util.concurrent.TimeUnit

@RunWith(RobolectricTestRunner::class)
class CompanionUiControllersRobolectricTests {
    @Test
    fun videoLayoutSettler_keepsFitUntilFillHasSettled() {
        val settler = RtcVideoLayoutSettler(fullscreenFillSettleMs = 200L)

        val first = settler.resolve(
            nowRealtimeMs = 1_000L,
            fullscreenRenderProfileEnabled = true,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1910,
            frameHeight = 1080,
            rawLayoutMode = RtcVideoLayoutMode.FILL
        )
        val settled = settler.resolve(
            nowRealtimeMs = 1_250L,
            fullscreenRenderProfileEnabled = true,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1910,
            frameHeight = 1080,
            rawLayoutMode = RtcVideoLayoutMode.FILL
        )

        assertEquals(RtcVideoLayoutMode.FIT, first.mode)
        assertEquals("settling_fit", first.statusToken)
        assertFalse(first.settled)
        assertEquals(RtcVideoLayoutMode.FILL, settled.mode)
        assertEquals("fill", settled.statusToken)
        assertTrue(settled.settled)
    }

    @Test
    fun videoLayoutSettler_resetsPendingFillWhenCandidateReturnsToFit() {
        val settler = RtcVideoLayoutSettler(fullscreenFillSettleMs = 200L)

        settler.resolve(
            nowRealtimeMs = 1_000L,
            fullscreenRenderProfileEnabled = true,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1910,
            frameHeight = 1080,
            rawLayoutMode = RtcVideoLayoutMode.FILL
        )
        val reset = settler.resolve(
            nowRealtimeMs = 1_050L,
            fullscreenRenderProfileEnabled = true,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1080,
            frameHeight = 1920,
            rawLayoutMode = RtcVideoLayoutMode.FIT
        )
        val nextFill = settler.resolve(
            nowRealtimeMs = 1_100L,
            fullscreenRenderProfileEnabled = true,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1910,
            frameHeight = 1080,
            rawLayoutMode = RtcVideoLayoutMode.FILL
        )

        assertEquals(RtcVideoLayoutMode.FIT, reset.mode)
        assertEquals("fit", reset.statusToken)
        assertTrue(reset.settled)
        assertEquals("settling_fit", nextFill.statusToken)
        assertFalse(nextFill.settled)
    }

    @Test
    fun videoLayoutPolicy_usesFit_WhenNotFullscreen() {
        val mode = RtcVideoLayoutPolicy.resolve(
            fullscreenRenderProfileEnabled = false,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1080,
            frameHeight = 1920,
            fullscreenFillAspectTolerance = 0.03f
        )

        assertEquals(RtcVideoLayoutMode.FIT, mode)
    }

    @Test
    fun videoLayoutPolicy_usesFill_WhenFullscreenAspectMismatchIsSmall() {
        val mode = RtcVideoLayoutPolicy.resolve(
            fullscreenRenderProfileEnabled = true,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1910,
            frameHeight = 1080,
            fullscreenFillAspectTolerance = 0.03f
        )

        assertEquals(RtcVideoLayoutMode.FILL, mode)
    }

    @Test
    fun videoLayoutPolicy_usesFit_WhenFullscreenAspectMismatchIsLarge() {
        val mode = RtcVideoLayoutPolicy.resolve(
            fullscreenRenderProfileEnabled = true,
            rendererWidth = 1920,
            rendererHeight = 1080,
            frameWidth = 1080,
            frameHeight = 1920,
            fullscreenFillAspectTolerance = 0.03f
        )

        assertEquals(RtcVideoLayoutMode.FIT, mode)
    }

    @Test
    fun floatingAnchor_restoresDefaultPositionAndOnlyShowsMenuInFullscreen() {
        val activity = buildActivity()
        val views = inflateMainViews(activity)
        val overlayLayer = attachOverlayLayer(activity, views)
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val quickCallbacks = TestQuickActionCallbacks()
        val quickActionOverlayController = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = quickCallbacks
        )
        var fullscreenActive = false
        val anchorController = CompanionFloatingAnchorController(
            context = activity,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            callbacks = object : CompanionFloatingAnchorController.Callbacks {
                override fun isFullscreenActive(): Boolean = fullscreenActive
            },
            config = CompanionFloatingAnchorController.Config(
                uiPrefsName = "anchor-test-${System.nanoTime()}"
            )
        )

        try {
            layoutRoot(views.rootLayout)
            anchorController.show()
            shadowOf(Looper.getMainLooper()).idle()

            val anchorButton = findImageButtonByContentDescription(
                root = overlayLayer,
                contentDescription = activity.getString(R.string.action_quick_actions_content_desc)
            ) ?: throw AssertionError("Quick action anchor button not found")
            assertEquals(View.VISIBLE, anchorButton.visibility)

            val widthSpan = (overlayLayer.width - anchorButton.width).coerceAtLeast(0)
            val heightSpan = (overlayLayer.height - anchorButton.height).coerceAtLeast(0)
            assertEquals(
                widthSpan * CompanionAppConfig.Preferences.defaultAnchorXRatio,
                anchorButton.x,
                2f
            )
            assertEquals(
                heightSpan * CompanionAppConfig.Preferences.defaultAnchorYRatio,
                anchorButton.y,
                2f
            )

            anchorController.toggleMenu()
            assertFalse(quickActionOverlayController.isMenuVisible())

            fullscreenActive = true
            anchorController.toggleMenu()
            assertTrue(quickActionOverlayController.isMenuVisible())

            anchorController.hide()
            assertEquals(View.GONE, anchorButton.visibility)
            assertFalse(quickActionOverlayController.isMenuVisible())
        } finally {
            scope.cancel()
        }
    }

    @Test
    fun mainScreenLayoutController_appliesLandscapeBaselineWithAdaptiveRail() {
        val activity = buildActivity()
        updateOrientation(activity, Configuration.ORIENTATION_LANDSCAPE)
        setDisplayMetrics(activity, 2400, 1080)
        val views = inflateMainViews(activity)
        val controller = CompanionMainScreenLayoutController(
            rootLayout = views.rootLayout,
            topPanelScrollContainer = views.topPanelScrollContainer,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer
        )

        controller.applyCurrentNonFullscreenBaseline()
        layoutRoot(views.rootLayout, width = 2400, height = 1080)

        assertEquals(LinearLayout.HORIZONTAL, views.rootLayout.orientation)

        val railParams = views.topPanelScrollContainer.layoutParams as LinearLayout.LayoutParams
        val expectedRailWidth = resolveLandscapeRailWidthPx(activity, 2400)
        assertEquals(expectedRailWidth, railParams.width)
        assertEquals(LinearLayout.LayoutParams.MATCH_PARENT, railParams.height)
        assertEquals(View.VISIBLE, views.topPanelScrollContainer.visibility)

        val videoParams = views.videoContainer.layoutParams as LinearLayout.LayoutParams
        assertEquals(0, videoParams.width)
        assertEquals(LinearLayout.LayoutParams.MATCH_PARENT, videoParams.height)
        assertEquals(1f, videoParams.weight)
        assertEquals(0, videoParams.topMargin)
        assertEquals(views.videoContainer.left, views.topPanelScrollContainer.right + videoParams.leftMargin)
    }

    @Test
    fun mainScreenLayoutController_updatesBaselineAcrossOrientationChangeWithoutRecreation() {
        val activity = buildActivity()
        setDisplayMetrics(activity, 1080, 1920)
        val views = inflateMainViews(activity)
        val controller = CompanionMainScreenLayoutController(
            rootLayout = views.rootLayout,
            topPanelScrollContainer = views.topPanelScrollContainer,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer
        )

        controller.applyCurrentNonFullscreenBaseline()
        layoutRoot(views.rootLayout, width = 1080, height = 1920)
        assertEquals(LinearLayout.VERTICAL, views.rootLayout.orientation)

        updateOrientation(activity, Configuration.ORIENTATION_LANDSCAPE)
        setDisplayMetrics(activity, 2400, 1080)
        controller.applyCurrentNonFullscreenBaseline()
        layoutRoot(views.rootLayout, width = 2400, height = 1080)

        assertEquals(LinearLayout.HORIZONTAL, views.rootLayout.orientation)
        assertEquals(View.VISIBLE, views.topPanelScrollContainer.visibility)
        val videoParams = views.videoContainer.layoutParams as LinearLayout.LayoutParams
        assertEquals(0, videoParams.topMargin)
        assertTrue(videoParams.leftMargin > 0)
    }

    @Test
    fun fullscreenExit_restoresLandscapeBaselineWhenStartedInLandscape() {
        val activity = buildActivity()
        updateOrientation(activity, Configuration.ORIENTATION_LANDSCAPE)
        setDisplayMetrics(activity, 2400, 1080)
        val views = inflateMainViews(activity)
        val mainScreenLayoutController = CompanionMainScreenLayoutController(
            rootLayout = views.rootLayout,
            topPanelScrollContainer = views.topPanelScrollContainer,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer
        )
        mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        val overlayLayer = attachOverlayLayer(activity, views)
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val quickActionOverlayController = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = TestQuickActionCallbacks()
        )
        lateinit var fullscreenController: CompanionFullscreenController
        val floatingAnchorController = CompanionFloatingAnchorController(
            context = activity,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            callbacks = object : CompanionFloatingAnchorController.Callbacks {
                override fun isFullscreenActive(): Boolean = fullscreenController.isFullscreen()
            }
        )
        val fullscreenCallbacks = TestFullscreenCallbacks()
        fullscreenCallbacks.applyCurrentNonFullscreenBaselineAction = {
            mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        }
        fullscreenController = CompanionFullscreenController(
            activity = activity,
            rootLayout = views.rootLayout,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            floatingAnchorController = floatingAnchorController,
            callbacks = fullscreenCallbacks
        )

        try {
            layoutRoot(views.rootLayout, width = 2400, height = 1080)

            invokeEnterFullscreen(fullscreenController, CompanionFullscreenMode.LANDSCAPE)
            shadowOf(Looper.getMainLooper()).idle()
            assertTrue(fullscreenController.isFullscreen())

            fullscreenController.exitFullscreen()
            shadowOf(Looper.getMainLooper()).idleFor(120, TimeUnit.MILLISECONDS)

            assertEquals(LinearLayout.HORIZONTAL, views.rootLayout.orientation)
            assertEquals(View.VISIBLE, views.topPanelScrollContainer.visibility)
            val railParams = views.topPanelScrollContainer.layoutParams as LinearLayout.LayoutParams
            assertEquals(resolveLandscapeRailWidthPx(activity, 2400), railParams.width)
            val videoParams = views.videoContainer.layoutParams as LinearLayout.LayoutParams
            assertEquals(0, videoParams.topMargin)
            assertTrue(videoParams.leftMargin > 0)
        } finally {
            scope.cancel()
        }
    }

    @Test
    fun fullscreenModePicker_entersAndExitsFullscreenWithAnchorVisibility() {
        val activity = buildActivity()
        val views = inflateMainViews(activity)
        val mainScreenLayoutController = CompanionMainScreenLayoutController(
            rootLayout = views.rootLayout,
            topPanelScrollContainer = views.topPanelScrollContainer,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer
        )
        mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        val overlayLayer = attachOverlayLayer(activity, views)
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val quickCallbacks = TestQuickActionCallbacks()
        val quickActionOverlayController = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = quickCallbacks
        )
        lateinit var fullscreenController: CompanionFullscreenController
        val floatingAnchorController = CompanionFloatingAnchorController(
            context = activity,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            callbacks = object : CompanionFloatingAnchorController.Callbacks {
                override fun isFullscreenActive(): Boolean = fullscreenController.isFullscreen()
            },
            config = CompanionFloatingAnchorController.Config(
                uiPrefsName = "fullscreen-anchor-test-${System.nanoTime()}"
            )
        )
        val fullscreenCallbacks = TestFullscreenCallbacks()
        fullscreenCallbacks.applyCurrentNonFullscreenBaselineAction = {
            mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        }
        fullscreenController = CompanionFullscreenController(
            activity = activity,
            rootLayout = views.rootLayout,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            floatingAnchorController = floatingAnchorController,
            callbacks = fullscreenCallbacks,
            config = CompanionFullscreenController.Config(
                uiPrefsName = "fullscreen-test-${System.nanoTime()}"
            )
        )

        try {
            val initialPaddingLeft = views.rootLayout.paddingLeft
            layoutRoot(views.rootLayout)

            fullscreenController.showModePicker()
            val dialog = ShadowAlertDialog.getLatestAlertDialog() as AlertDialog
            val listView = dialog.listView
            val selectedIndex =
                if (activity.resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE) {
                    1
                } else {
                    0
                }
            val itemView = listView.adapter.getView(selectedIndex, null, listView)
            listView.performItemClick(itemView, selectedIndex, listView.adapter.getItemId(selectedIndex))
            shadowOf(Looper.getMainLooper()).idle()

            assertTrue(fullscreenController.isFullscreen())
            assertEquals(View.GONE, views.topPanel.visibility)
            assertEquals(0, views.rootLayout.paddingLeft)
            assertTrue(fullscreenCallbacks.renderProfileChanges.contains(true))

            val anchorButton = findImageButtonByContentDescription(
                root = overlayLayer,
                contentDescription = activity.getString(R.string.action_quick_actions_content_desc)
            ) ?: throw AssertionError("Quick action anchor button not found")
            assertEquals(View.VISIBLE, anchorButton.visibility)

            quickActionOverlayController.setFullscreenConnectionPopup(
                CompanionFullscreenConnectionPopupContent(
                    title = activity.getString(R.string.popup_fullscreen_connection_waiting_title),
                    message = activity.getString(R.string.popup_fullscreen_connection_waiting_message)
                )
            )
            val popupRoot = findDirectChildOf(
                overlayLayer,
                findTextViewByText(
                    root = overlayLayer,
                    text = activity.getString(R.string.popup_fullscreen_connection_waiting_title)
                )
            ) ?: throw AssertionError("Fullscreen connection popup not found")
            assertEquals(View.VISIBLE, popupRoot.visibility)

            fullscreenController.exitFullscreen()
            shadowOf(Looper.getMainLooper()).idleFor(700, TimeUnit.MILLISECONDS)

            assertFalse(fullscreenController.isFullscreen())
            assertEquals(View.VISIBLE, views.topPanelScrollContainer.visibility)
            assertEquals(initialPaddingLeft, views.rootLayout.paddingLeft)
            assertEquals(listOf(true, false), fullscreenCallbacks.renderProfileChanges)
            assertTrue(fullscreenCallbacks.helloRefreshRequests.isEmpty())
            assertEquals(View.GONE, popupRoot.visibility)

            val enterFullscreenButton = findImageButtonByContentDescription(
                root = overlayLayer,
                contentDescription = activity.getString(R.string.action_fullscreen_enter_content_desc)
            ) ?: throw AssertionError("Enter fullscreen button not found")
            assertEquals(View.VISIBLE, enterFullscreenButton.visibility)
        } finally {
            scope.cancel()
        }
    }

    @Test
    fun fullscreenTeardownExit_restoresBaselineWithoutHelloRefreshOrTransitionLogs() {
        val activity = buildActivity()
        val views = inflateMainViews(activity)
        val mainScreenLayoutController = CompanionMainScreenLayoutController(
            rootLayout = views.rootLayout,
            topPanelScrollContainer = views.topPanelScrollContainer,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer
        )
        mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        val overlayLayer = attachOverlayLayer(activity, views)
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val quickCallbacks = TestQuickActionCallbacks()
        val quickActionOverlayController = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = quickCallbacks
        )
        lateinit var fullscreenController: CompanionFullscreenController
        val floatingAnchorController = CompanionFloatingAnchorController(
            context = activity,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            callbacks = object : CompanionFloatingAnchorController.Callbacks {
                override fun isFullscreenActive(): Boolean = fullscreenController.isFullscreen()
            },
            config = CompanionFloatingAnchorController.Config(
                uiPrefsName = "fullscreen-teardown-anchor-test-${System.nanoTime()}"
            )
        )
        val fullscreenCallbacks = TestFullscreenCallbacks()
        fullscreenCallbacks.applyCurrentNonFullscreenBaselineAction = {
            mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        }
        fullscreenController = CompanionFullscreenController(
            activity = activity,
            rootLayout = views.rootLayout,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            floatingAnchorController = floatingAnchorController,
            callbacks = fullscreenCallbacks,
            config = CompanionFullscreenController.Config(
                uiPrefsName = "fullscreen-teardown-test-${System.nanoTime()}"
            )
        )

        try {
            val initialPaddingLeft = views.rootLayout.paddingLeft
            val initialPaddingTop = views.rootLayout.paddingTop
            val initialPaddingRight = views.rootLayout.paddingRight
            val initialPaddingBottom = views.rootLayout.paddingBottom
            layoutRoot(views.rootLayout)

            invokeEnterFullscreen(
                fullscreenController,
                if (activity.resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE) {
                    CompanionFullscreenMode.LANDSCAPE
                } else {
                    CompanionFullscreenMode.PORTRAIT
                }
            )
            shadowOf(Looper.getMainLooper()).idle()

            assertTrue(fullscreenController.isFullscreen())
            val anchorButton = findImageButtonByContentDescription(
                root = overlayLayer,
                contentDescription = activity.getString(R.string.action_quick_actions_content_desc)
            ) ?: throw AssertionError("Quick action anchor button not found")
            assertEquals(View.VISIBLE, anchorButton.visibility)
            quickActionOverlayController.setFullscreenConnectionPopup(
                CompanionFullscreenConnectionPopupContent(
                    title = activity.getString(R.string.popup_fullscreen_connection_retrying_title),
                    message = activity.getString(R.string.popup_fullscreen_connection_retrying_message)
                )
            )
            val popupRoot = findDirectChildOf(
                overlayLayer,
                findTextViewByText(
                    root = overlayLayer,
                    text = activity.getString(R.string.popup_fullscreen_connection_retrying_title)
                )
            ) ?: throw AssertionError("Fullscreen connection popup not found")
            assertEquals(View.VISIBLE, popupRoot.visibility)

            val verboseCountBeforeTeardown = fullscreenCallbacks.verboseEvents.size
            val helloCountBeforeTeardown = fullscreenCallbacks.helloRefreshRequests.size

            fullscreenController.exitFullscreenForTeardown()
            shadowOf(Looper.getMainLooper()).idleFor(700, TimeUnit.MILLISECONDS)

            assertFalse(fullscreenController.isFullscreen())
            assertEquals(View.VISIBLE, views.topPanelScrollContainer.visibility)
            assertEquals(initialPaddingLeft, views.rootLayout.paddingLeft)
            assertEquals(initialPaddingTop, views.rootLayout.paddingTop)
            assertEquals(initialPaddingRight, views.rootLayout.paddingRight)
            assertEquals(initialPaddingBottom, views.rootLayout.paddingBottom)
            assertEquals(View.GONE, anchorButton.visibility)
            assertEquals(listOf(true, false), fullscreenCallbacks.renderProfileChanges)
            assertEquals(helloCountBeforeTeardown, fullscreenCallbacks.helloRefreshRequests.size)
            assertEquals(verboseCountBeforeTeardown, fullscreenCallbacks.verboseEvents.size)
            assertEquals(View.GONE, popupRoot.visibility)

            val enterFullscreenButton = findImageButtonByContentDescription(
                root = overlayLayer,
                contentDescription = activity.getString(R.string.action_fullscreen_enter_content_desc)
            ) ?: throw AssertionError("Enter fullscreen button not found")
            assertEquals(View.VISIBLE, enterFullscreenButton.visibility)
        } finally {
            scope.cancel()
        }
    }

    @Test
    fun fullscreenTransition_orientationChangeSendsSingleSettledHello() {
        val activity = buildActivity()
        val views = inflateMainViews(activity)
        val mainScreenLayoutController = CompanionMainScreenLayoutController(
            rootLayout = views.rootLayout,
            topPanelScrollContainer = views.topPanelScrollContainer,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer
        )
        mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        val overlayLayer = attachOverlayLayer(activity, views)
        val scope = CoroutineScope(SupervisorJob() + Dispatchers.Unconfined)
        val quickCallbacks = TestQuickActionCallbacks()
        val quickActionOverlayController = QuickActionOverlayController(
            context = activity,
            overlayLayer = overlayLayer,
            scope = scope,
            callbacks = quickCallbacks
        )
        lateinit var fullscreenController: CompanionFullscreenController
        val floatingAnchorController = CompanionFloatingAnchorController(
            context = activity,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            callbacks = object : CompanionFloatingAnchorController.Callbacks {
                override fun isFullscreenActive(): Boolean = fullscreenController.isFullscreen()
            },
            config = CompanionFloatingAnchorController.Config(
                uiPrefsName = "fullscreen-transition-anchor-test-${System.nanoTime()}"
            )
        )
        val fullscreenCallbacks = TestFullscreenCallbacks()
        fullscreenCallbacks.applyCurrentNonFullscreenBaselineAction = {
            mainScreenLayoutController.applyCurrentNonFullscreenBaseline()
        }
        fullscreenController = CompanionFullscreenController(
            activity = activity,
            rootLayout = views.rootLayout,
            topPanel = views.topPanel,
            videoContainer = views.videoContainer,
            overlayLayer = overlayLayer,
            quickActionOverlayController = quickActionOverlayController,
            floatingAnchorController = floatingAnchorController,
            callbacks = fullscreenCallbacks,
            config = CompanionFullscreenController.Config(
                uiPrefsName = "fullscreen-transition-test-${System.nanoTime()}",
                configChangeHelloRefreshDelayMs = 16L,
                fullscreenOrientationApplyTimeoutMs = 24L
            )
        )

        try {
            layoutRoot(views.rootLayout)
            val targetMode =
                if (activity.resources.configuration.orientation == Configuration.ORIENTATION_LANDSCAPE) {
                    CompanionFullscreenMode.PORTRAIT
                } else {
                    CompanionFullscreenMode.LANDSCAPE
                }

            invokeEnterFullscreen(fullscreenController, targetMode)
            updateOrientation(
                activity,
                if (targetMode == CompanionFullscreenMode.LANDSCAPE) {
                    Configuration.ORIENTATION_LANDSCAPE
                } else {
                    Configuration.ORIENTATION_PORTRAIT
                }
            )
            setDisplayMetrics(
                activity,
                if (targetMode == CompanionFullscreenMode.LANDSCAPE) 2400 else 1080,
                if (targetMode == CompanionFullscreenMode.LANDSCAPE) 1080 else 2400
            )
            fullscreenController.onConfigurationChanged()
            fullscreenController.onConfigurationChanged()
            shadowOf(Looper.getMainLooper()).idleFor(120, TimeUnit.MILLISECONDS)

            assertTrue(fullscreenController.isFullscreen())
            assertEquals(1, fullscreenCallbacks.helloRefreshRequests.size)
            val expectedSignature =
                if (targetMode == CompanionFullscreenMode.LANDSCAPE) "2400x1080" else "1080x2400"
            assertTrue(
                fullscreenCallbacks.verboseEvents.any { it.startsWith("display_transition_started:") }
            )
            assertTrue(
                fullscreenCallbacks.verboseEvents.any {
                    it.startsWith("display_transition_settled:") &&
                        it.contains("signature=$expectedSignature") &&
                        it.contains("elapsedMs=")
                }
            )
            assertTrue(
                fullscreenCallbacks.verboseEvents.any {
                    it.startsWith("hello_refresh_sent:") && it.contains("signature=$expectedSignature")
                }
            )

            fullscreenController.exitFullscreen()
            shadowOf(Looper.getMainLooper()).idleFor(120, TimeUnit.MILLISECONDS)

            assertEquals(
                if (targetMode == CompanionFullscreenMode.LANDSCAPE) {
                    LinearLayout.HORIZONTAL
                } else {
                    LinearLayout.VERTICAL
                },
                views.rootLayout.orientation
            )
            assertEquals(View.VISIBLE, views.topPanelScrollContainer.visibility)
        } finally {
            scope.cancel()
        }
    }

    private fun buildActivity(): AppCompatActivity {
        return Robolectric.buildActivity(AppCompatActivity::class.java).setup().get().apply {
            setTheme(R.style.Theme_UnityRemoteCompanion)
        }
    }

    private fun inflateMainViews(activity: AppCompatActivity): TestActivityViews {
        val root = LayoutInflater.from(activity).inflate(R.layout.activity_main, null, false) as LinearLayout
        activity.setContentView(root)
        return TestActivityViews(
            rootLayout = root,
            topPanelScrollContainer = root.findViewById(R.id.topPanelScrollContainer),
            topPanel = root.findViewById(R.id.topPanel),
            videoContainer = root.findViewById(R.id.videoContainer)
        )
    }

    private fun attachOverlayLayer(activity: AppCompatActivity, views: TestActivityViews): FrameLayout {
        val overlayLayer = FrameLayout(activity).apply {
            layoutParams = FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT
            )
            clipChildren = false
            clipToPadding = false
        }
        views.videoContainer.addView(overlayLayer)
        return overlayLayer
    }

    private fun layoutRoot(root: View, width: Int = 1080, height: Int = 1920) {
        val widthSpec = View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY)
        val heightSpec = View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY)
        root.measure(widthSpec, heightSpec)
        root.layout(0, 0, width, height)
        shadowOf(Looper.getMainLooper()).idle()
    }

    private fun findImageButtonByContentDescription(root: View, contentDescription: String): ImageButton? {
        if (root is ImageButton && root.contentDescription?.toString() == contentDescription) {
            return root
        }

        if (root !is ViewGroup) {
            return null
        }

        for (index in 0 until root.childCount) {
            val found = findImageButtonByContentDescription(root.getChildAt(index), contentDescription)
            if (found != null) {
                return found
            }
        }

        return null
    }

    private fun findTextViewByText(root: View, text: String): android.widget.TextView? {
        if (root is android.widget.TextView && root.text?.toString() == text) {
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

    private fun invokeEnterFullscreen(
        controller: CompanionFullscreenController,
        mode: CompanionFullscreenMode
    ) {
        val method = CompanionFullscreenController::class.java.getDeclaredMethod(
            "enterFullscreen",
            CompanionFullscreenMode::class.java
        )
        method.isAccessible = true
        method.invoke(controller, mode)
    }

    @Suppress("DEPRECATION")
    private fun updateOrientation(activity: AppCompatActivity, orientation: Int) {
        val configuration = Configuration(activity.resources.configuration)
        configuration.orientation = orientation
        activity.resources.updateConfiguration(configuration, activity.resources.displayMetrics)
    }

    private fun setDisplayMetrics(activity: AppCompatActivity, width: Int, height: Int) {
        activity.resources.displayMetrics.widthPixels = width
        activity.resources.displayMetrics.heightPixels = height
    }

    private fun resolveLandscapeRailWidthPx(activity: AppCompatActivity, widthPx: Int): Int {
        val density = activity.resources.displayMetrics.density
        val minWidthPx = (320 * density).toInt()
        val maxWidthPx = (420 * density).toInt()
        return (widthPx * 0.36f).toInt().coerceIn(minWidthPx, maxWidthPx)
    }

    private data class TestActivityViews(
        val rootLayout: LinearLayout,
        val topPanelScrollContainer: View,
        val topPanel: LinearLayout,
        val videoContainer: FrameLayout
    )

    private class TestQuickActionCallbacks : QuickActionOverlayController.Callbacks {
        override fun onResetAnchorRequested() = Unit

        override fun onExitFullscreenRequested() = Unit

        override fun onDisconnectRequested() = Unit

        override fun onOverlayHiddenUntilFullscreenExit() = Unit

        override fun buildPerformanceOverlayText(): String = "perf"
    }

    private class TestFullscreenCallbacks : CompanionFullscreenController.Callbacks {
        val renderProfileChanges = mutableListOf<Boolean>()
        val verboseEvents = mutableListOf<String>()
        val helloRefreshRequests = mutableListOf<Pair<Long, Boolean>>()
        var applyCurrentNonFullscreenBaselineAction: () -> Unit = {}

        override fun updateStatus(message: String) = Unit

        override fun isInputReady(): Boolean = false

        override fun sendBackKeyToHost() = Unit

        override fun sendKeyboardFrameToHost(event: KeyEvent) = Unit

        override fun onFullscreenRenderProfileChanged(enabled: Boolean) {
            renderProfileChanges += enabled
        }

        override fun onFullscreenStateChanged(enabled: Boolean) = Unit

        override fun applyCurrentNonFullscreenBaseline() {
            applyCurrentNonFullscreenBaselineAction()
        }

        override fun onVerbose(message: String) {
            verboseEvents += message
        }

        override fun onHelloRefreshRequested(delayMs: Long, sendImmediately: Boolean) {
            helloRefreshRequests += delayMs to sendImmediately
        }
    }
}
