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

        static string Payload(ArraySegment<byte> message) => Hex(message.Slice(Wire.HeaderSize));

        // The same byte strings are checked by the app's ProtocolTest.kt.
        const string k_Hello = "434d5254 0100 0100 01 efcdab8967452301 0500 302e322e30";
        const string k_Touch = "0807060504030201 01 03 02 0000803e 0000403f 0000003f 0ad7233c";
        const string k_Sensor = "04 0807060504030201 0000803e 0000403f 0000003f 0000803f";
        const string k_DeviceInfo = "300c0000 a0050000 0000fa43 0000f042 01 8b000000 01000000 02000000 03000000 01 00000000 a8020000 8b000000 f8020000 0500 4d616b6572 0500 50686f6e65 1600 416e64726f6964204f53203137202f204150492d3337 002c0000 0000 0300 646563 01 00007043 ff1d0000 " +
            "08000000 84120000 1200 41524d3634204650204153494d4420414553 0400 536f4331 0400 43686970 96000000 01 03 00002f44 00002042 00003944 00002042 00003444 0000a042";
        const string k_Compass = "0b 0807060504030201 0000b442 0000be42 00004040 00000000 0000803f 00000040 00004040";

        /// <summary>A phone as the app describes it.</summary>
        internal static DeviceInfo Device => DeviceInfo.Read(new WireReader(Hex(k_DeviceInfo)));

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
            RemoteTouch.Read(new WireReader(Hex(k_Touch)), touches);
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
            var state = new WireWriter().State(new GameState(RemotePlayState.Playing,
                RemoteOrientations.Portrait | RemoteOrientations.LandscapeLeft, RemoteStateFlags.ViewHidden | RemoteStateFlags.Sound, "Demo", null));
            Assert.AreEqual("010506040044656d6f0000", Payload(state));
            var wireless = new WireWriter().State(new GameState(RemotePlayState.Playing,
                RemoteOrientations.Portrait, RemoteStateFlags.Wireless | RemoteStateFlags.Sound, "Demo", null));
            Assert.AreEqual("010114040044656d6f0000", Payload(wireless));
            var field = new KeyboardField
            {
                Id = 7, Revision = 3, Type = TouchScreenKeyboardType.NumberPad, Multiline = true, Limit = 20, Text = "한a", Placeholder = "Name",
            };
            Assert.AreEqual("0107000000030000000401140000000400ed959c6104004e616d65", Payload(new WireWriter().ShowKeyboard(field)));
            Assert.AreEqual("0007000000", Payload(new WireWriter().HideKeyboard(7)));
        }

        [Test]
        public void OtherMessagesMatchTheApp()
        {
            Assert.AreEqual("434d525401000100010500302e322e30040044656d6f", Payload(new WireWriter().HelloAck(HelloResult.AppOutdated, "0.2.0", "Demo")));
            Assert.AreEqual("434d52540100010003" + "0000000000000000" + "0000", Payload(new WireWriter().Hello(SocketRole.Editor)));
            Assert.AreEqual("0807060504030201fa000000", Payload(new WireWriter().Ping(0x0102030405060708, 250)));
            Assert.AreEqual("380400002409000000", Payload(new WireWriter().VideoConfig(new Vector2Int(1080, 2340))));
            var sample = SensorSample.Read(new WireReader(Hex(k_Sensor)));
            Assert.AreEqual((RemoteSensor.Attitude, 0x0102030405060708, new Vector4(0.25f, 0.75f, 0.5f, 1)), (sample.Sensor, sample.PhoneTimeUs, sample.Value));
        }

        [Test]
        public void SensorRequestBytesMatchTheApp()
        {
            var request = new SensorRequest { LocationAccuracy = 5, LocationDistance = 2 };
            request.Add(RemoteSensor.Accelerometer, 60);
            request.Add(RemoteSensor.Accelerometer, 30);
            request.Add(RemoteSensor.Location, 100);
            Assert.AreEqual("01100000" + "0000a040" + "00000040" + "00007042" + "0000c842", Payload(new WireWriter().SensorRequest(request)));
        }

        [Test]
        public void CompassAndLocationBytesMatchTheApp()
        {
            var compass = SensorSample.Read(new WireReader(Hex(k_Compass)));
            Assert.AreEqual((RemoteSensor.Compass, new Vector4(90, 95, 3, 0), new Vector3(1, 2, 3)), (compass.Sensor, compass.Value, compass.Field));
            var location = PhoneLocation.Read(new WireReader(Hex("02 01 0807060504030201 00001642 0000fe42 00002041 00004040 0000a040")));
            Assert.AreEqual((PhoneLocation.Running, true, 0x0102030405060708), (location.Status, location.SwitchedOn, location.TimeMs));
            Assert.AreEqual((37.5f, 127f, 10f, 3f, 5f),
                (location.Latitude, location.Longitude, location.Altitude, location.HorizontalAccuracy, location.VerticalAccuracy));
        }

        [Test]
        public void SoundMessagesMatchTheApp()
        {
            var head = new WireWriter().Sound(0x0102030405060708, 48000, 4096);
            Assert.AreEqual("080706050403020180bb0000", Payload(head));
            Assert.AreEqual(12 + 4096, BitConverter.ToInt32(head.Array, head.Offset + 2));
            var played = SoundPlayed.Read(new WireReader(Hex("0807060504030201 1817161514131211 02000000")));
            Assert.AreEqual((0x0102030405060708, 0x1112131415161718, 2u), (played.MixedUs, played.HeardUs, played.Gaps));
        }

        [TestCase(1, new[] { 0.5f }, 0.5f, 0.5f)]
        [TestCase(2, new[] { 0.5f, -0.25f }, 0.5f, -0.25f)]
        [TestCase(2, new[] { 2f, -2f }, 1f, -1f)]
        [TestCase(4, new[] { 0.1f, 0.2f, 0.1f, 0.2f }, 0.1707f, 0.3414f)]
        [TestCase(5, new[] { 0.1f, 0.2f, 0.1f, 0f, 0.1f }, 0.1707f, 0.3414f)]
        [TestCase(6, new[] { 0.1f, 0.2f, 0.1f, 0.9f, 0f, 0.1f }, 0.1707f, 0.3414f)]
        [TestCase(8, new[] { 0.1f, 0.2f, 0f, 0.9f, 0.1f, 0f, 0f, 0.1f }, 0.1707f, 0.2707f)]
        public void SoundIsMixedToStereo(int channels, float[] samples, float left, float right)
        {
            var bytes = Array.Empty<byte>();
            Assert.AreEqual(4, SoundFormat.ToStereo(samples, channels, ref bytes));
            Assert.AreEqual(left * 32767, BitConverter.ToInt16(bytes, 0), 1);
            Assert.AreEqual(right * 32767, BitConverter.ToInt16(bytes, 2), 1);
        }

        [Test]
        public void DeviceInfoBytesMatchTheApp()
        {
            var info = DeviceInfo.Read(new WireReader(Hex(k_DeviceInfo)));
            Assert.AreEqual((3120, 1440, 500f, 120f, 1), (info.Width, info.Height, info.Dpi, info.RefreshRate, info.Rotation));
            Assert.AreEqual((139, 1, 2, 3), (info.InsetLeft, info.InsetTop, info.InsetRight, info.InsetBottom));
            Assert.AreEqual(new[] { new RectInt(0, 680, 139, 80) }, info.Cutouts);
            Assert.AreEqual(("Maker", "Phone", "Android OS 17 / API-37", 11264), (info.Manufacturer, info.Model, info.Os, info.MemoryMb));
            Assert.AreEqual(("dec", true, 240f), (info.Decoder, info.LowLatencyDecoder, info.DecoderFps));
            Assert.IsTrue(info.Has(RemoteSensor.Location) && !info.Has(RemoteSensor.HingeAngle));
            Assert.AreEqual((8, 4740, "ARM64 FP ASIMD AES"), (info.ProcessorCount, info.ProcessorMhz, info.ProcessorType));
            Assert.AreEqual(("SoC1", "Chip", 150), (info.ProcessorModel, info.ProcessorManufacturer, info.CornerRadius));
            Assert.AreEqual(new[] { new Vector2(700, 40), new Vector2(740, 40), new Vector2(720, 80) }, info.CutoutShapes[0]);
        }

        [Test]
        public void OlderAppsSayLessAboutThePhone()
        {
            var bytes = Hex(k_DeviceInfo);
            const int since096 = 4 + 4 + 2 + 18 + 2 + 4 + 2 + 4 + 4 + 2 + 6 * 4;
            var info = DeviceInfo.Read(new WireReader(bytes.AsSpan(0, bytes.Length - since096)));
            Assert.AreEqual((0x1DFFu, 0, -1), (info.Sensors, info.ProcessorCount, info.CornerRadius));
            info = DeviceInfo.Read(new WireReader(bytes.AsSpan(0, bytes.Length - since096 - 4)));
            Assert.AreEqual((0xFFu, 0, -1), (info.Sensors, info.ProcessorCount, info.CornerRadius));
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
            var message = new WireWriter(4).VideoFrame(1, 2, true, 1000);
            Assert.AreEqual("3300 f9030000 0100000000000000 0200000000000000 01".Replace(" ", ""), Hex(message));
        }

        [Test]
        public void TruncatedAndForeignMessagesAreRejected()
        {
            Assert.Throws<ProtocolException>(() => HelloMessage.Read(new WireReader(Hex(k_Hello).AsSpan(0, 12))));
            Assert.Throws<ProtocolException>(() => HelloMessage.Read(new WireReader(System.Text.Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x"))));
            Assert.Throws<ProtocolException>(() => RemoteTouch.Read(new WireReader(Hex(k_Touch).AsSpan(0, 20)), new List<RemoteTouch>()));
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
