using NUnit.Framework;
using static Clerin.UnityRemote.Tests.Waiting;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>The test of the connection, on a stand-in for the adb server.</summary>
    sealed class LinkTestTests
    {
        FakeAdb m_Adb;

        [SetUp]
        public void SetUp()
        {
            m_Adb = new FakeAdb();
            m_Adb.Plug("A", "A");
        }

        [TearDown]
        public void TearDown() => m_Adb.Dispose();

        LinkTest Test(float seconds) =>
            new LinkTest(new AdbClient(m_Adb.Port), new PhoneRoute(new AdbDevice("A", "Phone A", AdbDeviceState.Ready, "1")), 10_000_000, 60, seconds);

        [Test]
        public void TestMeasuresTheConnection()
        {
            using var test = Test(0.5f);
            Eventually(() => !test.IsRunning, "Expected the test to end", 20);
            Assert.IsNull(test.Error);
            Assert.Greater(test.Report.Megabits, 10);
            Assert.Greater(test.Report.LongestMs, 0);
            Assert.GreaterOrEqual(test.Report.LongestMs, test.Report.TypicalMs);
        }

        [Test]
        public void TestEndsWhenThePhoneLeavesOrItIsStopped()
        {
            using var broken = Test(60);
            using var stopped = Test(60);
            Eventually(() => broken.Progress.StartsWith("Watching") && stopped.Progress.StartsWith("Watching"), "Expected both to get to the second part", 20);
            stopped.Dispose();
            Eventually(() => !stopped.IsRunning, "Expected it to stop at once", 2);
            Assert.IsNull(stopped.Error);
            m_Adb.Dispose();
            Eventually(() => !broken.IsRunning, "Expected it to notice", 7);
            Assert.IsNotNull(broken.Error);
            Assert.IsNull(broken.Report);
        }

        [Test]
        public void TestSaysWhatToDo()
        {
            var report = new LinkReport { Megabits = 230, VideoMegabits = 40 };
            Assert.IsTrue(report.IsGood);
            report.Stalls = 2;
            Assert.IsFalse(report.IsGood);
            StringAssert.Contains("stood still", report.Verdict);
            report.Megabits = 50;
            StringAssert.Contains("Too slow", report.Verdict);
        }
    }
}
