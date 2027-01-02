using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>Which phones are remembered, and that they come back as they were. Leaves the PC's own list alone.</summary>
    sealed class PhoneProfilesTests
    {
        static readonly IReadOnlyList<DeviceInfo> s_None = Array.Empty<DeviceInfo>();

        static DeviceInfo Phone(string model, string maker = "Maker", int height = 3120) => new DeviceInfo
        {
            Width = 1440, Height = height, Manufacturer = maker, Model = model, Os = "Android OS 17 / API-37", Cutouts = Array.Empty<RectInt>(),
        };

        [Test]
        public void EachModelIsKeptOnceAsItLastWas()
        {
            var phones = PhoneProfiles.With(PhoneProfiles.With(s_None, Phone("B")), Phone("A"));
            phones = PhoneProfiles.With(phones, Phone("B", height: 2340));
            Assert.AreEqual(new[] { ("A", 3120), ("B", 2340) }, phones.Select(p => (p.Model, p.Height)).ToArray());
        }

        [Test]
        public void TwoMakersMayUseTheSameModelName()
        {
            var phones = PhoneProfiles.With(PhoneProfiles.With(s_None, Phone("X", "One")), Phone("X", "Two"));
            Assert.AreEqual(new[] { "One X (Mobile Remote)", "Two X (Mobile Remote)" }, phones.Select(p => PhoneProfiles.NameOf(p, phones)).ToArray());
            Assert.AreEqual("X (Mobile Remote)", PhoneProfiles.NameOf(phones[0], phones.Take(1)));
        }

        [Test]
        public void TurningThePhoneIsNoReasonToSaveItAgain()
        {
            var turned = Phone("A");
            (turned.Width, turned.Height, turned.Rotation) = (turned.Height, turned.Width, 1);
            Assert.IsTrue(PhoneProfiles.IsSame(Phone("A"), turned));
            Assert.IsFalse(PhoneProfiles.IsSame(Phone("A"), Phone("A", height: 2340)));
            var updated = Phone("A");
            updated.Os = "Android OS 18 / API-38";
            Assert.IsFalse(PhoneProfiles.IsSame(Phone("A"), updated));
        }

        [Test]
        public void PhonesComeBackFromTheSettingsAsTheyWere()
        {
            var phone = ProtocolTests.Device;
            var read = PhoneProfiles.Read(PhoneProfiles.Write(new[] { phone, phone }));
            Assert.AreEqual(2, read.Count);
            Assert.IsTrue(PhoneProfiles.IsSame(phone, read[1]));
            Assert.AreEqual(phone.CutoutShapes, read[1].CutoutShapes);
            Assert.AreEqual(phone.Message, read[1].Message);
        }

        [Test]
        public void APhoneArrivesEachTimeItWasGone()
        {
            var arrival = new PhoneProfiles.Arrival("");
            Assert.IsFalse(arrival.Update(null, 0));
            Assert.IsTrue(arrival.Update("A", 1));
            Assert.IsFalse(arrival.Update("A", 500));
            // The editor itself may have stood still.
            Assert.IsFalse(arrival.Update(null, 600) || arrival.Update(null, 602) || arrival.Update("A", 602.5), "a short gap");
            Assert.IsFalse(arrival.Update(null, 700) || arrival.Update(null, 704));
            Assert.IsTrue(arrival.Update("A", 705));
            Assert.IsTrue(arrival.Update("B", 706), "another phone");
        }

        [Test]
        public void ComingBackAfterAScriptReloadIsNoArrival()
        {
            var arrival = new PhoneProfiles.Arrival("A");
            Assert.IsFalse(arrival.Update(null, 100) || arrival.Update(null, 110) || arrival.Update("A", 112));
            arrival = new PhoneProfiles.Arrival("A");
            Assert.IsFalse(arrival.Update(null, 100) || arrival.Update(null, 116));
            Assert.IsTrue(arrival.Update("A", 117));
        }

        [Test]
        public void WhatCannotBeReadIsLeftOut()
        {
            var good = PhoneProfiles.Write(new[] { ProtocolTests.Device });
            Assert.AreEqual(1, PhoneProfiles.Read($"?,{good},AAAA").Count);
            Assert.AreEqual(0, PhoneProfiles.Read("").Count);
        }
    }
}
