using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemote.Tests
{
    sealed class ProtocolTests
    {
        static byte[] Hex(string text)
        {
            text = text.Replace(" ", "");
            var data = new byte[text.Length / 2];
            for (var i = 0; i < data.Length; i++)
                data[i] = Convert.ToByte(text.Substring(i * 2, 2), 16);
            return data;
        }

        static string Hex(ArraySegment<byte> data) => BitConverter.ToString(data.Array, data.Offset, data.Count).Replace("-", "").ToLowerInvariant();

        // The same byte strings are checked by the app's ProtocolTest.kt.
        const string k_Hello = "434d5254 0100 0100 01 efcdab8967452301 0500 302e322e30";
        const string k_Touch = "0807060504030201 01 03 02 0000803e 0000403f 0000003f 0ad7233c";

        [Test]
        public void HelloBytesMatchTheApp()
        {
            var hello = HelloMessage.Read(new WireReader(Hex(k_Hello)));
            Assert.AreEqual(1, hello.Protocol);
            Assert.AreEqual(SocketRole.Video, hello.Role);
            Assert.AreEqual(0x0123456789abcdefUL, hello.ClientId);
            Assert.AreEqual("0.2.0", hello.AppVersion);
        }

        [Test]
        public void TouchBytesMatchTheApp()
        {
            var touches = new List<RemoteTouch>();
            TouchQueue.Read(new WireReader(Hex(k_Touch)), touches);
            Assert.AreEqual(1, touches.Count);
            Assert.AreEqual(0x0102030405060708, touches[0].PhoneTimeUs);
            Assert.AreEqual(3, touches[0].PointerId);
            Assert.AreEqual(RemoteTouchPhase.Moved, touches[0].Phase);
            Assert.AreEqual(new Vector2(0.25f, 0.75f), touches[0].Position);
            Assert.AreEqual(0.5f, touches[0].Pressure);
            Assert.AreEqual(0.01f, touches[0].Radius);
        }

        [Test]
        public void TextBytesMatchTheApp()
        {
            var text = TextInput.Read(new WireReader(Hex("070000000300000001020000000400ed959c61")));
            Assert.AreEqual((7u, 3u, TextInputStatus.Done, 2, "한a"), (text.Field, text.Revision, text.Status, text.Caret, text.Text));
        }

        [Test]
        public void EnvironmentBytesMatchTheApp()
        {
            var environment = PhoneEnvironment.Read(new WireReader(Hex("05006b6f2d4b5202010000f042")));
            Assert.AreEqual(SystemLanguage.Korean, environment.Language);
            Assert.AreEqual(NetworkReachability.ReachableViaLocalAreaNetwork, environment.Network);
            Assert.IsTrue(environment.PowerSave);
            Assert.AreEqual(120f, environment.RefreshRate);
        }

        [TestCase("en-US", ExpectedResult = SystemLanguage.English)]
        [TestCase("zh-Hant-TW", ExpectedResult = SystemLanguage.ChineseTraditional)]
        [TestCase("zh-HK", ExpectedResult = SystemLanguage.ChineseTraditional)]
        [TestCase("zh-CN", ExpectedResult = SystemLanguage.ChineseSimplified)]
        [TestCase("nb-NO", ExpectedResult = SystemLanguage.Norwegian)]
        [TestCase("fil-PH", ExpectedResult = SystemLanguage.Unknown)]
        [TestCase("", ExpectedResult = SystemLanguage.Unknown)]
        public SystemLanguage LocalesBecomeUnityLanguages(string locale) => new PhoneEnvironment { Locale = locale }.Language;

        [Test]
        public void StateAndKeyboardBytesMatchTheApp()
        {
            var state = new WireWriter().Begin(MessageType.State).U8((byte)RemotePlayState.Playing)
                .U8((byte)(RemoteOrientations.Portrait | RemoteOrientations.LandscapeLeft)).U8((byte)RemoteStateFlags.ViewHidden)
                .Str("Demo").Str(null).End();
            Assert.AreEqual("010502040044656d6f0000", Hex(state.Slice(Wire.HeaderSize)));
            var keyboard = new WireWriter().Begin(MessageType.Keyboard).U8(1).U32(7).U32(3).U8((byte)TouchScreenKeyboardType.NumberPad).U8(1)
                .I32(20).Str("한a", Wire.MaxText).Str("Name").End();
            Assert.AreEqual("0107000000030000000401140000000400ed959c6104004e616d65", Hex(keyboard.Slice(Wire.HeaderSize)));
        }

        [Test]
        public void LongTextIsCutBetweenCharacters()
        {
            var message = new WireWriter().Begin(MessageType.Text).Str("한한", 5).End();
            Assert.AreEqual("한", new WireReader(message.Slice(Wire.HeaderSize)).Str());
        }

        [Test]
        public void HeaderCarriesTypeAndLengthIncludingTrailingBytes()
        {
            var message = new WireWriter(4).Begin(MessageType.VideoFrame).U64(1).I64(2).U8(1).End(1000);
            Assert.AreEqual("3300 f9030000 0100000000000000 0200000000000000 01".Replace(" ", ""), Hex(message));
        }

        [Test]
        public void TruncatedAndForeignMessagesAreRejected()
        {
            Assert.Throws<ProtocolException>(() => HelloMessage.Read(new WireReader(Hex(k_Hello).AsSpan(0, 12))));
            Assert.Throws<ProtocolException>(() => HelloMessage.Read(new WireReader(System.Text.Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x"))));
            Assert.Throws<ProtocolException>(() => TouchQueue.Read(new WireReader(Hex(k_Touch).AsSpan(0, 20)), new List<RemoteTouch>()));
        }

        [TestCase(1, 1, 1, 1, ExpectedResult = HelloResult.Ok)]
        [TestCase(1, 1, 2, 1, ExpectedResult = HelloResult.Ok, Description = "previous app, new editor")]
        [TestCase(1, 1, 3, 2, ExpectedResult = HelloResult.AppOutdated)]
        [TestCase(3, 2, 1, 1, ExpectedResult = HelloResult.EditorOutdated)]
        public HelloResult NeighbouringVersionsWorkTogether(int app, int appMin, int editor, int editorMin) =>
            new HelloMessage { Protocol = (ushort)app, MinProtocol = (ushort)appMin }.Check((ushort)editor, (ushort)editorMin);

        [Test]
        public void AdbDeviceListIsParsed()
        {
            var devices = AdbClient.ParseDevices(
                "ABC123                 device product:x model:SM_S948N device:y transport_id:1\nDEF456                 unauthorized transport_id:2\n");
            Assert.AreEqual(2, devices.Count);
            Assert.AreEqual("SM S948N", devices[0].Model);
            Assert.AreEqual(AdbDeviceState.Ready, devices[0].State);
            Assert.AreEqual(AdbDeviceState.Unauthorized, devices[1].State);
        }
    }
}
