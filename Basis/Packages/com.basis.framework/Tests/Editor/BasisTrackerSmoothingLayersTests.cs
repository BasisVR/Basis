using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
namespace Basis.Tests.Devices
{
    /// <summary>What a saved choice comes to, what is taken over from an older build, and what the menu's readout says.</summary>
    public class BasisTrackerSmoothingLayersTests
    {
        private const string Auto = BasisSmoothingProfiles.PresetAuto, Off = BasisSmoothingProfiles.PresetOff, Light = BasisSmoothingProfiles.PresetLight, Heavy = BasisSmoothingProfiles.PresetHeavy, Standard = BasisSmoothingProfiles.PresetStandard, Custom = BasisSmoothingProfiles.PresetCustom;
        private static Dictionary<string, string> TakeOver(Dictionary<string, string> saved)
        {
            BasisSmoothingTakeover.Apply(saved.TryGetValue, (key, value) => saved[key] = value);
            return saved;
        }
        [Test]
        public void OldValuesAreCopiedOnceAndStay()
        {
            Dictionary<string, string> saved = TakeOver(new Dictionary<string, string> { ["fbiksmoothingstrength"] = "40", ["fbiksmoothpresethands_v2"] = Heavy, ["fbiksmoothbetahands"] = "7.5" });
            Assert.That(saved["trackersmoothingamount"], Is.EqualTo("40"));
            Assert.That(saved["fbiksmoothpresetshoulders"], Is.EqualTo(Heavy));
            Assert.That(saved["fbiksmoothbetashoulders"], Is.EqualTo("7.5"));
            Assert.That(saved["fbiksmoothingstrength"], Is.EqualTo("40"));
            Assert.That(saved.ContainsKey("fbiksmoothstrengthshoulders"), Is.False, "what was never saved keeps its default");
            saved["fbiksmoothingstrength"] = "1";
            saved["fbiksmoothpresethands_v2"] = Off;
            TakeOver(saved);
            Assert.That(saved["trackersmoothingamount"], Is.EqualTo("40"));
            Assert.That(saved["fbiksmoothpresetshoulders"], Is.EqualTo(Heavy));
            Assert.That(TakeOver(new Dictionary<string, string>()), Is.Empty);
        }
        [TestCase(BasisSmoothingGroup.Feet, Auto, Auto, Light)]
        [TestCase(BasisSmoothingGroup.Feet, Auto, Heavy, Heavy)]
        [TestCase(BasisSmoothingGroup.Shoulders, Auto, Off, Off)]
        [TestCase(BasisSmoothingGroup.Feet, Auto, Custom, Standard)]
        [TestCase(BasisSmoothingGroup.Feet, Custom, Heavy, Custom)]
        [TestCase(BasisSmoothingGroup.Feet, Off, Heavy, Off)]
        [TestCase(BasisSmoothingGroup.Hands, Auto, Heavy, Light)]
        [TestCase(BasisSmoothingGroup.Head, Auto, Off, Light)]
        public void ABodyPartFollowsTheProfileUntilItHasAChoice(BasisSmoothingGroup part, string own, string profile, string expected)
        {
            Assert.That(BasisSmoothingProfiles.Resolve((int)part, own, profile, BasisTrackingHardware.Lighthouse), Is.EqualTo(expected));
        }
        [TestCase(45f)]
        [TestCase(90f)]
        [TestCase(144f)]
        public void TheReadoutMeasuresShakingAndDelay(float rate)
        {
            float frameTime = 1f / rate;
            Assert.That(BasisSmoothingProfiles.TryGetPreset(Light, out BasisSmoothingProfile light), Is.True);
            BasisTrackerSmoothing.TryGetTuning(in light, 2.5f, frameTime, out float4 position, out float4 rotation);
            BasisSmoothingMeter meter = new BasisSmoothingMeter();
            Assert.That(meter.TryGetShaking(out _), Is.False);
            Assert.That(meter.TryGetDelay(out _), Is.False);
            BasisDeviceFilterState state = default;
            System.Random random = new System.Random(3);
            float Noise() => ((float)random.NextDouble() + (float)random.NextDouble() + (float)random.NextDouble() - 1.5f) * 0.002f;
            Vector3 device = new Vector3(0f, 1f, 0f), still = Vector3.zero;
            int frame = 1, frames = (int)(rate * 2f);
            float squares = 0f, truth = 0f;
            for (int Index = 0; Index < frames; Index++, frame++)
            {
                Vector3 raw = device + new Vector3(Noise(), Noise(), Noise()), shown = raw;
                Quaternion turn = Quaternion.identity;
                BasisTrackerSmoothing.Filter(ref state, frame, frameTime, position, rotation, ref shown, ref turn);
                meter.Add(raw, shown, frameTime);
                if (Index >= frames / 2)
                {
                    squares += (shown - device).sqrMagnitude;
                }
            }
            still.x = Mathf.Sqrt(squares / (3f * (frames - frames / 2))) * 1000f;
            Assert.That(meter.TryGetShaking(out float shaking), Is.True);
            Assert.That(shaking, Is.EqualTo(still.x).Within(0.12f + 0.25f * still.x));
            Assert.That(meter.TryGetDelay(out _), Is.False, "nothing moved yet");
            for (int Index = 0; Index < frames; Index++, frame++)
            {
                device.x += 0.5f * frameTime;
                Vector3 raw = device + new Vector3(Noise(), Noise(), Noise()), shown = raw;
                Quaternion turn = Quaternion.identity;
                BasisTrackerSmoothing.Filter(ref state, frame, frameTime, position, rotation, ref shown, ref turn);
                meter.Add(raw, shown, frameTime);
                truth += (device.x - shown.x) / 0.5f * 1000f / frames;
            }
            Assert.That(meter.TryGetDelay(out float delay), Is.True);
            Assert.That(delay, Is.EqualTo(truth).Within(3f));
            meter.TryGetShaking(out float kept);
            Assert.That(kept, Is.EqualTo(shaking), "moving does not count as shaking");
        }
        [Test]
        public void AFingertipSitsStillerOnAWristMenuThatFollowsTheShownHand()
        {
            Assert.That(BasisSmoothingProfiles.TryGetPreset(Light, out BasisSmoothingProfile light), Is.True);
            BasisTrackerSmoothing.TryGetTuning(in light, 2.5f, 1f / 90f, out float4 position, out float4 rotation);
            BasisDeviceFilterState wristState = default, fingerState = default;
            System.Random random = new System.Random(9);
            float Noise() => ((float)random.NextDouble() + (float)random.NextDouble() + (float)random.NextDouble() - 1.5f) * 0.002f;
            float before = 0f, after = 0f;
            for (int frame = 1; frame <= 900; frame++)
            {
                // Both hands are carried along together while one points at the other.
                float carried = 0.15f * Mathf.Sin(frame / 90f * 3f);
                Vector3 wrist = new Vector3(carried + Noise(), 1f, 0f), finger = new Vector3(carried + Noise(), 1f, 0f), shownWrist = wrist, shownFinger = finger;
                Quaternion turn = Quaternion.identity;
                BasisTrackerSmoothing.Filter(ref wristState, frame, 1f / 90f, position, rotation, ref shownWrist, ref turn);
                BasisTrackerSmoothing.Filter(ref fingerState, frame, 1f / 90f, position, rotation, ref shownFinger, ref turn);
                before += (shownFinger.x - wrist.x) * (shownFinger.x - wrist.x);
                after += (shownFinger.x - shownWrist.x) * (shownFinger.x - shownWrist.x);
            }
            before = Mathf.Sqrt(before / 900f) * 1000f;
            after = Mathf.Sqrt(after / 900f) * 1000f;
            TestContext.WriteLine($"fingertip against the menu, mm: {before:0.00} before, {after:0.00} now");
            Assert.That(after, Is.LessThan(before));
        }
    }
}
