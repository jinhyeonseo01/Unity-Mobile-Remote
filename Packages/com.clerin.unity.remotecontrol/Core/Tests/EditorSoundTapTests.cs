using Clerin.UnityRemote.PlayMode;
using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemote.Tests
{
    sealed class EditorSoundTapTests
    {
        GameObject m_Camera;

        [SetUp]
        public void MakeListener() => m_Camera = new GameObject("Camera", typeof(AudioListener)) { hideFlags = HideFlags.HideAndDontSave };

        [TearDown]
        public void Clean()
        {
            EditorSoundTap.Remove();
            Object.DestroyImmediate(m_Camera);
        }

        EditorSoundTap[] Taps => m_Camera.GetComponents<EditorSoundTap>();
        void Attach() => EditorSoundTap.Attach(m_Camera.GetComponent<AudioListener>());

        [Test]
        public void EffectAddedLaterIsHeardToo()
        {
            Attach();
            m_Camera.AddComponent<AudioLowPassFilter>();
            Attach();
            Assert.That(Taps, Has.Length.EqualTo(1));
            Assert.That(Taps[0].GetComponentIndex(), Is.GreaterThan(m_Camera.GetComponent<AudioLowPassFilter>().GetComponentIndex()));
        }

        [Test]
        public void StaysWhileNothingChanges()
        {
            Attach();
            var tap = Taps[0];
            Attach();
            Assert.That(Taps, Is.EqualTo(new[] { tap }));
        }

        [Test]
        public void IsNeverSavedAndLeavesNothingBehind()
        {
            Attach();
            Assert.That(Taps[0].hideFlags & HideFlags.DontSave, Is.EqualTo(HideFlags.DontSave));
            EditorSoundTap.Remove();
            Assert.That(Taps, Is.Empty);
        }
    }
}
