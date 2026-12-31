using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.RegularExpressions;
using Clerin.UnityRemoteControl.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class HostPipelineAndLatencyTests
    {
        [Test]
        public void HostTickPipeline_ExecutesStagesInOrder_AndContinuesOnFailure()
        {
            var executed = new List<string>();
            var errors = new List<string>();
            var pipeline = new HostTickPipeline();
            var stages = new IHostTickStage[]
            {
                new DelegateHostTickStage("a", () => executed.Add("a")),
                new DelegateHostTickStage("b", () => throw new InvalidOperationException("boom")),
                new DelegateHostTickStage("c", () => executed.Add("c")),
            };

            pipeline.Execute(stages, (stage, ex) =>
            {
                errors.Add($"{stage?.Name}:{ex.GetType().Name}");
            });

            CollectionAssert.AreEqual(new[] { "a", "c" }, executed);
            CollectionAssert.AreEqual(new[] { "b:InvalidOperationException" }, errors);
        }

        [Test]
        public void HostLatencyEstimator_RecordsReasonableAverageFromPong()
        {
            var estimator = new HostLatencyEstimator();
            estimator.TrackPendingPing("p1", hostSendTimestampMs: 1_000, maxPendingPings: 32);
            Assert.That(estimator.TryResolveTrackedPing("p1", out var resolvedSendTimestampMs), Is.True);
            Assert.That(resolvedSendTimestampMs, Is.EqualTo(1_000));

            var pong = new ControlMessage
            {
                pingId = "p1",
                clientReceiveTimestampMs = 1_035,
                clientSendTimestampMs = 1_045,
                clientDecodeTimestampMs = 1_048,
                clientRenderTimestampMs = 1_050,
            };

            var recorded = estimator.TryRecordPong(
                hostSendTimestampMs: 1_000,
                hostReceiveTimestampMs: 1_100,
                message: pong,
                latencyWindowMs: 1_000,
                maxReasonableLatencyMs: 5_000,
                clockOffsetSmoothing: 0.2,
                out var averageLatencyMs);

            Assert.That(recorded, Is.True);
            Assert.That(averageLatencyMs, Is.GreaterThanOrEqualTo(0d));
            Assert.That(averageLatencyMs, Is.LessThan(5_000d));
        }

        [Test]
        public void HostLatencyEstimator_TranslatesClientTimestampToHostClock_AfterPong()
        {
            var estimator = new HostLatencyEstimator();

            Assert.That(estimator.TryTranslateClientTimestampToHostClock(1_050, out _), Is.False);
            Assert.That(estimator.TryRecordPong(
                hostSendTimestampMs: 1_000,
                hostReceiveTimestampMs: 1_100,
                message: new ControlMessage
                {
                    clientReceiveTimestampMs = 1_035,
                    clientSendTimestampMs = 1_045,
                    clientDecodeTimestampMs = 1_048,
                    clientRenderTimestampMs = 1_050,
                },
                latencyWindowMs: 1_000,
                maxReasonableLatencyMs: 5_000,
                clockOffsetSmoothing: 0.2,
                out _), Is.True);

            Assert.That(estimator.TryTranslateClientTimestampToHostClock(1_050, out var translatedHostTimestampMs), Is.True);
            Assert.That(translatedHostTimestampMs, Is.EqualTo(1_060d).Within(0.001d));
        }

        [Test]
        public void HostDisplayFrameAgeEstimator_RecordsAverageFromCorrelatedPong()
        {
            var latencyEstimator = new HostLatencyEstimator();
            var frameAgeEstimator = new HostDisplayFrameAgeEstimator();
            var pong = new ControlMessage
            {
                hostVideoFrameTimestampMs = 1_020,
                hostVideoFrameSequence = 7,
                clientReceiveTimestampMs = 1_035,
                clientSendTimestampMs = 1_045,
                clientDecodeTimestampMs = 1_048,
                clientRenderTimestampMs = 1_050,
            };

            Assert.That(latencyEstimator.TryRecordPong(
                hostSendTimestampMs: 1_000,
                hostReceiveTimestampMs: 1_100,
                message: pong,
                latencyWindowMs: 1_000,
                maxReasonableLatencyMs: 5_000,
                clockOffsetSmoothing: 0.2,
                out _), Is.True);

            Assert.That(frameAgeEstimator.TryRecordPong(
                hostReceiveTimestampMs: 1_100,
                message: pong,
                latencyEstimator: latencyEstimator,
                latencyWindowMs: 1_000,
                maxReasonableLatencyMs: 5_000,
                out var averageFrameAgeMs), Is.True);
            Assert.That(averageFrameAgeMs, Is.EqualTo(40d).Within(0.001d));
        }

        [Test]
        public void HostDisplayFrameAgeEstimator_IgnoresPongWithoutHostFrameTimestamp()
        {
            var latencyEstimator = new HostLatencyEstimator();
            var frameAgeEstimator = new HostDisplayFrameAgeEstimator();
            var pong = new ControlMessage
            {
                clientReceiveTimestampMs = 1_035,
                clientSendTimestampMs = 1_045,
                clientDecodeTimestampMs = 1_048,
                clientRenderTimestampMs = 1_050,
            };

            Assert.That(latencyEstimator.TryRecordPong(
                hostSendTimestampMs: 1_000,
                hostReceiveTimestampMs: 1_100,
                message: pong,
                latencyWindowMs: 1_000,
                maxReasonableLatencyMs: 5_000,
                clockOffsetSmoothing: 0.2,
                out _), Is.True);

            Assert.That(frameAgeEstimator.TryRecordPong(
                hostReceiveTimestampMs: 1_100,
                message: pong,
                latencyEstimator: latencyEstimator,
                latencyWindowMs: 1_000,
                maxReasonableLatencyMs: 5_000,
                out _), Is.False);
            Assert.That(frameAgeEstimator.AverageFrameAgeMs, Is.NaN);
        }

        [Test]
        public void RemoteHostService_HandlePong_UpdatesControlLatencyAndDisplayFrameAgeMetrics()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();

            try
            {
                SetPrivateField(service, "_webrtcSession", new WebRtcHostSession(settings));
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeSessionId", "session-a");

                var hostSendTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 100L;
                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "ping-1",
                        sessionId = "session-a",
                        hostTimestampMs = hostSendTimestampMs,
                        hostVideoFrameTimestampMs = hostSendTimestampMs + 20L,
                        hostVideoFrameSequence = 7L,
                        clientReceiveTimestampMs = hostSendTimestampMs + 30L,
                        clientSendTimestampMs = hostSendTimestampMs + 40L,
                        clientDecodeTimestampMs = hostSendTimestampMs + 45L,
                        clientRenderTimestampMs = hostSendTimestampMs + 50L,
                    });

                Assert.That(service.OneSecondAveragePcToMobileLatencyMs, Is.Not.NaN);
                Assert.That(service.OneSecondAverageMobileDisplayFrameAgeMs, Is.Not.NaN);
                var snapshot = service.CurrentSteadyStateTelemetry;
                Assert.That(snapshot.ControlLatencyMs, Is.EqualTo(service.OneSecondAveragePcToMobileLatencyMs));
                Assert.That(snapshot.DisplayFrameAgeMs, Is.EqualTo(service.OneSecondAverageMobileDisplayFrameAgeMs));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_HandlePong_LeavesDisplayFrameAgeNaNWithoutHostFrameTimestamp()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();

            try
            {
                SetPrivateField(service, "_webrtcSession", new WebRtcHostSession(settings));
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeSessionId", "session-a");

                var hostSendTimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 100L;
                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "ping-1",
                        sessionId = "session-a",
                        hostTimestampMs = hostSendTimestampMs,
                        clientReceiveTimestampMs = hostSendTimestampMs + 30L,
                        clientSendTimestampMs = hostSendTimestampMs + 40L,
                        clientDecodeTimestampMs = hostSendTimestampMs + 45L,
                        clientRenderTimestampMs = hostSendTimestampMs + 50L,
                    });

                Assert.That(service.OneSecondAveragePcToMobileLatencyMs, Is.Not.NaN);
                Assert.That(service.OneSecondAverageMobileDisplayFrameAgeMs, Is.NaN);
                Assert.That(service.CurrentSteadyStateTelemetry.DisplayFrameAgeMs, Is.NaN);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_SyncStreamingTelemetrySnapshot_UpdatesCurrentSteadyStateTelemetry()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();

            try
            {
                var session = new WebRtcHostSession(settings);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(session, "<OutboundVideoBitrateKbps>k__BackingField", 2_048d);
                SetPrivateField(session, "<OutboundVideoFramesPerSecond>k__BackingField", 60d);

                InvokePrivateMethod(service, "TransitionTo", HostRuntimeState.Streaming);
                InvokePrivateMethod(service, "SyncStreamingTelemetrySnapshot");

                var snapshot = service.CurrentSteadyStateTelemetry;
                Assert.That(snapshot.SenderBitrateKbps, Is.EqualTo(2_048d));
                Assert.That(snapshot.SenderFps, Is.EqualTo(60d));
                Assert.That(service.MobileDownloadKbps, Is.EqualTo(2_048d));
                Assert.That(service.MobileDownloadFps, Is.EqualTo(60d));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_UpdatesCurrentSteadyStateTelemetry_FromStreamingStatus()
        {
            var service = new RemoteHostService();

            InvokePrivateMethod(service, "OnWebRtcStatusChanged", "video_params:fps=60,min=1000000,max=4000000");
            InvokePrivateMethod(service, "OnWebRtcStatusChanged", "graphics_sync_timeout:250ms");

            var snapshot = service.CurrentSteadyStateTelemetry;
            Assert.That(snapshot.ConfiguredVideoFps, Is.EqualTo(60));
            Assert.That(snapshot.ConfiguredMinBitrateKbps, Is.EqualTo(1_000d));
            Assert.That(snapshot.ConfiguredMaxBitrateKbps, Is.EqualTo(4_000d));
            Assert.That(snapshot.GraphicsSyncTimeoutMs, Is.EqualTo(250));
        }

        [Test]
        public void RemoteHostService_HandleTelemetryEvent_UpdatesCurrentSteadyStateTelemetry_FromDecodeJitterPayload()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();

            try
            {
                SetPrivateField(service, "_webrtcSession", new WebRtcHostSession(settings));
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeSessionId", "session-a");

                var client = new SignalingServer.ClientConnection
                {
                    clientId = "client-a",
                    deviceId = "device-a",
                };

                InvokePrivateMethod(
                    service,
                    "HandleTelemetryEvent",
                    client,
                    new ControlMessage
                    {
                        sessionId = "session-a",
                        telemetryType = "video_decode_jitter_spike",
                        telemetryPayload = "schema=v2,delta=30ms,avg=10ms,threshold=20ms,burst=2,frames_since_last_spike=5,gc_count=1,gc_time=2ms,mode=balanced",
                    });
                InvokePrivateMethod(
                    service,
                    "HandleTelemetryEvent",
                    client,
                    new ControlMessage
                    {
                        sessionId = "session-a",
                        telemetryType = "video_decode_jitter_spike",
                        telemetryPayload = "schema=v2,delta=31ms,avg=11ms,threshold=21ms,burst=3,frames_since_last_spike=6,gc_count=2,gc_time=3ms,mode=balanced",
                    });

                var summary = service.CurrentSteadyStateTelemetry.DecodeJitter;
                Assert.That(summary.SpikeCount, Is.EqualTo(2));
                Assert.That(summary.LastDeltaMs, Is.EqualTo(31d));
                Assert.That(summary.LastAvgMs, Is.EqualTo(11d));
                Assert.That(summary.LastThresholdMs, Is.EqualTo(21d));
                Assert.That(summary.LastBurstCount, Is.EqualTo(3));
                Assert.That(summary.LastFramesSinceSpike, Is.EqualTo(6));
                Assert.That(summary.LastMobileGcCount, Is.EqualTo(2));
                Assert.That(summary.LastMobileGcTimeMs, Is.EqualTo(3d));
                Assert.That(summary.MobileGcStepOnJitterCount, Is.EqualTo(1));
                Assert.That(summary.LastMode, Is.EqualTo("balanced"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void HostLatencyEstimator_EvictsExpiredPendingPings()
        {
            var estimator = new HostLatencyEstimator();
            estimator.TrackPendingPing("old", hostSendTimestampMs: 1_000, maxPendingPings: 32);
            estimator.TrackPendingPing("new", hostSendTimestampMs: 1_900, maxPendingPings: 32);

            estimator.EvictExpiredPendingPings(nowTimestampMs: 2_500, pendingPingExpireMs: 1_000);
            Assert.That(estimator.TryResolveTrackedPing("old", out _), Is.False);
            Assert.That(estimator.TryResolveTrackedPing("new", out _), Is.True);
        }

        [Test]
        public void SessionRouteCoordinator_UsesDynamicReconfigure_OnOrientationFlip_WhenEligible()
        {
            var coordinator = new SessionRouteCoordinator();
            var client = new SignalingServer.ClientConnection
            {
                clientId = "route-a",
                screenWidth = 2280,
                screenHeight = 1080,
            };

            var shouldRestart = coordinator.ShouldRestartForDisplayChange(
                client,
                activeClientId: "route-a",
                hasActiveWebRtcSession: true,
                isPlaying: true,
                resolutionMode: VideoResolutionMode.AutoMobileAspect,
                previousScreenWidth: 1080,
                previousScreenHeight: 2280,
                displayChangeRestartAreaDeltaThreshold: 0.08d,
                hasPendingDisplayChangeRestart: false,
                currentSessionHealthy: true);

            Assert.That(shouldRestart, Is.False);
            var decision = coordinator.EvaluateDisplayChangeTransition(
                client,
                activeClientId: "route-a",
                hasActiveWebRtcSession: true,
                isPlaying: true,
                resolutionMode: VideoResolutionMode.AutoMobileAspect,
                previousScreenWidth: 1080,
                previousScreenHeight: 2280,
                displayChangeRestartAreaDeltaThreshold: 0.08d,
                hasPendingDisplayChangeRestart: false,
                currentSessionHealthy: true);
            Assert.That(decision.HandlingMode, Is.EqualTo(DisplayChangeHandlingMode.DynamicReconfigure));
        }

        [Test]
        public void SessionRouteCoordinator_FallsBackToRestart_OnOrientationFlip_WhenSessionIsUnhealthy()
        {
            var coordinator = new SessionRouteCoordinator();
            var client = new SignalingServer.ClientConnection
            {
                clientId = "route-a",
                screenWidth = 2280,
                screenHeight = 1080,
            };

            var shouldRestart = coordinator.ShouldRestartForDisplayChange(
                client,
                activeClientId: "route-a",
                hasActiveWebRtcSession: true,
                isPlaying: true,
                resolutionMode: VideoResolutionMode.AutoMobileAspect,
                previousScreenWidth: 1080,
                previousScreenHeight: 2280,
                displayChangeRestartAreaDeltaThreshold: 0.08d,
                hasPendingDisplayChangeRestart: false,
                currentSessionHealthy: false);

            Assert.That(shouldRestart, Is.True);
        }

        [Test]
        public void SessionRouteCoordinator_DoesNotRestart_WhenDisplayIsEffectivelyUnchanged()
        {
            var coordinator = new SessionRouteCoordinator();
            var client = new SignalingServer.ClientConnection
            {
                clientId = "route-a",
                screenWidth = 1082,
                screenHeight = 2278,
            };

            var shouldRestart = coordinator.ShouldRestartForDisplayChange(
                client,
                activeClientId: "route-a",
                hasActiveWebRtcSession: true,
                isPlaying: true,
                resolutionMode: VideoResolutionMode.AutoMobileAspect,
                previousScreenWidth: 1080,
                previousScreenHeight: 2280,
                displayChangeRestartAreaDeltaThreshold: 0.08d,
                hasPendingDisplayChangeRestart: false,
                currentSessionHealthy: true);

            Assert.That(shouldRestart, Is.False);
        }

        [Test]
        public void SessionRouteCoordinator_UsesDynamicReconfigure_WhenDisplayAreaDeltaExceedsThreshold()
        {
            var coordinator = new SessionRouteCoordinator();
            var client = new SignalingServer.ClientConnection
            {
                clientId = "route-a",
                screenWidth = 1080,
                screenHeight = 1600,
            };

            var shouldRestart = coordinator.ShouldRestartForDisplayChange(
                client,
                activeClientId: "route-a",
                hasActiveWebRtcSession: true,
                isPlaying: true,
                resolutionMode: VideoResolutionMode.AutoMobileAspect,
                previousScreenWidth: 1080,
                previousScreenHeight: 2280,
                displayChangeRestartAreaDeltaThreshold: 0.08d,
                hasPendingDisplayChangeRestart: false,
                currentSessionHealthy: true);

            Assert.That(shouldRestart, Is.False);
            var decision = coordinator.EvaluateDisplayChangeTransition(
                client,
                activeClientId: "route-a",
                hasActiveWebRtcSession: true,
                isPlaying: true,
                resolutionMode: VideoResolutionMode.AutoMobileAspect,
                previousScreenWidth: 1080,
                previousScreenHeight: 2280,
                displayChangeRestartAreaDeltaThreshold: 0.08d,
                hasPendingDisplayChangeRestart: false,
                currentSessionHealthy: true);
            Assert.That(decision.HandlingMode, Is.EqualTo(DisplayChangeHandlingMode.DynamicReconfigure));
        }

        [Test]
        public void SessionRouteCoordinator_WaitsForFreshHello_BeforeFirstAutoResolutionStart()
        {
            var coordinator = new SessionRouteCoordinator();
            var route = new RemoteDeviceInfo
            {
                clientId = "route-a",
                deviceId = "device-a",
                connectedAtUtc = DateTime.UtcNow,
                screenWidth = 0,
                screenHeight = 0,
            };

            var shouldWait = coordinator.ShouldWaitForFreshHelloBeforeFirstAutoResolutionStart(
                route,
                forceRestart: false,
                hasActiveWebRtcSession: false,
                resolutionMode: VideoResolutionMode.AutoMobileAspect);

            Assert.That(shouldWait, Is.True);
        }

        [Test]
        public void SessionRouteCoordinator_DoesNotWaitForFreshHello_AfterFreshHelloArrives()
        {
            var coordinator = new SessionRouteCoordinator();
            var connectedAtUtc = DateTime.UtcNow.AddMilliseconds(-200);
            var route = new RemoteDeviceInfo
            {
                clientId = "route-a",
                deviceId = "device-a",
                connectedAtUtc = connectedAtUtc,
                lastHelloAtUtc = connectedAtUtc.AddMilliseconds(100),
                screenWidth = 1080,
                screenHeight = 2280,
            };

            var shouldWait = coordinator.ShouldWaitForFreshHelloBeforeFirstAutoResolutionStart(
                route,
                forceRestart: false,
                hasActiveWebRtcSession: false,
                resolutionMode: VideoResolutionMode.AutoMobileAspect);

            Assert.That(shouldWait, Is.False);
            Assert.That(coordinator.HasFreshHelloSinceConnect(route), Is.True);
        }

        [Test]
        public void RemoteControlWindowController_RequestRepaint_IsConsumable()
        {
            var controller = new RemoteControlWindowController();

            controller.RequestRepaint();

            Assert.That(controller.ConsumePendingRepaint(), Is.True);
            Assert.That(controller.ConsumePendingRepaint(), Is.False);
        }

        [Test]
        public void RemoteControlWindowController_FlushPendingLogs_TracksProfilerTelemetry_AndTrimsLogWindow()
        {
            var controller = new RemoteControlWindowController();
            controller.RecordLogForTests("WebRTC: video_keyframe_stats:key+1,pli+2,fir+1,fps=58.0,tx=2.00Mbps");
            controller.RecordLogForTests("WebRTC: video_capture_fallback:copy_timeout");
            controller.RecordLogForTests("CompanionTelemetry: video_decode_jitter_spike:delta=30 avg=10 threshold=20 burst=2 frames_since_last_spike=5 gc_count=1 gc_time=2 mode=balanced");
            for (var i = 0; i < 305; i++)
            {
                controller.RecordLogForTests($"plain log {i}");
            }

            controller.FlushPendingLogs(shouldTrackProfiler: true);

            Assert.That(controller.Logs.Count, Is.EqualTo(300));
            Assert.That(controller.VideoKeyframeStatsEventCount, Is.EqualTo(1));
            Assert.That(controller.VideoPliDeltaTotal, Is.EqualTo(2));
            Assert.That(controller.VideoFirDeltaTotal, Is.EqualTo(1));
            Assert.That(controller.CaptureFallbackCount, Is.EqualTo(1));
            Assert.That(controller.DecodeJitterSpikeCount, Is.EqualTo(0));
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_RoutesDiagnosticsOnlyStatusesAwayFromLogEmitted()
        {
            var service = new RemoteHostService();
            var logs = new List<string>();
            var diagnostics = new List<string>();
            service.LogEmitted += logs.Add;
            service.StreamingStatusEmitted += diagnostics.Add;

            InvokePrivateMethod(service, "OnWebRtcStatusChanged", "video_keyframe_stats:key+0,pli+0,fir+0,fps=60.0,tx=1.00Mbps");

            Assert.That(diagnostics, Is.EqualTo(new[] { "video_keyframe_stats:key+0,pli+0,fir+0,fps=60.0,tx=1.00Mbps" }));
            Assert.That(logs, Is.Empty);
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_KeepsOperationalStatusesInLogEmitted()
        {
            var service = new RemoteHostService();
            var logs = new List<string>();
            var diagnostics = new List<string>();
            service.LogEmitted += logs.Add;
            service.StreamingStatusEmitted += diagnostics.Add;

            InvokePrivateMethod(service, "OnWebRtcStatusChanged", "peer_state:Connected");
            InvokePrivateMethod(service, "OnWebRtcStatusChanged", "orientation_dynamic_reconfigure_started:resolution=3120x1440;reason=orientation_flip");

            CollectionAssert.AreEqual(
                new[]
                {
                    "WebRTC: peer_state:Connected",
                    "WebRTC: orientation_dynamic_reconfigure_started:resolution=3120x1440;reason=orientation_flip",
                },
                logs);
            Assert.That(diagnostics, Is.Empty);
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_NormalizesOfferRequestedMilestone()
        {
            var service = new RemoteHostService();

            InvokePrivateMethod(service, "OnWebRtcStatusChanged", "offer_requested");

            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapOfferRequestedLogged"), Is.True);
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_NormalizesRemoteAnswerAppliedMilestone()
        {
            var service = new RemoteHostService();

            InvokePrivateMethod(service, "OnWebRtcStatusChanged", "remote_answer_applied");

            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapAnswerAppliedLogged"), Is.True);
        }

        [Test]
        public void CanonicalScenario_HostBootstrap_ReachesFirstFrameReadyInExpectedMilestoneOrder()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            var signalingServer = new SignalingServer();
            var logs = new List<string>();
            TcpClient hostSocket = null;
            TcpClient remoteSocket = null;
            Action<string> logHandler = logs.Add;
            service.LogEmitted += logHandler;

            try
            {
                CreateConnectedTcpPair(out hostSocket, out remoteSocket);
                SetPrivateField(service, "_settings", settings);
                SetPrivateField(service, "_signalingServer", signalingServer);
                SetPrivateField(service, "_webrtcSession", new WebRtcHostSession(settings));
                SetPrivateField(service, "_activeDeviceId", "device-a");
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeSessionId", "session-a");

                var clients = GetPrivateField<ConcurrentDictionary<string, SignalingServer.ClientConnection>>(signalingServer, "_clients");
                var client = new SignalingServer.ClientConnection
                {
                    clientId = "client-a",
                    deviceId = "device-a",
                    isAuthenticated = true,
                    connectedAtUtc = DateTime.UtcNow,
                    lastSeenUtc = DateTime.UtcNow,
                    tcpClient = hostSocket,
                    writer = new StreamWriter(hostSocket.GetStream())
                    {
                        AutoFlush = true,
                    },
                };
                clients[client.clientId] = client;
                SetClientConnectionState(client, "Authenticated");

                InvokePrivateMethod(service, "ResetSessionBootstrapMilestones");
                InvokePrivateMethod(service, "EmitSessionBootstrapMilestone", "session_bootstrap_started");
                InvokePrivateMethod(service, "EmitSessionBootstrapMilestone", "webrtc_session_created");
                InvokePrivateMethod(service, "OnWebRtcStatusChanged", "offer_requested");
                InvokePrivateMethod(service, "OnLocalSdpReady", "offer", "offer-sdp");
                InvokePrivateMethod(service, "OnWebRtcStatusChanged", "remote_answer_applied");
                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    client,
                    new ControlMessage
                    {
                        pingId = "probe-1",
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 100,
                        clientRenderTimestampMs = 120,
                    });

                CollectionAssert.AreEqual(
                    new[]
                    {
                        "session_bootstrap_started",
                        "webrtc_session_created",
                        "offer_requested",
                        "offer_sent",
                        "answer_applied",
                        "first_frame_decoded",
                        "first_frame_rendered",
                        "first_frame_ready",
                    },
                    ExtractSessionBootstrapMilestones(logs));
            }
            finally
            {
                service.LogEmitted -= logHandler;
                remoteSocket?.Dispose();
                hostSocket?.Dispose();
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_RoutesDynamicReconfigureTrackReplacedIntoValidationFlow()
        {
            var service = new RemoteHostService();
            SetPrivateField(service, "_signalingServer", new SignalingServer());
            SetPrivateField(service, "_activeDeviceId", "device-a");
            SetPrivateField(service, "_activeClientId", "client-a");
            SetPrivateField(service, "_activeSessionId", "session-a");

            InvokePrivateMethod(
                service,
                "OnWebRtcStatusChanged",
                "orientation_dynamic_reconfigure_track_replaced:resolution=3120x1440;reason=orientation_flip");

            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_ClearsPendingDynamicReconfigureValidation_ForReadyAndFallbackStatuses()
        {
            var service = new RemoteHostService();
            SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);

            InvokePrivateMethod(
                service,
                "OnWebRtcStatusChanged",
                "orientation_dynamic_reconfigure_ready:resolution=3120x1440;reason=orientation_flip");

            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);

            SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
            InvokePrivateMethod(
                service,
                "OnWebRtcStatusChanged",
                "orientation_dynamic_reconfigure_fallback_restart:reason=client_ready_timeout");

            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
        }

        [Test]
        public void RemoteHostService_OnWebRtcStatusChanged_QueuesDeferredStopForFailureOrClosedStatus()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();

            try
            {
                settings.stopSessionOnWebRtcFault = true;
                SetPrivateField(service, "_settings", settings);
                SetPrivateField(service, "_webrtcSession", new WebRtcHostSession(settings));

                InvokePrivateMethod(service, "OnWebRtcStatusChanged", "peer_state:Closed");

                Assert.That(GetPrivateField<bool>(service, "_pendingDeferredStopSession"), Is.True);
                Assert.That(GetPrivateField<string>(service, "_pendingDeferredStopReason"), Is.EqualTo("webrtc_status:peer_state:Closed"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_BuildPingControlMessage_IncludesLatestVideoFrameCorrelation()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();

            try
            {
                var session = new WebRtcHostSession(settings);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(session, "_latestVideoFrameTimestampMs", 1_234L);
                SetPrivateField(session, "_latestVideoFrameSequence", 56L);

                var message = (ControlMessage)InvokePrivateMethod(service, "BuildPingControlMessage", "p1", "session-a", 999L);

                Assert.That(message.type, Is.EqualTo("ping"));
                Assert.That(message.hostTimestampMs, Is.EqualTo(999L));
                Assert.That(message.hostVideoFrameTimestampMs, Is.EqualTo(1_234L));
                Assert.That(message.hostVideoFrameSequence, Is.EqualTo(56L));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_FlushPendingInput_NoOpsWhenStopped()
        {
            var service = new RemoteHostService();
            var router = GetPrivateField<RemoteInputRouter>(service, "_inputRouter");

            router.EnqueueBinary(CreateTouchBatchPayload(sequence: 1));
            service.FlushPendingInput();

            Assert.That(GetPrivateField<int>(router, "_queuedTouchCount"), Is.EqualTo(1));
            Assert.That(GetPrivateField<uint>(router, "_lastTouchSequence"), Is.EqualTo(0u));
        }

        [Test]
        public void RemoteHostService_FlushPendingInput_SecondaryTickRespectsSequenceDeduplication()
        {
            var service = new RemoteHostService();
            var router = GetPrivateField<RemoteInputRouter>(service, "_inputRouter");
            InvokePrivateMethod(service, "TransitionTo", HostRuntimeState.Standby);

            var payload = CreateTouchBatchPayload(sequence: 1);
            router.EnqueueBinary(payload);
            service.FlushPendingInput();
            router.EnqueueBinary(payload);

            service.Tick(editorTimeSeconds: 1d);

            Assert.That(GetPrivateField<int>(router, "_queuedTouchCount"), Is.EqualTo(0));
            Assert.That(GetPrivateField<uint>(router, "_lastTouchSequence"), Is.EqualTo(1u));
        }

        [Test]
        public void RemoteHostService_FlushPendingInput_IsSafeAfterSessionReset()
        {
            var service = new RemoteHostService();
            var router = GetPrivateField<RemoteInputRouter>(service, "_inputRouter");
            InvokePrivateMethod(service, "TransitionTo", HostRuntimeState.Standby);
            router.EnqueueBinary(CreateTouchBatchPayload(sequence: 2));

            InvokePrivateMethod(service, "StopSessionInternal", false);
            service.FlushPendingInput();

            Assert.That(GetPrivateField<int>(router, "_queuedTouchCount"), Is.EqualTo(0));
            Assert.That(GetPrivateField<uint>(router, "_lastTouchSequence"), Is.EqualTo(0u));
            Assert.That(service.State, Is.EqualTo(HostRuntimeState.Stopped));
        }

        [Test]
        public void RemoteControlWindowController_FlushPendingLogs_TracksProfilerTelemetry_FromStreamingDiagnostics()
        {
            var controller = new RemoteControlWindowController();
            controller.RecordStreamingStatusForTests("video_keyframe_stats:key+1,pli+0,fir+0,fps=58.0,tx=2.00Mbps");
            controller.RecordStreamingStatusForTests("video_params:fps=60,min=1000000,max=4000000");

            controller.FlushPendingLogs(shouldTrackProfiler: true);

            Assert.That(controller.VideoKeyframeStatsEventCount, Is.EqualTo(1));
            Assert.That(controller.LastConfiguredVideoFps, Is.EqualTo(0));
            Assert.That(controller.ProfilerEvents.Count, Is.EqualTo(2));
        }

        [Test]
        public void RemoteControlWindowController_CollectProfilerSample_CapturesDisplayFrameAgeMetric()
        {
            var controller = new RemoteControlWindowController();
            var service = new RemoteHostService();
            var tracker = GetPrivateField<HostSteadyStateTelemetryTracker>(service, "_steadyStateTelemetryTracker");
            SetPrivateField(controller, "_lastProfilerSampleAt", -1d);
            tracker.UpdateControlLatency(42d);
            tracker.UpdateDisplayFrameAge(84d);
            tracker.UpdateSenderThroughput(2_048d, 60d);

            controller.CollectProfilerSample(service);

            var samples = GetPrivateField<System.Collections.IList>(controller, "_profilerSamples");
            Assert.That(samples.Count, Is.EqualTo(1));
            var sample = samples[0];
            var sampleType = sample.GetType();
            Assert.That((double)sampleType.GetField("latencyMs").GetValue(sample), Is.EqualTo(42d));
            Assert.That((double)sampleType.GetField("frameAgeMs").GetValue(sample), Is.EqualTo(84d));
        }

        [Test]
        public void RemoteControlWindowController_CollectProfilerSample_AddsDecodeJitterChartPoint_FromHostSnapshot()
        {
            var controller = new RemoteControlWindowController();
            var service = new RemoteHostService();
            var tracker = GetPrivateField<HostSteadyStateTelemetryTracker>(service, "_steadyStateTelemetryTracker");
            SetPrivateField(controller, "_lastProfilerSampleAt", -1d);
            tracker.ApplyCompanionTelemetry(
                "video_decode_jitter_spike",
                "schema=v2,delta=30ms,avg=10ms,threshold=20ms,burst=2,frames_since_last_spike=5,gc_count=1,gc_time=2ms,mode=balanced");

            controller.CollectProfilerSample(service);

            var jitterSamples = GetPrivateField<System.Collections.IList>(controller, "_decodeJitterSamples");
            Assert.That(jitterSamples.Count, Is.EqualTo(1));
            Assert.That(controller.DecodeJitterSpikeCount, Is.EqualTo(1));
            Assert.That(controller.LastDecodeJitterMode, Is.EqualTo("balanced"));
            Assert.That(controller.ProfilerEvents.Count, Is.EqualTo(1));
        }

        [Test]
        public void WebRtcHostSession_EmitVideoParamsIfChanged_DedupesIdenticalValues()
        {
            var session = new WebRtcHostSession(new RemoteHostSettings());
            var emitted = new List<string>();
            session.StatusChanged += emitted.Add;

            InvokePrivateMethod(session, "EmitVideoParamsIfChanged", 60u, 1_000_000ul, 4_000_000ul);
            InvokePrivateMethod(session, "EmitVideoParamsIfChanged", 60u, 1_000_000ul, 4_000_000ul);
            InvokePrivateMethod(session, "EmitVideoParamsIfChanged", 90u, 1_000_000ul, 4_000_000ul);

            CollectionAssert.AreEqual(
                new[]
                {
                    "video_params:fps=60,min=1000000,max=4000000",
                    "video_params:fps=90,min=1000000,max=4000000",
                },
                emitted);
        }

        [Test]
        public void WebRtcHostSession_EmitVideoTrackIfChanged_DedupesIdenticalValues()
        {
            var session = new WebRtcHostSession(new RemoteHostSettings());
            var emitted = new List<string>();
            session.StatusChanged += emitted.Add;

            InvokePrivateMethod(session, "EmitVideoTrackIfChanged", new Vector2Int(1440, 3120), 120u, "Main Camera", "FinalCompositedFrameCopy");
            InvokePrivateMethod(session, "EmitVideoTrackIfChanged", new Vector2Int(1440, 3120), 120u, "Main Camera", "FinalCompositedFrameCopy");
            InvokePrivateMethod(session, "EmitVideoTrackIfChanged", new Vector2Int(3120, 1440), 120u, "Main Camera", "FinalCompositedFrameCopy");

            CollectionAssert.AreEqual(
                new[]
                {
                    "video_track:1440x3120@120 source=Main Camera capture=FinalCompositedFrameCopy",
                    "video_track:3120x1440@120 source=Main Camera capture=FinalCompositedFrameCopy",
                },
                emitted);
        }

        [Test]
        public void HostControlHandlers_InvokeBoundContextDelegates()
        {
            var invoked = new List<string>();
            var context = new HostControlContext(
                (client, message) => invoked.Add("hello"),
                (client, message) => invoked.Add("heartbeat"),
                (client, message) => invoked.Add("client_disconnect"),
                (client, message) => invoked.Add("ping"),
                (client, message) => invoked.Add("pong"),
                (client, message) => invoked.Add("answer"),
                (client, message) => invoked.Add("ice_candidate"),
                (client, message) => invoked.Add("telemetry_event"),
                (client, message) => invoked.Add("stop_session"));

            new HelloControlMessageHandler(context).Handle(null, new ControlMessage());
            new HeartbeatControlMessageHandler(context).Handle(null, new ControlMessage());
            new StopSessionControlMessageHandler(context).Handle(null, new ControlMessage());

            CollectionAssert.AreEqual(new[] { "hello", "heartbeat", "stop_session" }, invoked);
        }

        [Test]
        public void RemoteHostService_GetDiscoveredDevices_DeduplicatesByPhysicalDevice_AndPrefersUsb()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
            var nowUtc = DateTime.UtcNow;
            devices["wifi-route"] = new RemoteDeviceInfo
            {
                clientId = "wifi-route",
                deviceId = "device-a",
                displayName = "Device A Wi-Fi",
                connectionPath = "wifi",
                connected = true,
                lastSeenUtc = nowUtc,
            };
            devices["usb-route"] = new RemoteDeviceInfo
            {
                clientId = "usb-route",
                deviceId = "device-a",
                displayName = "Device A USB",
                connectionPath = "usb",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(-5),
            };
            devices["device-b-route"] = new RemoteDeviceInfo
            {
                clientId = "device-b-route",
                deviceId = "device-b",
                displayName = "Device B",
                connectionPath = "wifi",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(-2),
            };

            var discovered = service.GetDiscoveredDevices();

            Assert.That(discovered.Count, Is.EqualTo(2));
            var preferredDeviceA = FindDevice(discovered, "device-a");
            Assert.That(preferredDeviceA, Is.Not.Null);
            Assert.That(preferredDeviceA.clientId, Is.EqualTo("usb-route"));
            Assert.That(preferredDeviceA.connectionPath, Is.EqualTo("usb"));
        }

        [Test]
        public void RemoteHostService_GetDeviceConnections_ReturnsRoutesInPreferenceOrder()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
            var nowUtc = DateTime.UtcNow;
            devices["unknown-route"] = new RemoteDeviceInfo
            {
                clientId = "unknown-route",
                deviceId = "device-a",
                connectionPath = "unknown",
                connected = true,
                lastSeenUtc = nowUtc,
            };
            devices["wifi-route"] = new RemoteDeviceInfo
            {
                clientId = "wifi-route",
                deviceId = "device-a",
                connectionPath = "wifi",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(-1),
            };
            devices["usb-route"] = new RemoteDeviceInfo
            {
                clientId = "usb-route",
                deviceId = "device-a",
                connectionPath = "usb",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(-2),
            };

            var routes = service.GetDeviceConnections("device-a");

            Assert.That(routes.Count, Is.EqualTo(3));
            CollectionAssert.AreEqual(
                new[] { "usb-route", "wifi-route", "unknown-route" },
                new[] { routes[0].clientId, routes[1].clientId, routes[2].clientId });
        }

        [Test]
        public void RemoteHostService_ResolveConnectionPath_ClassifiesLoopbackAndRemoteEndpoints()
        {
            var serviceType = typeof(RemoteHostService);

            Assert.That((string)InvokePrivateStaticMethod(serviceType, "ResolveConnectionPath", "localhost:19090"), Is.EqualTo("usb"));
            Assert.That((string)InvokePrivateStaticMethod(serviceType, "ResolveConnectionPath", "127.0.0.1:19090"), Is.EqualTo("usb"));
            Assert.That((string)InvokePrivateStaticMethod(serviceType, "ResolveConnectionPath", "[::1]:19090"), Is.EqualTo("usb"));
            Assert.That((string)InvokePrivateStaticMethod(serviceType, "ResolveConnectionPath", "192.168.0.42:19090"), Is.EqualTo("wifi"));
            Assert.That((string)InvokePrivateStaticMethod(serviceType, "ResolveConnectionPath", "device.local:19090"), Is.EqualTo("unknown"));
        }

        [Test]
        public void RemoteHostService_GetAuthenticatedRouteReadiness_ReturnsReadyForHealthyAuthenticatedRoute()
        {
            var service = new RemoteHostService();
            var signalingServer = new SignalingServer();
            TcpClient hostSocket = null;
            TcpClient remoteSocket = null;

            try
            {
                CreateConnectedTcpPair(out hostSocket, out remoteSocket);
                SetPrivateField(service, "_signalingServer", signalingServer);

                var clients = GetPrivateField<ConcurrentDictionary<string, SignalingServer.ClientConnection>>(signalingServer, "_clients");
                clients["route-a"] = new SignalingServer.ClientConnection
                {
                    clientId = "route-a",
                    deviceId = "device-a",
                    screenWidth = 1080,
                    screenHeight = 2280,
                    lastSeenUtc = DateTime.UtcNow,
                    isAuthenticated = true,
                    tcpClient = hostSocket,
                    remoteAddress = "127.0.0.1:19090",
                };
                SetClientConnectionState(clients["route-a"], "Authenticated");

                var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
                devices["route-a"] = new RemoteDeviceInfo
                {
                    clientId = "route-a",
                    deviceId = "device-a",
                    screenWidth = 1080,
                    screenHeight = 2280,
                    connected = true,
                    lastSeenUtc = DateTime.UtcNow,
                };

                var readiness = service.GetAuthenticatedRouteReadiness("device-a", "route-a");

                Assert.That(readiness.State, Is.EqualTo(RemoteHostService.AuthenticatedRouteReadinessState.Ready));
                Assert.That(readiness.CanStartSession, Is.True);
                Assert.That(readiness.CanApplyGameViewResolution, Is.True);
                Assert.That(readiness.Route, Is.Not.Null);
                Assert.That(readiness.Route.clientId, Is.EqualTo("route-a"));
            }
            finally
            {
                remoteSocket?.Dispose();
                hostSocket?.Dispose();
            }
        }

        [Test]
        public void RemoteHostService_GetAuthenticatedRouteReadiness_MarksRouteUnavailableWhenSignalingDisconnects()
        {
            var service = new RemoteHostService();
            var signalingServer = new SignalingServer();
            SetPrivateField(service, "_signalingServer", signalingServer);

            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
            devices["route-a"] = new RemoteDeviceInfo
            {
                clientId = "route-a",
                deviceId = "device-a",
                screenWidth = 1080,
                screenHeight = 2280,
                connected = true,
                lastSeenUtc = DateTime.UtcNow,
            };

            var readiness = service.GetAuthenticatedRouteReadiness("device-a", "route-a");

            Assert.That(readiness.State, Is.EqualTo(RemoteHostService.AuthenticatedRouteReadinessState.SignalingDisconnected));
            Assert.That(readiness.CanStartSession, Is.False);
            Assert.That(devices["route-a"].connected, Is.False);
        }

        [Test]
        public void RemoteHostService_GetAuthenticatedRouteReadinessSnapshot_TracksSelectedRouteAndAnyAuthenticatedRouteCount()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
            devices["route-a"] = new RemoteDeviceInfo
            {
                clientId = "route-a",
                deviceId = "device-a",
                screenWidth = 1080,
                screenHeight = 2280,
                connected = true,
                lastSeenUtc = DateTime.UtcNow,
            };
            devices["route-b"] = new RemoteDeviceInfo
            {
                clientId = "route-b",
                deviceId = "device-b",
                screenWidth = 1440,
                screenHeight = 3120,
                connected = true,
                lastSeenUtc = DateTime.UtcNow,
            };

            var snapshot = service.GetAuthenticatedRouteReadinessSnapshot("device-a", "route-a");

            Assert.That(snapshot.HasAnyAuthenticatedRoute, Is.True);
            Assert.That(snapshot.AuthenticatedRouteCount, Is.EqualTo(2));
            Assert.That(snapshot.HasSelectedAuthenticatedRoute, Is.True);
            Assert.That(snapshot.SelectedRouteReadiness.NormalizedDeviceId, Is.EqualTo("device-a"));
        }

        [Test]
        public void CanonicalScenario_AuthenticatedStandbyRoute_BecomesReadyForAutoStartAndResolution()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");

            var beforeSnapshot = service.GetAuthenticatedRouteReadinessSnapshot("device-a", "route-a");
            Assert.That(beforeSnapshot.HasAnyAuthenticatedRoute, Is.False);
            Assert.That(beforeSnapshot.HasSelectedAuthenticatedRoute, Is.False);
            Assert.That(beforeSnapshot.CanStartSession, Is.False);
            Assert.That(beforeSnapshot.CanApplyGameViewResolution, Is.False);

            devices["route-a"] = new RemoteDeviceInfo
            {
                clientId = "route-a",
                deviceId = "device-a",
                screenWidth = 1440,
                screenHeight = 3120,
                connected = true,
                lastSeenUtc = DateTime.UtcNow,
            };

            var afterSnapshot = service.GetAuthenticatedRouteReadinessSnapshot("device-a", "route-a");
            Assert.That(afterSnapshot.HasAnyAuthenticatedRoute, Is.True);
            Assert.That(afterSnapshot.AuthenticatedRouteCount, Is.EqualTo(1));
            Assert.That(afterSnapshot.HasSelectedAuthenticatedRoute, Is.True);
            Assert.That(afterSnapshot.CanStartSession, Is.True);
            Assert.That(afterSnapshot.CanApplyGameViewResolution, Is.True);
        }

        [Test]
        public void RemoteHostService_PruneSupersededConnectedRoutesForDevice_PrefersKeepRouteAndActiveRoute()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
            var nowUtc = DateTime.UtcNow;
            SetPrivateField(service, "_activeClientId", "usb-active");

            devices["wifi-keep"] = new RemoteDeviceInfo
            {
                clientId = "wifi-keep",
                deviceId = "device-a",
                connectionPath = "wifi",
                connected = true,
                lastSeenUtc = nowUtc,
            };
            devices["wifi-old"] = new RemoteDeviceInfo
            {
                clientId = "wifi-old",
                deviceId = "device-a",
                connectionPath = "wifi",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(10),
            };
            devices["usb-active"] = new RemoteDeviceInfo
            {
                clientId = "usb-active",
                deviceId = "device-a",
                connectionPath = "usb",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(-5),
            };
            devices["usb-old"] = new RemoteDeviceInfo
            {
                clientId = "usb-old",
                deviceId = "device-a",
                connectionPath = "usb",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(20),
            };
            devices["other-device"] = new RemoteDeviceInfo
            {
                clientId = "other-device",
                deviceId = "device-b",
                connectionPath = "wifi",
                connected = true,
                lastSeenUtc = nowUtc,
            };

            InvokePrivateMethod(service, "PruneSupersededConnectedRoutesForDevice", "device-a", "wifi-keep");

            CollectionAssert.AreEquivalent(
                new[] { "wifi-keep", "usb-active", "other-device" },
                devices.Keys);
        }

        [Test]
        public void RemoteHostService_HandleHello_PrunesSupersededAndDisconnectedRoutes()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
            var nowUtc = DateTime.UtcNow;

            devices["wifi-old-connected"] = new RemoteDeviceInfo
            {
                clientId = "wifi-old-connected",
                deviceId = "device-a",
                connectionPath = "wifi",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(-5),
            };
            devices["wifi-old-disconnected"] = new RemoteDeviceInfo
            {
                clientId = "wifi-old-disconnected",
                deviceId = "device-a",
                connectionPath = "wifi",
                connected = false,
                lastSeenUtc = nowUtc.AddSeconds(-30),
            };
            devices["usb-route"] = new RemoteDeviceInfo
            {
                clientId = "usb-route",
                deviceId = "device-a",
                connectionPath = "usb",
                connected = true,
                lastSeenUtc = nowUtc.AddSeconds(-2),
            };

            var client = new SignalingServer.ClientConnection
            {
                clientId = "wifi-new",
                deviceId = "device-a",
                displayName = "Device A",
                remoteAddress = "192.168.0.20:19090",
                screenWidth = 1080,
                screenHeight = 1920,
            };
            var hello = new ControlMessage
            {
                deviceId = "device-a",
                displayName = "Device A",
                screenWidth = 1200,
                screenHeight = 2000,
            };

            InvokePrivateMethod(service, "HandleHello", client, hello);

            Assert.That(devices.ContainsKey("wifi-new"), Is.True);
            Assert.That(devices.ContainsKey("wifi-old-connected"), Is.False);
            Assert.That(devices.ContainsKey("wifi-old-disconnected"), Is.False);
            Assert.That(devices.ContainsKey("usb-route"), Is.True);
            Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.False);
        }

        [Test]
        public void RemoteHostService_OnClientConnected_DoesNotCreateRouteBeforeHello()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");

            InvokePrivateMethod(
                service,
                "OnClientConnected",
                new SignalingServer.ClientConnection
                {
                    clientId = "pending-route",
                    remoteAddress = "127.0.0.1:19090",
                });

            Assert.That(devices.Count, Is.EqualTo(0));
        }

        [Test]
        public void RemoteHostService_ProcessDeferredLifecycleActions_RespectsDebounceWindow()
        {
            var service = new RemoteHostService();

            InvokePrivateMethod(service, "QueueDeferredSessionRestart", "device-a", "client-a", "display_change", 0.5d);
            InvokePrivateMethod(service, "ProcessDeferredLifecycleActions");

            Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.True);
            Assert.That(GetPrivateField<string>(service, "_pendingRestartDeviceId"), Is.EqualTo("device-a"));
            Assert.That(GetPrivateField<string>(service, "_pendingRestartClientId"), Is.EqualTo("client-a"));
        }

        [Test]
        public void RemoteHostService_QueueDeferredSessionRestart_CoalescesDuplicateDisplayChangeForSameRoute()
        {
            var service = new RemoteHostService();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;

            InvokePrivateMethod(service, "QueueDeferredSessionRestart", "device-a", "client-a", "display_change", 0.5d);
            InvokePrivateMethod(service, "QueueDeferredSessionRestart", "device-a", "client-a", "display_change", 0.5d);

            Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.True);
            Assert.That(GetPrivateField<string>(service, "_pendingRestartReason"), Is.EqualTo("display_change"));
            Assert.That(logs.Exists(message => message.IndexOf("display_change_restart_started", StringComparison.Ordinal) >= 0), Is.True);
            Assert.That(logs.Exists(message => message.IndexOf("display_change_coalesced", StringComparison.Ordinal) >= 0), Is.True);
        }

        [Test]
        public void RemoteHostService_ProcessDeferredLifecycleActions_ClearsRestartWhenRuntimeNotReady()
        {
            var service = new RemoteHostService();

            InvokePrivateMethod(service, "QueueDeferredSessionRestart", "device-a", "client-a", "peer_disconnected", 0d);
            InvokePrivateMethod(service, "ProcessDeferredLifecycleActions");

            Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.False);
            Assert.That(GetPrivateField<string>(service, "_pendingRestartDeviceId"), Is.Null);
            Assert.That(GetPrivateField<string>(service, "_pendingRestartClientId"), Is.Null);
        }

        [Test]
        public void RemoteHostService_StopSessionInternal_ClearsPendingRecoveryAndBootstrapState()
        {
            var service = new RemoteHostService();
            SetPrivateField(service, "_pendingForcedSessionRestart", true);
            SetPrivateField(service, "_pendingRestartDeviceId", "device-a");
            SetPrivateField(service, "_pendingRestartClientId", "client-a");
            SetPrivateField(service, "_pendingRestartReason", "display_change");
            SetPrivateField(service, "_pendingDeferredSessionStart", true);
            SetPrivateField(service, "_pendingDeferredSessionStartDeviceId", "device-a");
            SetPrivateField(service, "_pendingDeferredSessionStartClientId", "client-a");
            SetPrivateField(service, "_pendingDeferredSessionStartDeadlineAtUtc", DateTime.UtcNow.AddSeconds(1));
            SetPrivateField(service, "_pendingDynamicVideoReconfigure", true);
            SetPrivateField(service, "_pendingDynamicReconfigureDeviceId", "device-a");
            SetPrivateField(service, "_pendingDynamicReconfigureClientId", "client-a");
            SetPrivateField(service, "_pendingDynamicReconfigureScreenWidth", 2280);
            SetPrivateField(service, "_pendingDynamicReconfigureScreenHeight", 1080);
            SetPrivateField(service, "_pendingDynamicReconfigureReason", "orientation_flip");
            SetPrivateField(service, "_sessionBootstrapStartedAtUtc", DateTime.UtcNow);
            SetPrivateField(service, "_sessionBootstrapOfferRequestedLogged", true);
            SetPrivateField(service, "_sessionBootstrapOfferSentLogged", true);
            SetPrivateField(service, "_sessionBootstrapAnswerAppliedLogged", true);
            SetPrivateField(service, "_sessionBootstrapFirstFrameDecodedLogged", true);
            SetPrivateField(service, "_sessionBootstrapFirstFrameRenderedLogged", true);
            SetPrivateField(service, "_sessionBootstrapFirstFrameReadyLogged", true);

            InvokePrivateMethod(service, "StopSessionInternal", false);

            Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.False);
            Assert.That(GetPrivateField<string>(service, "_pendingRestartDeviceId"), Is.Null);
            Assert.That(GetPrivateField<string>(service, "_pendingRestartClientId"), Is.Null);
            Assert.That(GetPrivateField<string>(service, "_pendingRestartReason"), Is.Null);
            Assert.That(GetPrivateField<bool>(service, "_pendingDeferredSessionStart"), Is.False);
            Assert.That(GetPrivateField<string>(service, "_pendingDeferredSessionStartDeviceId"), Is.Null);
            Assert.That(GetPrivateField<string>(service, "_pendingDeferredSessionStartClientId"), Is.Null);
            Assert.That(GetPrivateField<DateTime>(service, "_pendingDeferredSessionStartDeadlineAtUtc"), Is.EqualTo(DateTime.MinValue));
            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicVideoReconfigure"), Is.False);
            Assert.That(GetPrivateField<string>(service, "_pendingDynamicReconfigureDeviceId"), Is.Null);
            Assert.That(GetPrivateField<string>(service, "_pendingDynamicReconfigureClientId"), Is.Null);
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureScreenWidth"), Is.EqualTo(0));
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureScreenHeight"), Is.EqualTo(0));
            Assert.That(GetPrivateField<string>(service, "_pendingDynamicReconfigureReason"), Is.Null);
            Assert.That(GetPrivateField<DateTime>(service, "_sessionBootstrapStartedAtUtc"), Is.EqualTo(DateTime.MinValue));
            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapOfferRequestedLogged"), Is.False);
            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapOfferSentLogged"), Is.False);
            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapAnswerAppliedLogged"), Is.False);
            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapFirstFrameDecodedLogged"), Is.False);
            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapFirstFrameRenderedLogged"), Is.False);
            Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapFirstFrameReadyLogged"), Is.False);
        }

        [Test]
        public void RemoteHostService_HandlePong_IgnoresStaleSessionMilestones()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            try
            {
                var session = new WebRtcHostSession(settings, 1080, 2280);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeSessionId", "session-new");

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "ping-1",
                        sessionId = "session-old",
                        clientDecodeTimestampMs = 10,
                        clientRenderTimestampMs = 20,
                    });

                Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapFirstFrameDecodedLogged"), Is.False);
                Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapFirstFrameRenderedLogged"), Is.False);
                Assert.That(GetPrivateField<bool>(service, "_sessionBootstrapFirstFrameReadyLogged"), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_BeginPendingDynamicReconfigureValidation_SendsImmediateValidationProbe()
        {
            var service = new RemoteHostService();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;
            SetPrivateField(service, "_signalingServer", new SignalingServer());
            SetPrivateField(service, "_activeDeviceId", "device-a");
            SetPrivateField(service, "_activeClientId", "client-a");
            SetPrivateField(service, "_activeSessionId", "session-a");

            InvokePrivateMethod(
                service,
                "BeginPendingDynamicReconfigureValidation",
                "orientation_dynamic_reconfigure_track_replaced:resolution=3120x1440;reason=orientation_flip");

            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureValidationProbeSentCount"), Is.EqualTo(1));
            Assert.That(GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds").Count, Is.EqualTo(1));
            Assert.That(
                logs.Exists(message => message.IndexOf("orientation_dynamic_reconfigure_validation_probe_sent", StringComparison.Ordinal) >= 0),
                Is.True);
        }

        [Test]
        public void RemoteHostService_ProcessPendingDynamicReconfigureValidation_SendsRetryProbeBeforeTimeout()
        {
            var service = new RemoteHostService();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;
            SetPrivateField(service, "_signalingServer", new SignalingServer());
            SetPrivateField(service, "_activeDeviceId", "device-a");
            SetPrivateField(service, "_activeClientId", "client-a");
            SetPrivateField(service, "_activeSessionId", "session-a");
            SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
            SetPrivateField(service, "_pendingDynamicReconfigureValidationDeviceId", "device-a");
            SetPrivateField(service, "_pendingDynamicReconfigureValidationClientId", "client-a");
            SetPrivateField(service, "_pendingDynamicReconfigureValidationReason", "orientation_flip");
            SetPrivateField(service, "_pendingDynamicReconfigureValidationProbeSentCount", 1);
            SetPrivateField(service, "_pendingDynamicReconfigureValidationLastProbeAtUtc", DateTime.UtcNow.AddSeconds(-1));
            SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(1));

            InvokePrivateMethod(service, "ProcessPendingDynamicReconfigureValidation");

            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureValidationProbeSentCount"), Is.EqualTo(2));
            Assert.That(
                logs.Exists(message => message.IndexOf("orientation_dynamic_reconfigure_validation_probe_retry", StringComparison.Ordinal) >= 0),
                Is.True);
        }

        [Test]
        public void RemoteHostService_HandlePong_IgnoresDynamicReconfigureValidationPongWithoutMatchingProbeId()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            try
            {
                var session = new WebRtcHostSession(settings, 1080, 2280);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeSessionId", "session-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationBaselineDecodeTimestampMs", 100L);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationBaselineRenderTimestampMs", 200L);
                GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds").Add("probe-1");

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "stale-probe",
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 150,
                        clientRenderTimestampMs = 250,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_QueueDeferredDynamicVideoReconfigure_CoalescesFlappingDisplayChanges()
        {
            var service = new RemoteHostService();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;

            InvokePrivateMethod(
                service,
                "QueueDeferredDynamicVideoReconfigure",
                "device-a",
                "client-a",
                1440,
                3120,
                3120,
                1440,
                "orientation_flip");
            InvokePrivateMethod(
                service,
                "QueueDeferredDynamicVideoReconfigure",
                "device-a",
                "client-a",
                1440,
                3120,
                1440,
                3120,
                "orientation_flip");

            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicVideoReconfigure"), Is.True);
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureBaselineScreenWidth"), Is.EqualTo(1440));
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureBaselineScreenHeight"), Is.EqualTo(3120));
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureScreenWidth"), Is.EqualTo(1440));
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureScreenHeight"), Is.EqualTo(3120));
            Assert.That(logs.Exists(message => message.IndexOf("display_change_detected", StringComparison.Ordinal) >= 0), Is.True);
            Assert.That(logs.Exists(message => message.IndexOf("display_change_suppressed_flap", StringComparison.Ordinal) >= 0), Is.True);
        }

        [Test]
        public void RemoteHostService_HandlePong_ConfirmsDynamicReconfigureOnlyAfterFreshRenderSignal()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeDeviceId", "device-a");
                SetPrivateField(service, "_activeSessionId", "session-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeviceId", "device-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationClientId", "client-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationBaselineDecodeTimestampMs", 100L);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationBaselineRenderTimestampMs", 200L);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(1));
                SetPrivateField(
                    service,
                    "_pendingDynamicReconfigureValidationPhase",
                    Enum.Parse(typeof(RemoteHostService).GetNestedType("PendingDynamicReconfigureValidationPhase", BindingFlags.NonPublic), "DynamicReconfigure"));
                SetPrivateField(session, "_awaitingReconfigureReadyValidation", true);
                SetPrivateField(session, "_activeCaptureResolution", new Vector2Int(3120, 1440));
                SetPrivateField(session, "_reconfigureValidationReason", "orientation_flip");
                GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds").Add("ping-a");
                GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds").Add("ping-b");

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "ping-a",
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 100,
                        clientRenderTimestampMs = 200,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "ping-b",
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 140,
                        clientRenderTimestampMs = 260,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void CanonicalScenario_OrientationDynamicReconfigureSuccess_ConfirmsWithoutRestart()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeDeviceId", "device-a");
                SetPrivateField(service, "_activeSessionId", "session-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeviceId", "device-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationClientId", "client-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationBaselineDecodeTimestampMs", 100L);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationBaselineRenderTimestampMs", 200L);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(1));
                SetPrivateField(
                    service,
                    "_pendingDynamicReconfigureValidationPhase",
                    Enum.Parse(typeof(RemoteHostService).GetNestedType("PendingDynamicReconfigureValidationPhase", BindingFlags.NonPublic), "DynamicReconfigure"));
                SetPrivateField(session, "_awaitingReconfigureReadyValidation", true);
                SetPrivateField(session, "_activeCaptureResolution", new Vector2Int(3120, 1440));
                SetPrivateField(session, "_reconfigureValidationReason", "orientation_flip");
                GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds").Add("ping-a");
                GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds").Add("ping-b");

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "ping-a",
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 100,
                        clientRenderTimestampMs = 200,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = "ping-b",
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 150,
                        clientRenderTimestampMs = 260,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
                Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_ProcessPendingDynamicReconfigureValidation_QueuesRestartAfterTimeoutWhenRollbackFails()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;

            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeviceId", "device-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationClientId", "client-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationReason", "orientation_flip");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(-1));

                InvokePrivateMethod(service, "ProcessPendingDynamicReconfigureValidation");

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
                Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.True);
                Assert.That(logs.Exists(message => message.IndexOf("orientation_dynamic_reconfigure_fallback_restart", StringComparison.Ordinal) >= 0), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void CanonicalScenario_DynamicReconfigureFailure_ReachesStableStreamReadyWithoutRestartShortcut()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            var logs = new List<string>();
            Action<string> logHandler = logs.Add;
            service.LogEmitted += logHandler;

            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_signalingServer", new SignalingServer());
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeDeviceId", "device-a");
                SetPrivateField(service, "_activeSessionId", "session-a");
                SetPrivateField(session, "_awaitingReconfigureReadyValidation", true);
                SetPrivateField(session, "_activeCaptureResolution", new Vector2Int(3120, 1440));
                SetPrivateField(session, "_reconfigureValidationReason", "orientation_flip");

                InvokePrivateMethod(
                    service,
                    "OnWebRtcStatusChanged",
                    "orientation_dynamic_reconfigure_track_replaced:resolution=3120x1440;reason=orientation_flip");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(-1));
                InvokePrivateMethod(service, "ProcessPendingDynamicReconfigureValidation");
                InvokePrivateMethod(
                    service,
                    "OnWebRtcStatusChanged",
                    "orientation_dynamic_reconfigure_fallback_stable_stream_ready:reason=client_ready_timeout");

                AssertLogSubsequence(
                    logs,
                    "orientation_dynamic_reconfigure_track_replaced",
                    "orientation_dynamic_reconfigure_validation_probe_sent",
                    "orientation_dynamic_reconfigure_fallback_stable_stream_started",
                    "orientation_dynamic_reconfigure_fallback_stable_stream_ready");
                Assert.That(
                    logs.Exists(message => message.IndexOf("orientation_dynamic_reconfigure_fallback_restart", StringComparison.Ordinal) >= 0),
                    Is.False);
            }
            finally
            {
                service.LogEmitted -= logHandler;
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void CanonicalScenario_DynamicReconfigureFailure_RestartsOnlyAfterStableStreamFallbackStarts()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            var logs = new List<string>();
            Action<string> logHandler = logs.Add;
            service.LogEmitted += logHandler;

            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_signalingServer", new SignalingServer());
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeDeviceId", "device-a");
                SetPrivateField(service, "_activeSessionId", "session-a");
                SetPrivateField(session, "_awaitingReconfigureReadyValidation", true);
                SetPrivateField(session, "_activeCaptureResolution", new Vector2Int(3120, 1440));
                SetPrivateField(session, "_reconfigureValidationReason", "orientation_flip");

                InvokePrivateMethod(
                    service,
                    "OnWebRtcStatusChanged",
                    "orientation_dynamic_reconfigure_track_replaced:resolution=3120x1440;reason=orientation_flip");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(-1));
                InvokePrivateMethod(service, "ProcessPendingDynamicReconfigureValidation");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(-1));
                InvokePrivateMethod(service, "ProcessPendingDynamicReconfigureValidation");

                AssertLogSubsequence(
                    logs,
                    "orientation_dynamic_reconfigure_track_replaced",
                    "orientation_dynamic_reconfigure_validation_probe_sent",
                    "orientation_dynamic_reconfigure_fallback_stable_stream_started",
                    "orientation_dynamic_reconfigure_fallback_restart");
            }
            finally
            {
                service.LogEmitted -= logHandler;
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void CanonicalScenario_DynamicReconfigureFailure_RecoversViaRollbackWhenSenderRecovers()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_signalingServer", new SignalingServer());
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeDeviceId", "device-a");
                SetPrivateField(service, "_activeSessionId", "session-a");

                InvokePrivateMethod(
                    service,
                    "BeginPendingStableStreamRollbackValidation",
                    "device-a",
                    "client-a",
                    "client_ready_timeout");
                SetPrivateField(session, "_awaitingRollbackReadyValidation", true);
                SetPrivateField(session, "_rollbackValidationReason", "client_ready_timeout");

                var probeIds = GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds");
                string probeId = null;
                foreach (var current in probeIds)
                {
                    probeId = current;
                    break;
                }

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = probeId,
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 140,
                        clientRenderTimestampMs = 260,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);

                probeIds = GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds");
                probeId = null;
                foreach (var current in probeIds)
                {
                    probeId = current;
                    break;
                }

                SetAutoPropertyBackingField(session, "OutboundVideoBytesSentTotal", 1024ul);
                SetAutoPropertyBackingField(session, "OutboundVideoFramesPerSecond", 60d);
                SetAutoPropertyBackingField(session, "OutboundVideoBitrateKbps", 512d);

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = probeId,
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 180,
                        clientRenderTimestampMs = 320,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
                Assert.That(GetPrivateField<bool>(session, "_awaitingRollbackReadyValidation"), Is.False);
                Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_BeginPendingStableStreamRollbackValidation_SendsImmediateValidationProbe()
        {
            var service = new RemoteHostService();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;
            SetPrivateField(service, "_signalingServer", new SignalingServer());
            SetPrivateField(service, "_activeDeviceId", "device-a");
            SetPrivateField(service, "_activeClientId", "client-a");
            SetPrivateField(service, "_activeSessionId", "session-a");

            InvokePrivateMethod(
                service,
                "BeginPendingStableStreamRollbackValidation",
                "device-a",
                "client-a",
                "client_ready_timeout");

            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);
            Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureValidationProbeSentCount"), Is.EqualTo(1));
            Assert.That(GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds").Count, Is.EqualTo(1));
            Assert.That(GetPrivateField<object>(service, "_pendingDynamicReconfigureValidationPhase")?.ToString(), Is.EqualTo("StableStreamRollback"));
            Assert.That(
                logs.Exists(message =>
                    message.IndexOf("orientation_dynamic_reconfigure_validation_probe_sent", StringComparison.Ordinal) >= 0 &&
                    message.IndexOf("phase=stable_stream_rollback", StringComparison.Ordinal) >= 0),
                Is.True);
        }

        [Test]
        public void RemoteHostService_HandlePong_RequiresSenderRecoveryEvidenceBeforeConfirmingStableStreamRollback()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;
            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_signalingServer", new SignalingServer());
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_activeClientId", "client-a");
                SetPrivateField(service, "_activeDeviceId", "device-a");
                SetPrivateField(service, "_activeSessionId", "session-a");

                InvokePrivateMethod(
                    service,
                    "BeginPendingStableStreamRollbackValidation",
                    "device-a",
                    "client-a",
                    "client_ready_timeout");
                SetPrivateField(session, "_awaitingRollbackReadyValidation", true);
                SetPrivateField(session, "_rollbackValidationReason", "client_ready_timeout");

                var probeIds = GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds");
                string probeId = null;
                foreach (var current in probeIds)
                {
                    probeId = current;
                    break;
                }

                Assert.That(probeId, Is.Not.Null);

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = probeId,
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 140,
                        clientRenderTimestampMs = 260,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.True);
                Assert.That(GetPrivateField<int>(service, "_pendingDynamicReconfigureValidationFreshEvidenceCount"), Is.EqualTo(1));
                Assert.That(GetPrivateField<bool>(session, "_awaitingRollbackReadyValidation"), Is.True);
                Assert.That(
                    logs.Exists(message => message.IndexOf("orientation_dynamic_reconfigure_fallback_stable_stream_confirm_pending", StringComparison.Ordinal) >= 0),
                    Is.True);

                probeIds = GetPrivateField<HashSet<string>>(service, "_pendingDynamicReconfigureValidationProbeIds");
                probeId = null;
                foreach (var current in probeIds)
                {
                    probeId = current;
                    break;
                }

                Assert.That(probeId, Is.Not.Null);
                SetAutoPropertyBackingField(session, "OutboundVideoBytesSentTotal", 1024ul);
                SetAutoPropertyBackingField(session, "OutboundVideoFramesPerSecond", 60d);
                SetAutoPropertyBackingField(session, "OutboundVideoBitrateKbps", 512d);

                InvokePrivateMethod(
                    service,
                    "HandlePong",
                    new SignalingServer.ClientConnection
                    {
                        clientId = "client-a",
                        deviceId = "device-a",
                    },
                    new ControlMessage
                    {
                        pingId = probeId,
                        sessionId = "session-a",
                        clientDecodeTimestampMs = 180,
                        clientRenderTimestampMs = 320,
                    });

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
                Assert.That(GetPrivateField<bool>(session, "_awaitingRollbackReadyValidation"), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void CanonicalScenario_StopThenReadyForRestart_ResetsRecoveryStateAndRestoresReadiness()
        {
            var service = new RemoteHostService();
            var devices = GetPrivateField<Dictionary<string, RemoteDeviceInfo>>(service, "_devices");
            SetPrivateField(service, "_pendingForcedSessionRestart", true);
            SetPrivateField(service, "_pendingRestartDeviceId", "device-a");
            SetPrivateField(service, "_pendingRestartClientId", "route-a");
            SetPrivateField(service, "_pendingRestartReason", "display_change");
            SetPrivateField(service, "_pendingDeferredSessionStart", true);
            SetPrivateField(service, "_pendingDeferredSessionStartDeviceId", "device-a");
            SetPrivateField(service, "_pendingDeferredSessionStartClientId", "route-a");
            SetPrivateField(service, "_pendingDeferredSessionStartDeadlineAtUtc", DateTime.UtcNow.AddSeconds(1));
            SetPrivateField(service, "_pendingDynamicVideoReconfigure", true);
            SetPrivateField(service, "_pendingDynamicReconfigureDeviceId", "device-a");
            SetPrivateField(service, "_pendingDynamicReconfigureClientId", "route-a");
            SetPrivateField(service, "_pendingDynamicReconfigureScreenWidth", 3120);
            SetPrivateField(service, "_pendingDynamicReconfigureScreenHeight", 1440);
            SetPrivateField(service, "_pendingDynamicReconfigureReason", "orientation_flip");
            SetPrivateField(service, "_sessionBootstrapStartedAtUtc", DateTime.UtcNow);
            SetPrivateField(service, "_sessionBootstrapOfferRequestedLogged", true);
            SetPrivateField(service, "_sessionBootstrapOfferSentLogged", true);
            SetPrivateField(service, "_sessionBootstrapAnswerAppliedLogged", true);
            SetPrivateField(service, "_sessionBootstrapFirstFrameDecodedLogged", true);
            SetPrivateField(service, "_sessionBootstrapFirstFrameRenderedLogged", true);
            SetPrivateField(service, "_sessionBootstrapFirstFrameReadyLogged", true);

            InvokePrivateMethod(service, "StopSessionInternal", false);

            Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.False);
            Assert.That(GetPrivateField<bool>(service, "_pendingDeferredSessionStart"), Is.False);
            Assert.That(GetPrivateField<bool>(service, "_pendingDynamicVideoReconfigure"), Is.False);
            Assert.That(GetPrivateField<DateTime>(service, "_sessionBootstrapStartedAtUtc"), Is.EqualTo(DateTime.MinValue));

            devices["route-a"] = new RemoteDeviceInfo
            {
                clientId = "route-a",
                deviceId = "device-a",
                screenWidth = 1440,
                screenHeight = 3120,
                connected = true,
                lastSeenUtc = DateTime.UtcNow,
            };

            var snapshot = service.GetAuthenticatedRouteReadinessSnapshot("device-a", "route-a");
            Assert.That(snapshot.CanStartSession, Is.True);
            Assert.That(snapshot.CanApplyGameViewResolution, Is.True);
        }

        [Test]
        public void RemoteHostService_ProcessPendingDynamicReconfigureValidation_QueuesRestartAfterRollbackValidationTimeout()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;

            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeviceId", "device-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationClientId", "client-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationReason", "orientation_flip");
                SetPrivateField(
                    service,
                    "_pendingDynamicReconfigureValidationPhase",
                    Enum.Parse(typeof(RemoteHostService).GetNestedType("PendingDynamicReconfigureValidationPhase", BindingFlags.NonPublic), "StableStreamRollback"));
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(-1));
                SetPrivateField(session, "_awaitingRollbackReadyValidation", true);
                SetPrivateField(session, "_rollbackValidationReason", "client_ready_timeout");

                InvokePrivateMethod(service, "ProcessPendingDynamicReconfigureValidation");

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
                Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.True);
                Assert.That(logs.Exists(message => message.IndexOf("orientation_dynamic_reconfigure_fallback_restart", StringComparison.Ordinal) >= 0 && message.IndexOf("rollback_media_stall", StringComparison.Ordinal) >= 0), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_ProcessPendingDynamicReconfigureValidation_QueuesRestartWhenRollbackGetsClientPongWithoutSenderRecovery()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();
            var logs = new List<string>();
            service.LogEmitted += logs.Add;

            try
            {
                var session = new WebRtcHostSession(settings, 1440, 3120);
                SetPrivateField(service, "_webrtcSession", session);
                SetPrivateField(service, "_pendingDynamicReconfigureValidation", true);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeviceId", "device-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationClientId", "client-a");
                SetPrivateField(service, "_pendingDynamicReconfigureValidationReason", "orientation_flip");
                SetPrivateField(
                    service,
                    "_pendingDynamicReconfigureValidationPhase",
                    Enum.Parse(typeof(RemoteHostService).GetNestedType("PendingDynamicReconfigureValidationPhase", BindingFlags.NonPublic), "StableStreamRollback"));
                SetPrivateField(service, "_pendingDynamicReconfigureValidationFreshEvidenceCount", 1);
                SetPrivateField(service, "_pendingDynamicReconfigureValidationDeadlineAtUtc", DateTime.UtcNow.AddSeconds(-1));
                SetPrivateField(session, "_awaitingRollbackReadyValidation", true);
                SetPrivateField(session, "_rollbackValidationReason", "client_ready_timeout");

                InvokePrivateMethod(service, "ProcessPendingDynamicReconfigureValidation");

                Assert.That(GetPrivateField<bool>(service, "_pendingDynamicReconfigureValidation"), Is.False);
                Assert.That(GetPrivateField<bool>(service, "_pendingForcedSessionRestart"), Is.True);
                Assert.That(logs.Exists(message => message.IndexOf("orientation_dynamic_reconfigure_fallback_restart", StringComparison.Ordinal) >= 0 && message.IndexOf("rollback_no_sender_recovery", StringComparison.Ordinal) >= 0), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_BuildHostStateControlMessage_PreservesRuntimeHints()
        {
            var service = new RemoteHostService();
            var settings = ScriptableObject.CreateInstance<RemoteHostSettings>();

            try
            {
                settings.enableManualIpFallback = true;
                settings.enableSensors = true;
                settings.companionDecodeOnlyMode = true;
                settings.targetFrameRate = 90;
                settings.qualityMode = VideoQualityMode.Auto;
                settings.autoQualityProfile = VideoAutoProfile.Balanced;
                settings.balancedVideoBufferFrames = 3;

                SetPrivateField(service, "_settings", settings);
                InvokePrivateMethod(service, "TransitionTo", HostRuntimeState.Streaming);

                var message = (ControlMessage)InvokePrivateMethod(service, "BuildHostStateControlMessage");

                Assert.That(message.hostState, Is.EqualTo("streaming"));
                Assert.That(message.enableManualIpFallback, Is.True);
                Assert.That(message.enableSensors, Is.EqualTo(1));
                Assert.That(message.decodeOnlyVideo, Is.EqualTo(1));
                Assert.That(message.targetFrameRate, Is.EqualTo(90));
                Assert.That(message.videoBufferFrames, Is.EqualTo(3));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void RemoteHostService_HandlePotentialActiveControllerReconnect_RebindsSameDeviceWithinGrace()
        {
            var service = new RemoteHostService();
            SetPrivateField(service, "_activeClientId", "old-route");
            SetPrivateField(service, "_activeDeviceId", "device-a");
            SetPrivateField(service, "_pendingActiveControllerDisconnectClientId", "old-route");
            SetPrivateField(service, "_pendingActiveControllerDisconnectDeviceId", "device-a");
            SetPrivateField(service, "_pendingActiveControllerDisconnectAtUtc", DateTime.UtcNow);

            var result = (bool)InvokePrivateMethod(
                service,
                "HandlePotentialActiveControllerReconnect",
                new SignalingServer.ClientConnection
                {
                    clientId = "new-route",
                    deviceId = "device-a",
                });

            Assert.That(result, Is.True);
            Assert.That(GetPrivateField<string>(service, "_activeClientId"), Is.EqualTo("new-route"));
            Assert.That(GetPrivateField<string>(service, "_pendingActiveControllerDisconnectClientId"), Is.Null);
            Assert.That(GetPrivateField<string>(service, "_pendingActiveControllerDisconnectDeviceId"), Is.Null);
        }

        [Test]
        public void HostAndAndroidLivenessBudgets_KeepHostGraceLongerThanStreamingReconnectWatchdog()
        {
            var hostServiceType = typeof(RemoteHostService);
            var hostGraceSeconds = GetPrivateStaticField<double>(hostServiceType, "ActiveControllerDisconnectGraceSeconds");
            var hostStandbyHeartbeatTimeoutSeconds = GetPrivateStaticField<double>(hostServiceType, "StandbyHeartbeatTimeoutSeconds");
            var hostStreamingHeartbeatTimeoutSeconds = GetPrivateStaticField<double>(hostServiceType, "StreamingHeartbeatTimeoutSeconds");

            var configPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "Packages",
                "com.clerin.unity.remotecontrol",
                "CompanionApps~",
                "Android",
                "UnityRemoteCompanion",
                "app",
                "src",
                "main",
                "java",
                "com",
                "clerin",
                "unity",
                "remote",
                "companion",
                "CompanionAppConfig.kt");
            Assert.That(File.Exists(configPath), Is.True, $"Missing config file: {configPath}");
            var configText = File.ReadAllText(configPath);

            var streamingReconnectHandshakeTimeoutMs = ReadKotlinLongConstant(configText, "streamingReconnectHandshakeTimeoutMs");
            var standbyHandshakeTimeoutMs = ReadKotlinLongConstant(configText, "standbyHandshakeTimeoutMs");
            var standbyControlRouteStaleTimeoutMs = ReadKotlinLongConstant(configText, "controlRouteStaleTimeoutMs");
            var streamingControlRouteStaleTimeoutMs = ReadKotlinLongConstant(configText, "streamingControlRouteStaleTimeoutMs");

            Assert.That(hostGraceSeconds * 1000d, Is.GreaterThan(streamingReconnectHandshakeTimeoutMs));
            Assert.That(hostStandbyHeartbeatTimeoutSeconds * 1000d, Is.GreaterThanOrEqualTo(standbyHandshakeTimeoutMs));
            Assert.That(standbyControlRouteStaleTimeoutMs, Is.GreaterThan(hostStandbyHeartbeatTimeoutSeconds * 1000d));
            Assert.That(streamingControlRouteStaleTimeoutMs, Is.GreaterThan(hostStreamingHeartbeatTimeoutSeconds * 1000d));
        }

        private static RemoteDeviceInfo FindDevice(IReadOnlyList<RemoteDeviceInfo> devices, string deviceId)
        {
            for (var i = 0; i < devices.Count; i++)
            {
                if (string.Equals(devices[i].deviceId, deviceId, StringComparison.Ordinal))
                {
                    return devices[i];
                }
            }

            return null;
        }

        private static void CreateConnectedTcpPair(out TcpClient hostSocket, out TcpClient remoteSocket)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var endpoint = (IPEndPoint)listener.LocalEndpoint;
                remoteSocket = new TcpClient();
                var acceptTask = listener.AcceptTcpClientAsync();
                remoteSocket.Connect(IPAddress.Loopback, endpoint.Port);
                hostSocket = acceptTask.GetAwaiter().GetResult();
            }
            finally
            {
                listener.Stop();
            }
        }

        private static void SetClientConnectionState(SignalingServer.ClientConnection client, string stateName)
        {
            var stateType = typeof(SignalingServer).GetNestedType("ConnectionState", BindingFlags.NonPublic);
            Assert.That(stateType, Is.Not.Null, "Missing SignalingServer.ConnectionState");
            var stateValue = Enum.Parse(stateType, stateName);
            var field = typeof(SignalingServer.ClientConnection).GetField("connectionState", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "Missing SignalingServer.ClientConnection.connectionState");
            field.SetValue(client, (int)stateValue);
        }

        private static T GetPrivateField<T>(object instance, string fieldName)
        {
            var field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private field: {fieldName}");
            return (T)field.GetValue(instance);
        }

        private static void SetPrivateField(object instance, string fieldName, object value)
        {
            var field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private field: {fieldName}");
            field.SetValue(instance, value);
        }

        private static void SetAutoPropertyBackingField(object instance, string propertyName, object value)
        {
            var field = instance.GetType().GetField($"<{propertyName}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing auto-property backing field: {propertyName}");
            field.SetValue(instance, value);
        }

        private static T GetPrivateStaticField<T>(Type owner, string fieldName)
        {
            var field = owner.GetField(fieldName, BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private static field: {fieldName}");
            return (T)field.GetValue(null);
        }

        private static long ReadKotlinLongConstant(string sourceText, string constantName)
        {
            var match = Regex.Match(
                sourceText ?? string.Empty,
                $@"const\s+val\s+{Regex.Escape(constantName)}\s*=\s*(\d+)L?",
                RegexOptions.CultureInvariant);
            Assert.That(match.Success, Is.True, $"Missing Kotlin constant: {constantName}");
            return long.Parse(match.Groups[1].Value);
        }

        private static byte[] CreateTouchBatchPayload(uint sequence)
        {
            return InputBinaryProtocol.EncodeTouchBatch(new RemoteTouchBatch
            {
                Sequence = sequence,
                TimestampMs = 100ul + sequence,
                Touches = new[]
                {
                    new RemoteTouchPoint
                    {
                        TouchId = 1,
                        Phase = UnityEngine.TouchPhase.Began,
                        XNorm = 0.25f,
                        YNorm = 0.5f,
                        Pressure = 0.8f,
                    },
                },
            });
        }

        private static List<string> ExtractSessionBootstrapMilestones(IReadOnlyList<string> logs)
        {
            var milestones = new List<string>();
            for (var i = 0; i < logs.Count; i++)
            {
                var message = logs[i];
                if (string.IsNullOrWhiteSpace(message) ||
                    message.IndexOf("sessionId=", StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                var separatorIndex = message.IndexOf(':');
                if (separatorIndex <= 0)
                {
                    continue;
                }

                milestones.Add(message.Substring(0, separatorIndex));
            }

            return milestones;
        }

        private static void AssertLogSubsequence(IReadOnlyList<string> logs, params string[] expectedFragments)
        {
            var nextIndex = 0;
            for (var expected = 0; expected < expectedFragments.Length; expected++)
            {
                var found = false;
                while (nextIndex < logs.Count)
                {
                    if (logs[nextIndex].IndexOf(expectedFragments[expected], StringComparison.Ordinal) >= 0)
                    {
                        found = true;
                        nextIndex++;
                        break;
                    }

                    nextIndex++;
                }

                Assert.That(found, Is.True, $"Missing ordered log fragment: {expectedFragments[expected]}");
            }
        }

        private static object InvokePrivateMethod(object instance, string methodName, params object[] args)
        {
            var methods = instance.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var method in methods)
            {
                if (!string.Equals(method.Name, methodName, StringComparison.Ordinal))
                {
                    continue;
                }

                var parameters = method.GetParameters();
                if (parameters.Length != args.Length)
                {
                    continue;
                }

                var isMatch = true;
                for (var i = 0; i < parameters.Length; i++)
                {
                    if (args[i] == null)
                    {
                        continue;
                    }

                    if (!parameters[i].ParameterType.IsInstanceOfType(args[i]) &&
                        parameters[i].ParameterType != args[i].GetType())
                    {
                        isMatch = false;
                        break;
                    }
                }

                if (!isMatch)
                {
                    continue;
                }

                return method.Invoke(instance, args);
            }

            Assert.Fail($"Missing private method: {methodName}");
            return null;
        }

        private static object InvokePrivateStaticMethod(Type type, string methodName, params object[] args)
        {
            var methods = type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic);
            foreach (var method in methods)
            {
                if (!string.Equals(method.Name, methodName, StringComparison.Ordinal))
                {
                    continue;
                }

                var parameters = method.GetParameters();
                if (parameters.Length != args.Length)
                {
                    continue;
                }

                var isMatch = true;
                for (var i = 0; i < parameters.Length; i++)
                {
                    if (args[i] == null)
                    {
                        continue;
                    }

                    if (!parameters[i].ParameterType.IsInstanceOfType(args[i]) &&
                        parameters[i].ParameterType != args[i].GetType())
                    {
                        isMatch = false;
                        break;
                    }
                }

                if (!isMatch)
                {
                    continue;
                }

                return method.Invoke(null, args);
            }

            Assert.Fail($"Missing private static method: {methodName}");
            return null;
        }
    }
}
