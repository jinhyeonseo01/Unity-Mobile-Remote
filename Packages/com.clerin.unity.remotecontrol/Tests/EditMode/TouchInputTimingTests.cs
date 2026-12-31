using NUnit.Framework;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class TouchInputTimingTests
    {
        [Test]
        public void TouchEventTimeTranslator_FirstBatchAnchorsToCurrentLocalTime()
        {
            var nowRealtime = 10d;
            var translator = new RemoteTouchEventTimeTranslator(() => nowRealtime);

            var translatedTime = translator.Translate(1_000ul);

            Assert.That(translatedTime, Is.EqualTo(10d).Within(0.000001d));
        }

        [Test]
        public void TouchEventTimeTranslator_PreservesRemoteTimestampSpacingWithinTolerance()
        {
            var nowRealtime = 10d;
            var translator = new RemoteTouchEventTimeTranslator(() => nowRealtime);
            translator.Translate(1_000ul);

            nowRealtime = 10.005d;
            var translatedTime = translator.Translate(1_010ul);

            Assert.That(translatedTime, Is.EqualTo(10.01d).Within(0.000001d));
        }

        [Test]
        public void TouchEventTimeTranslator_ReanchorsWhenRemoteTimestampRegresses()
        {
            var nowRealtime = 10d;
            var translator = new RemoteTouchEventTimeTranslator(() => nowRealtime);
            translator.Translate(1_000ul);

            nowRealtime = 10.002d;
            var translatedTime = translator.Translate(900ul);

            Assert.That(translatedTime, Is.EqualTo(10.002d).Within(0.000001d));
        }

        [Test]
        public void TouchEventTimeTranslator_ReanchorsWhenPredictedTimeRunsTooFarAhead()
        {
            var nowRealtime = 10d;
            var translator = new RemoteTouchEventTimeTranslator(() => nowRealtime);
            translator.Translate(1_000ul);

            nowRealtime = 10.001d;
            var translatedTime = translator.Translate(1_100ul);

            Assert.That(translatedTime, Is.EqualTo(10.001d).Within(0.000001d));
        }

        [Test]
        public void TouchEventTimeTranslator_ResetClearsAnchorAndLastQueuedTime()
        {
            var nowRealtime = 10d;
            var translator = new RemoteTouchEventTimeTranslator(() => nowRealtime);
            translator.Translate(1_000ul);
            translator.Reset();

            nowRealtime = 9d;
            var translatedTime = translator.Translate(500ul);

            Assert.That(translatedTime, Is.EqualTo(9d).Within(0.000001d));
        }
    }
}
