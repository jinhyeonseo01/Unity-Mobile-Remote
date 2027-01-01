using System;
using UnityEngine;

namespace Clerin.UnityRemote
{
    /// <summary>What the app has to know about the game to look and behave like it.</summary>
    readonly struct GameState : IEquatable<GameState>
    {
        public readonly RemotePlayState Play;
        public readonly RemoteOrientations Orientations;
        public readonly RemoteStateFlags Flags;
        public readonly string Project;
        /// <summary>Why there is no video, or null.</summary>
        public readonly string Error;

        public GameState(RemotePlayState play, RemoteOrientations orientations, RemoteStateFlags flags, string project, string error)
        {
            Play = play;
            Orientations = orientations;
            Flags = flags;
            Project = project;
            Error = error;
        }

        public bool Equals(GameState other) =>
            (Play, Orientations, Flags, Project, Error) == (other.Play, other.Orientations, other.Flags, other.Project, other.Error);
        public override bool Equals(object other) => other is GameState state && Equals(state);
        public override int GetHashCode() => HashCode.Combine(Play, Orientations, Flags, Project, Error);
    }

    /// <summary>How the video is compressed. The app only knows H.264 so far.</summary>
    enum VideoCodec : byte { H264 = 0 }

    /// <summary>A text field of the game as the phone's keyboard needs it.</summary>
    struct KeyboardField
    {
        public uint Id;
        /// <summary>The last edit of the phone that <see cref="Text"/> contains.</summary>
        public uint Revision;
        public TouchScreenKeyboardType Type;
        public bool Multiline, Secure;
        /// <summary>Most characters allowed, or 0.</summary>
        public int Limit;
        public string Text, Placeholder;
    }

    /// <summary>The answer to a greeting. Read only by another editor; the app has its own.</summary>
    struct HelloAckMessage
    {
        public string Project;

        public static HelloAckMessage Read(WireReader r)
        {
            if (r.U32() != Wire.Magic)
                throw new ProtocolException("Not Mobile Remote");
            r.U16();
            r.U16();
            r.U8();
            r.Str();
            return new HelloAckMessage { Project = r.Str() };
        }
    }

    /// <summary>
    /// The layout of every message the editor sends. The result points into the writer, so send it before writing
    /// the next one. Docs/Protocol.md describes the fields; the app reads them in RemoteClient.kt.
    /// </summary>
    static class EditorMessages
    {
        public static ArraySegment<byte> HelloAck(this WireWriter w, HelloResult result, string editorVersion, string project) =>
            w.Begin(MessageType.HelloAck).U32(Wire.Magic).U16(Wire.Protocol).U16(Wire.MinProtocol).U8((byte)result)
                .Str(editorVersion).Str(project).End();

        /// <summary>To another editor; the app writes its own.</summary>
        public static ArraySegment<byte> Hello(this WireWriter w, SocketRole role) =>
            w.Begin(MessageType.Hello).U32(Wire.Magic).U16(Wire.Protocol).U16(Wire.MinProtocol).U8((byte)role).U64(0).Str("").End();

        public static ArraySegment<byte> Ping(this WireWriter w, long nowUs, uint stalledMs) =>
            w.Begin(MessageType.Ping).I64(nowUs).U32(stalledMs).End();

        public static ArraySegment<byte> State(this WireWriter w, in GameState state) =>
            w.Begin(MessageType.State).U8((byte)state.Play).U8((byte)state.Orientations).U8((byte)state.Flags)
                .Str(state.Project).Str(state.Error).End();

        public static ArraySegment<byte> SensorRequest(this WireWriter w, SensorRequest request)
        {
            w.Begin(MessageType.SensorRequest).U32(request.Sensors).F32(request.LocationAccuracy).F32(request.LocationDistance);
            for (var i = 0; i < Clerin.UnityRemote.SensorRequest.SensorCount; i++)
                if ((request.Sensors & 1u << i) != 0)
                    w.F32(request.Frequencies[i]);
            return w.End();
        }

        public static ArraySegment<byte> ShowKeyboard(this WireWriter w, in KeyboardField field) =>
            w.Begin(MessageType.Keyboard).U8(1).U32(field.Id).U32(field.Revision).U8((byte)field.Type)
                .U8((byte)((field.Multiline ? 1 : 0) | (field.Secure ? 2 : 0)))
                .I32(field.Limit).Str(field.Text, Wire.MaxText).Str(field.Placeholder).End();

        public static ArraySegment<byte> HideKeyboard(this WireWriter w, uint id) =>
            w.Begin(MessageType.Keyboard).U8(0).U32(id).End();

        public static ArraySegment<byte> VideoConfig(this WireWriter w, Vector2Int size, VideoCodec codec = VideoCodec.H264) =>
            w.Begin(MessageType.VideoConfig).I32(size.x).I32(size.y).U8((byte)codec).End();

        /// <summary>The start of the message; <paramref name="size"/> bytes of H.264 follow it.</summary>
        public static ArraySegment<byte> VideoFrame(this WireWriter w, ulong frameId, long capturedUs, bool keyFrame, int size) =>
            w.Begin(MessageType.VideoFrame).U64(frameId).I64(capturedUs).U8((byte)(keyFrame ? 1 : 0)).End(size);

        /// <summary>The start of the message; <paramref name="size"/> bytes of 16 bit stereo samples follow it.</summary>
        public static ArraySegment<byte> Sound(this WireWriter w, long mixedUs, int sampleRate, int size) =>
            w.Begin(MessageType.Sound).I64(mixedUs).I32(sampleRate).End(size);
    }
}
