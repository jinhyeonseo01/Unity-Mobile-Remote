using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemote.Tests
{
    sealed class StreamingTests
    {
        static RemoteTouch T(byte id, RemoteTouchPhase phase) => new RemoteTouch { PointerId = id, Phase = phase };

        long m_NowUs;

        string Take(TouchQueue queue, long afterUs = 16_000)
        {
            var frame = new List<RemoteTouch>();
            m_NowUs += afterUs;
            queue.TakeFrame(frame, m_NowUs);
            return string.Join(" ", frame.Select(t => t.PointerId + t.Phase.ToString().Substring(0, 1)));
        }

        [Test]
        public void TapWithinOneFrameIsSpreadOverTwo()
        {
            var queue = new TouchQueue();
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            queue.Enqueue(T(0, RemoteTouchPhase.Moved));
            queue.Enqueue(T(0, RemoteTouchPhase.Ended));
            Assert.AreEqual("0B 0M", Take(queue));
            Assert.AreEqual("0E", Take(queue));
            Assert.AreEqual("", Take(queue));
        }

        [Test]
        public void FastDoubleTapKeepsBothTaps()
        {
            var queue = new TouchQueue();
            for (var i = 0; i < 2; i++)
            {
                queue.Enqueue(T(0, RemoteTouchPhase.Began));
                queue.Enqueue(T(0, RemoteTouchPhase.Ended));
            }
            CollectionAssert.AreEqual(new[] { "0B", "0E", "0B", "0E" }, new[] { Take(queue), Take(queue), Take(queue), Take(queue) });
        }

        [Test]
        public void EndOfAnOlderTouchIsNotDelayed()
        {
            var queue = new TouchQueue();
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            Take(queue);
            queue.Enqueue(T(0, RemoteTouchPhase.Moved));
            queue.Enqueue(T(1, RemoteTouchPhase.Began));
            queue.Enqueue(T(0, RemoteTouchPhase.Ended));
            Assert.AreEqual("0M 1B 0E", Take(queue));
        }

        [Test]
        public void TapsDuringAPauseAreNotReplayed()
        {
            var queue = new TouchQueue();
            Take(queue);
            for (var i = 0; i < 5; i++)
            {
                queue.Enqueue(T(0, RemoteTouchPhase.Began));
                queue.Enqueue(T(0, RemoteTouchPhase.Ended));
            }
            Assert.AreEqual("", Take(queue, 5_000_000));
            Assert.AreEqual("", Take(queue));
        }

        [Test]
        public void FingerLiftedDuringAPauseIsLetGo()
        {
            var queue = new TouchQueue();
            Take(queue);
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            Assert.AreEqual("0B", Take(queue));
            queue.Enqueue(T(0, RemoteTouchPhase.Moved));
            queue.Enqueue(T(0, RemoteTouchPhase.Ended));
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            queue.Enqueue(T(0, RemoteTouchPhase.Moved));
            Assert.AreEqual("0E", Take(queue, 5_000_000));
            Assert.AreEqual("0B", Take(queue));
        }

        [Test]
        public void FingersHeldThroughAPauseStayDown()
        {
            var queue = new TouchQueue();
            Take(queue);
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            Take(queue);
            for (var i = 0; i < 100; i++)
                queue.Enqueue(T(0, RemoteTouchPhase.Moved));
            queue.Enqueue(T(1, RemoteTouchPhase.Began));
            queue.Enqueue(T(1, RemoteTouchPhase.Moved));
            Assert.AreEqual("0M 1B", Take(queue, 5_000_000));
        }

        [Test]
        public void LostConnectionLetsGoOfEveryFinger()
        {
            var queue = new TouchQueue();
            Take(queue);
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            queue.Enqueue(T(1, RemoteTouchPhase.Began));
            Take(queue);
            queue.Enqueue(T(1, RemoteTouchPhase.Ended));
            Take(queue);
            queue.Enqueue(T(2, RemoteTouchPhase.Began)); // the game never saw this one
            queue.CancelAll();
            Assert.IsFalse(queue.IsIdle);
            Assert.AreEqual("0C", Take(queue));
            Assert.IsTrue(queue.IsIdle);
        }

        [Test]
        public void ReconnectDuringAStandstillLetsGoAndAcceptsNewTouches()
        {
            var queue = new TouchQueue();
            Take(queue);
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            Take(queue);
            queue.CancelAll();
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            Assert.AreEqual("0C", Take(queue, 4_000_000));
            Assert.AreEqual("0B", Take(queue));
        }

        [Test]
        public void ShortHitchKeepsTaps()
        {
            var queue = new TouchQueue();
            Take(queue);
            queue.Enqueue(T(0, RemoteTouchPhase.Began));
            queue.Enqueue(T(0, RemoteTouchPhase.Ended));
            Assert.AreEqual("0B", Take(queue, 500_000));
            Assert.AreEqual("0E", Take(queue));
        }

        [Test]
        public void AtMostTwoFramesAreInFlight()
        {
            var flow = new FlowControl(20_000_000, 60, false);
            flow.Captured(1, 0);
            Assert.IsTrue(flow.CanCapture(1000));
            flow.Captured(2, 1000);
            Assert.IsFalse(flow.CanCapture(2000));
            flow.Confirmed(1, 1000);
            Assert.IsTrue(flow.CanCapture(3000));
        }

        [TestCase(30, 2)]
        [TestCase(60, 4)]
        [TestCase(120, 8)]
        public void WirelessRidesOutAShortStandstill(int fps, int frames)
        {
            var flow = new FlowControl(20_000_000, fps, true);
            for (var i = 0; i < frames; i++)
            {
                Assert.IsTrue(flow.CanCapture(0));
                flow.Captured((ulong)i, 0);
            }
            Assert.IsFalse(flow.CanCapture(0));
            for (var i = 0; i < frames; i++)
                Assert.IsFalse(flow.Confirmed((ulong)i, 15_000), "Ordinary Wi-Fi delay must not cost quality");
        }

        [Test]
        public void LostFrameDoesNotStopTheStream()
        {
            var flow = new FlowControl(20_000_000, 60, false);
            flow.Captured(1, 0);
            flow.Captured(2, 0);
            Assert.IsFalse(flow.CanCapture(500_000));
            Assert.IsTrue(flow.CanCapture(1_100_000));
        }

        [Test]
        public void BitrateFallsQuicklyAndRecoversSlowly()
        {
            var flow = new FlowControl(20_000_000, 60, false);
            var changes = 0;
            for (ulong i = 0; i < 3; i++)
                changes += flow.Confirmed(i, 20_000) ? 1 : 0;
            Assert.AreEqual(1, changes);
            Assert.AreEqual(14_000_000, flow.Bitrate);
            for (ulong i = 0; i < 47; i++)
                Assert.IsFalse(flow.Confirmed(i, 1_000));
            Assert.IsTrue(flow.Confirmed(99, 1_000));
            Assert.Greater(flow.Bitrate, 14_000_000);
            for (ulong i = 0; i < 100; i++)
                flow.Confirmed(i, 50_000);
            Assert.AreEqual(3_000_000, flow.Bitrate);
        }

        [Test]
        public void ClockUsesTheFastestRoundTrip()
        {
            var clock = new ClockSync();
            clock.Add(1000, 501_500, 2000);   // offset 500000, 1 ms round trip
            clock.Add(5000, 530_000, 45_000); // slow and lopsided
            Assert.AreEqual(1500, clock.PhoneToLocal(501_500));
        }

        [TestCase(1440, 3120, 1080, 2340)]
        [TestCase(3120, 1440, 2340, 1080)]
        [TestCase(1920, 1080, 1920, 1080)]
        [TestCase(641, 359, 640, 360)]
        public void EncodedSizeKeepsTheAspectAndIsEven(int width, int height, int expectedWidth, int expectedHeight) =>
            Assert.AreEqual(new Vector2Int(expectedWidth, expectedHeight), new VideoSettings(1080, 60, 0).EncodeSize(width, height));

        [Test]
        public void VideoSettingsFollowThePhone()
        {
            var smooth = VideoSettings.For(VideoPreset.Smooth, default);
            Assert.AreEqual(120, smooth.LimitTo(120.00002f).Fps);
            Assert.AreEqual(60, smooth.LimitTo(59.94f).Fps);
            Assert.AreEqual(new Vector2Int(1440, 3120), VideoSettings.For(VideoPreset.Sharp, default).EncodeSize(1440, 3120));
            Assert.AreEqual(VideoSettings.For(VideoPreset.Sharp, default), VideoSettings.For(VideoPreset.Ultra, default).LimitTo(60));
            var size = new Vector2Int(1080, 2340);
            Assert.AreEqual(24_000_000, VideoSettings.For(VideoPreset.Balanced, default).MaxBitrate(size), 1000);
            Assert.Less(smooth.MaxBitrate(size), 48_000_000);
            Assert.AreEqual(50_000_000, new VideoSettings(1080, 60, 50).MaxBitrate(size));
            Assert.AreEqual(4_000_000, new VideoSettings(1080, 60, 1).MaxBitrate(size), "too low for the flow control");
        }

        [Test]
        public void LatencyIsSplitIntoStages()
        {
            var stats = new LatencyStats();
            for (var i = 0; i < 61; i++)
            {
                long t = i * 16_667;
                var id = (ulong)i + 1;
                stats.Captured(id, t);
                Assert.AreEqual(t, stats.Encoded(id, t + 3000));
                Assert.AreEqual(2000, stats.Received(id, t + 5000));
                stats.Shown(id, t + 11_000, t + 20_000);
            }
            var report = stats.Report();
            Assert.AreEqual(3, report.Encode, 0.01);
            Assert.AreEqual(2, report.Transport, 0.01);
            Assert.AreEqual(6, report.Decode, 0.01);
            Assert.AreEqual(9, report.Display, 0.01);
            Assert.AreEqual(20, report.Total, 0.01);
            Assert.AreEqual(60, report.Fps, 0.1);
        }

        [Test]
        public void FramesOfAnEarlierVideoDoNotCount()
        {
            var stats = new LatencyStats();
            stats.Captured(1, 1000);
            stats.Encoded(1, 2000);
            stats.Clear();
            Assert.IsNull(stats.Received(1, 3000));
            stats.Shown(1, 4000, 5000);
            Assert.AreEqual(0, stats.Report().Frames);
        }
    }
}
