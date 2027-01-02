using System;
using NUnit.Framework;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>Every way in which a game can start and end, as the editor shows it.</summary>
    sealed class PlayWatchTests
    {
        string m_Log;
        PlayWatch m_Watch;

        [SetUp]
        public void SetUp()
        {
            m_Log = "";
            m_Watch = new PlayWatch(() => m_Log += "begin ", () => m_Log += "end ", () => m_Log += "restore ");
        }

        void Edit() => m_Watch.Update(false, false);
        void Starting() => m_Watch.Update(false, true);
        void Play() => m_Watch.Update(true, true);
        void Ending() => m_Watch.Update(true, false);

        void Happened(string expected)
        {
            Assert.AreEqual(expected, m_Log.Trim());
            m_Log = "";
        }

        [Test]
        public void StoppingPlayEndsTheGameBeforeTheEditorIsPutBack()
        {
            Edit();
            Happened("restore");
            Starting();
            Play();
            Play();
            Happened("begin");
            Ending();
            Happened("end");
            Ending();
            Edit();
            Edit();
            Happened("restore");
        }

        [Test]
        public void OpeningASceneEndsTheGameAlthoughUnityDoesNotAnnounceIt()
        {
            Play();
            Happened("begin");
            Edit();
            Happened("end restore");
            Edit();
            Happened("");
        }

        [Test]
        public void NextGameBeginsAfterAnyEnd()
        {
            Play();
            Edit();
            Play();
            Happened("begin end restore begin");
            // Stopped and started again before the editor got to Edit Mode.
            Ending();
            Play();
            Happened("end begin");
        }

        [Test]
        public void ReloadingScriptsEndsTheGameOnceAndBeginsItAgain()
        {
            Play();
            m_Watch.End();
            m_Watch.End();
            Happened("begin end");
            SetUp();
            Play();
            Happened("begin");
        }

        [Test]
        public void FailureIsNotRepeated()
        {
            var calls = 0;
            void Fail()
            {
                calls++;
                throw new InvalidOperationException();
            }
            var watch = new PlayWatch(Fail, Fail, Fail);
            Assert.Throws<InvalidOperationException>(() => watch.Update(true, true));
            watch.Update(true, true);
            Assert.Throws<InvalidOperationException>(() => watch.Update(false, false));
            Assert.Throws<InvalidOperationException>(() => watch.Update(false, false));
            watch.Update(false, false);
            Assert.AreEqual(3, calls);
        }
    }
}
