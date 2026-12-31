using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemoteControl.Tests.EditMode
{
    public sealed class ProtocolParityGuardTests
    {
        [Test]
        public void ControlMessage_FieldSet_StaysAlignedAcrossUnityAndroidIos()
        {
            var unityFields = typeof(ControlMessage)
                .GetFields(BindingFlags.Instance | BindingFlags.Public)
                .Select(field => field.Name)
                .OrderBy(name => name)
                .ToArray();
            var androidFields = ParseKotlinControlMessageFields().OrderBy(name => name).ToArray();
            var iosFields = ParseSwiftControlMessageFields().OrderBy(name => name).ToArray();

            Assert.That(androidFields, Is.EqualTo(unityFields), "Android ControlMessage drifted from Unity contract.");
            Assert.That(iosFields, Is.EqualTo(unityFields), "iOS ControlMessage drifted from Unity contract.");
        }

        [Test]
        public void InputBinaryProtocol_HeaderAndMessageTypes_StayAlignedAcrossUnityAndroidIos()
        {
            var unityContract = new Dictionary<string, int>
            {
                ["version"] = InputBinaryProtocol.CurrentVersion,
                ["headerSize"] = InputBinaryProtocol.HeaderSize,
                ["touch"] = (int)RemoteInputMessageType.TouchBatch,
                ["sensor"] = (int)RemoteInputMessageType.SensorFrame,
                ["key"] = (int)RemoteInputMessageType.KeyEvent,
                ["pointer"] = (int)RemoteInputMessageType.PointerEvent,
                ["gamepad"] = (int)RemoteInputMessageType.GamepadState,
            };

            var androidContract = ParseAndroidInputBinaryContract();
            var iosContract = ParseIosInputBinaryContract();

            CollectionAssert.AreEquivalent(unityContract.ToArray(), androidContract.ToArray(), "Android input binary contract drifted from Unity.");
            CollectionAssert.AreEquivalent(unityContract.ToArray(), iosContract.ToArray(), "iOS input binary contract drifted from Unity.");
        }

        [Test]
        public void TouchPointPayload_FieldSet_StaysAlignedAcrossUnityAndroidIos()
        {
            var unityFields = typeof(RemoteTouchPoint)
                .GetFields(BindingFlags.Instance | BindingFlags.Public)
                .Select(field => ToCamelCase(field.Name))
                .OrderBy(name => name)
                .ToArray();
            var androidFields = ParseKotlinTouchPointPayloadFields().OrderBy(name => name).ToArray();
            var iosFields = ParseSwiftTouchPointPayloadFields().OrderBy(name => name).ToArray();

            Assert.That(androidFields, Is.EqualTo(unityFields), "Android TouchPointPayload drifted from Unity contract.");
            Assert.That(iosFields, Is.EqualTo(unityFields), "iOS TouchPointPayload drifted from Unity contract.");
        }

        private static IEnumerable<string> ParseKotlinControlMessageFields()
        {
            var source = ReadRepoText("Packages/com.clerin.unity.remotecontrol/CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/ControlMessage.kt");
            var endIndex = source.IndexOf("data class HostDiscoveryResponse", System.StringComparison.Ordinal);
            if (endIndex > 0)
            {
                source = source.Substring(0, endIndex);
            }

            return Regex.Matches(source, @"val\s+([A-Za-z0-9_]+)\s*:")
                .Cast<Match>()
                .Select(match => match.Groups[1].Value);
        }

        private static IEnumerable<string> ParseSwiftControlMessageFields()
        {
            var source = ReadRepoText("Packages/com.clerin.unity.remotecontrol/CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Protocol/ControlMessage.swift");
            return Regex.Matches(source, @"public\s+var\s+([A-Za-z0-9_]+)\s*:")
                .Cast<Match>()
                .Select(match => match.Groups[1].Value);
        }

        private static IEnumerable<string> ParseKotlinTouchPointPayloadFields()
        {
            var source = ReadRepoText("Packages/com.clerin.unity.remotecontrol/CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/InputBinaryEncoder.kt");
            var match = Regex.Match(source, @"data class TouchPointPayload\((.*?)\)\s*data class", RegexOptions.Singleline);
            Assert.That(match.Success, Is.True, "Missing Kotlin TouchPointPayload.");
            return Regex.Matches(match.Groups[1].Value, @"val\s+([A-Za-z0-9_]+)\s*:")
                .Cast<Match>()
                .Select(fieldMatch => fieldMatch.Groups[1].Value);
        }

        private static IEnumerable<string> ParseSwiftTouchPointPayloadFields()
        {
            var source = ReadRepoText("Packages/com.clerin.unity.remotecontrol/CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Input/InputFrames.swift");
            var match = Regex.Match(source, @"public struct TouchPointPayload\s*\{(.*?)\}", RegexOptions.Singleline);
            Assert.That(match.Success, Is.True, "Missing Swift TouchPointPayload.");
            return Regex.Matches(match.Groups[1].Value, @"public\s+var\s+([A-Za-z0-9_]+)\s*:")
                .Cast<Match>()
                .Select(fieldMatch => fieldMatch.Groups[1].Value);
        }

        private static Dictionary<string, int> ParseAndroidInputBinaryContract()
        {
            var source = ReadRepoText("Packages/com.clerin.unity.remotecontrol/CompanionApps~/Android/UnityRemoteCompanion/app/src/main/java/com/clerin/unity/remote/companion/protocol/InputBinaryEncoder.kt");
            return new Dictionary<string, int>
            {
                ["version"] = ParseIntConstant(source, "CURRENT_VERSION"),
                ["headerSize"] = ParseIntConstant(source, "HEADER_SIZE"),
                ["touch"] = ParseIntConstant(source, "MSG_TOUCH"),
                ["sensor"] = ParseIntConstant(source, "MSG_SENSOR"),
                ["key"] = ParseIntConstant(source, "MSG_KEY"),
                ["pointer"] = ParseIntConstant(source, "MSG_POINTER"),
                ["gamepad"] = ParseIntConstant(source, "MSG_GAMEPAD"),
            };
        }

        private static Dictionary<string, int> ParseIosInputBinaryContract()
        {
            var source = ReadRepoText("Packages/com.clerin.unity.remotecontrol/CompanionApps~/iOS/UnityRemoteCompanionIOS/Sources/Input/InputBinaryProtocolConstants.swift");
            return new Dictionary<string, int>
            {
                ["version"] = ParseIntConstant(source, "currentVersion"),
                ["headerSize"] = ParseIntConstant(source, "headerSize"),
                ["touch"] = ParseIntConstant(source, "touchMessageType"),
                ["sensor"] = ParseIntConstant(source, "sensorMessageType"),
                ["key"] = ParseIntConstant(source, "keyMessageType"),
                ["pointer"] = ParseIntConstant(source, "pointerMessageType"),
                ["gamepad"] = ParseIntConstant(source, "gamepadMessageType"),
            };
        }

        private static int ParseIntConstant(string source, string constantName)
        {
            var escapedName = Regex.Escape(constantName);
            var match = Regex.Match(source, $@"{escapedName}\s*[:=][^0-9-]*([0-9]+)");
            Assert.That(match.Success, Is.True, $"Missing constant '{constantName}'.");
            return int.Parse(match.Groups[1].Value);
        }

        private static string ReadRepoText(string relativePath)
        {
            var fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", relativePath.Replace('/', Path.DirectorySeparatorChar)));
            Assert.That(File.Exists(fullPath), Is.True, $"Missing file: {fullPath}");
            return File.ReadAllText(fullPath);
        }

        private static string ToCamelCase(string value)
        {
            if (string.IsNullOrEmpty(value) || !char.IsUpper(value[0]))
            {
                return value;
            }

            return char.ToLowerInvariant(value[0]) + value.Substring(1);
        }
    }
}
