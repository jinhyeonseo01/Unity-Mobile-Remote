using System;
using System.Threading;
using Clerin.UnityRemote.PlayMode;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>
    /// Sends the game's sound to one connection, uncompressed: over USB, compressing would cost more delay than it
    /// saves. Sound arrives on Unity's audio thread, which must never wait, and leaves on a thread of its own.
    /// </summary>
    sealed class SoundStream : IDisposable
    {
        /// <summary>About a third of a second with Unity's usual blocks. More would only arrive too late.</summary>
        const int k_Blocks = 16;

        sealed class Block
        {
            public long MixedUs;
            public int Rate;
            public int Size;
            public byte[] Samples = Array.Empty<byte>();
        }

        readonly Connection m_Connection;
        readonly ClockSync m_Clock;
        readonly AutoResetEvent m_Wake = new AutoResetEvent(false);
        readonly Block[] m_Blocks = new Block[k_Blocks];
        // Blocks written by the audio thread and read by the sender since the start.
        int m_Written, m_Read;
        volatile bool m_Stopped;
        volatile int m_Rate;
        volatile float m_Latency;
        volatile int m_Gaps;

        public SoundStream(Connection connection, ClockSync clock)
        {
            m_Connection = connection;
            m_Clock = clock;
            for (var i = 0; i < k_Blocks; i++)
                m_Blocks[i] = new Block();
            m_Rate = AudioSettings.outputSampleRate;
            EditorSoundTap.Played += Add;
            new Thread(Send) { IsBackground = true, Name = "Mobile Remote sound" }.Start();
        }

        public bool IsOpen => m_Connection.IsOpen;
        public bool Owns(Connection connection) => m_Connection == connection;

        /// <summary>Milliseconds from Unity's mixer to the phone's speaker, or 0 while unknown.</summary>
        public float Latency => m_Latency;

        /// <summary>How often the phone ran out of sound.</summary>
        public int Gaps => m_Gaps;

        /// <summary>Call on every update. <paramref name="mute"/> keeps the computer silent.</summary>
        public void Update(bool mute)
        {
            m_Rate = AudioSettings.outputSampleRate;
            EditorSoundTap.Mute = mute;
            EditorSoundTap.Follow();
        }

        void Add(float[] samples, int channels)
        {
            var written = m_Written;
            if (written - Volatile.Read(ref m_Read) == k_Blocks)
                return;
            var block = m_Blocks[written % k_Blocks];
            block.MixedUs = EditorClock.NowUs();
            block.Rate = m_Rate;
            block.Size = SoundFormat.ToStereo(samples, channels, ref block.Samples);
            Volatile.Write(ref m_Written, written + 1);
            m_Wake.Set();
        }

        void Send()
        {
            var head = new WireWriter();
            while (!m_Stopped)
            {
                if (m_Read == Volatile.Read(ref m_Written))
                {
                    m_Wake.WaitOne(100);
                    continue;
                }
                var block = m_Blocks[m_Read % k_Blocks];
                if (!m_Connection.Send(head.Sound(block.MixedUs, block.Rate, block.Size), new ArraySegment<byte>(block.Samples, 0, block.Size)))
                    return;
                Volatile.Write(ref m_Read, m_Read + 1);
            }
        }

        /// <summary>Runs on the connection's thread.</summary>
        public void Receive(MessageType type, WireReader payload)
        {
            if (type != MessageType.SoundPlayed)
                return;
            var played = SoundPlayed.Read(payload);
            if (m_Clock.IsReady)
            {
                // Unity mixes at slightly irregular times, so single values are off by up to half a block.
                var latency = (m_Clock.PhoneToLocal(played.HeardUs) - played.MixedUs) / 1000f;
                m_Latency = m_Latency == 0 ? latency : Mathf.Lerp(m_Latency, latency, 0.1f);
            }
            m_Gaps = (int)played.Gaps;
        }

        /// <summary>Main thread only. The computer plays the sound again afterwards.</summary>
        public void Dispose()
        {
            m_Stopped = true;
            EditorSoundTap.Played -= Add;
            EditorSoundTap.Mute = false;
            EditorSoundTap.Remove();
            m_Connection.Dispose();
            m_Wake.Set();
        }
    }

    static class SoundFormat
    {
        /// <summary>Converts to 16 bit stereo, little endian, and returns the number of bytes. Allocates only when the blocks grow.</summary>
        public static int ToStereo(float[] samples, int channels, ref byte[] result)
        {
            var frames = samples.Length / channels;
            // Unity's order: front, center (from 5 channels), subwoofer (from 6), back, side. Phones leave the subwoofer out.
            var center = channels >= 5 ? 2 : -1;
            var back = channels >= 6 ? 4 : channels == 5 ? 3 : 2;
            if (result.Length < frames * 4)
                result = new byte[frames * 4];
            for (var i = 0; i < frames; i++)
            {
                var at = i * channels;
                float left = samples[at], right = channels > 1 ? samples[at + 1] : left;
                if (center >= 0)
                {
                    left += 0.707f * samples[at + center];
                    right += 0.707f * samples[at + center];
                }
                for (var c = back; c + 1 < channels; c += 2)
                {
                    left += 0.707f * samples[at + c];
                    right += 0.707f * samples[at + c + 1];
                }
                Write(result, i * 4, left);
                Write(result, i * 4 + 2, right);
            }
            return frames * 4;
        }

        static void Write(byte[] result, int at, float sample)
        {
            var value = (int)(Math.Clamp(sample, -1f, 1f) * 32767f);
            result[at] = (byte)value;
            result[at + 1] = (byte)(value >> 8);
        }
    }
}
