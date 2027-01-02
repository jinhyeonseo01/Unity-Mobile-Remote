using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>Whether Unity's description of a device still takes what the phone says.</summary>
    sealed class SimulatorViewTests
    {
        static DeviceInfo Phone() => new DeviceInfo
        {
            Width = 1440, Height = 3120, Dpi = 500, Manufacturer = "Maker", Model = "Phone", Os = "Android OS 17 / API-37", MemoryMb = 11264,
            Cutouts = Array.Empty<RectInt>(), Sensors = 1u << (int)RemoteSensor.Location,
            ProcessorCount = 8, ProcessorMhz = 4740, ProcessorType = "ARM64 FP ASIMD AES", ProcessorModel = "SoC1", ProcessorManufacturer = "Chip",
        };

        static void Check(DeviceInfo phone, string[] present, string[] absent)
        {
            var asset = SimulatorView.CreateAsset("Phone (Mobile Remote)", phone);
            try
            {
                var json = EditorJsonUtility.ToJson(asset);
                foreach (var text in present)
                    StringAssert.Contains(text, json);
                // The names in quotes are in the list of values that replace the PC's.
                foreach (var text in absent)
                    StringAssert.DoesNotContain(text, json);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void TheSimulatorTakesThePhonesDetails() => Check(Phone(), new[]
        {
            "\"deviceModel\":\"Maker Phone\"", "\"systemMemorySize\":11264", "\"supportsLocationService\":true", "\"supportsGyroscope\":false",
            "\"processorCount\":8", "\"processorFrequency\":4740", "\"processorType\":\"ARM64 FP ASIMD AES\"", "\"processorModel\":\"SoC1\"",
            "\"processorManufacturer\":\"Chip\"", ",\"processorManufacturer\"]",
        }, Array.Empty<string>());

        [Test]
        public void WhatAnOlderAppDoesNotSayStaysThePcs()
        {
            var phone = Phone();
            phone.ProcessorCount = 0;
            Check(phone, new[] { "\"supportsAudio\"]" }, new[] { "\"processorCount\"," });
        }

        [Test]
        public void ThePhoneMayNotNameItsProcessor()
        {
            var phone = Phone();
            phone.ProcessorModel = "";
            Check(phone, new[] { "\"processorModel\":\"" + SystemInfo.unsupportedIdentifier + "\"" }, Array.Empty<string>());
        }
    }
}
