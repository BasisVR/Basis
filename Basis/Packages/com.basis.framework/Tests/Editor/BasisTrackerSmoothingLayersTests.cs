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
        private const string Auto = BasisSmoothingProfiles.PresetAuto, Off = BasisSmoothingProfiles.PresetOff, Light = BasisSmoothingProfiles.PresetLight, Heavy = BasisSmoothingProfiles.PresetHeavy, Optical = BasisSmoothingProfiles.PresetOptical, Inertial = BasisSmoothingProfiles.PresetInertial, Standard = BasisSmoothingProfiles.PresetStandard, Custom = BasisSmoothingProfiles.PresetCustom;
        private static Dictionary<string, string> TakeOver(params string[] pairs)
        {
            Dictionary<string, string> saved = new Dictionary<string, string>();
            for (int Index = 0; Index < pairs.Length; Index += 2)
            {
                saved[pairs[Index]] = pairs[Index + 1];
            }
            BasisSmoothingTakeover.Apply(saved.TryGetValue, (key, value) => saved[key] = value);
            return saved;
        }
        [Test]
        public void AChoiceForTwoSidesGoesToBothOnce()
        {
            Dictionary<string, string> saved = TakeOver("fbiksmoothpresetfeet_v2", Heavy);
            foreach (string part in new[] { "leftfoot", "rightfoot", "lefttoes", "righttoes" })
            {
                Assert.That(saved["bodysmoothpreset" + part], Is.EqualTo(Heavy), part);
                Assert.That(saved["bodysmoothamount" + part], Is.EqualTo("2.5"), part);
            }
            Assert.That(saved.ContainsKey("bodysmoothpresethips"), Is.False);
            Assert.That(saved["fbiksmoothpresetfeet_v2"], Is.EqualTo(Heavy));
            saved["bodysmoothpresetleftfoot"] = Light;
            BasisSmoothingTakeover.Apply(saved.TryGetValue, (key, value) => saved[key] = value);
            Assert.That(saved["bodysmoothpresetleftfoot"], Is.EqualTo(Light), "only once");
            Assert.That(saved["bodysmoothpresetrightfoot"], Is.EqualTo(Heavy));
        }
        [Test]
        public void WhoNeverTouchedItStaysAutomatic()
        {
            Assert.That(TakeOver(), Is.Empty);
            string[] untouched = { "bodysmoothingprofile", Auto, "fbiksmoothingstrength", "2.5", "trackersmoothingamount", "2.5", "trackersmoothingpreset", Off, "fbiksmoothpresetfeet_v2", Auto, "fbiksmoothpresetshoulders", Auto, "fbiksmoothpresethands_v2", Auto, "fbikmincutoff", "5.5" };
            Assert.That(TakeOver(untouched).Count, Is.EqualTo(untouched.Length / 2));
        }
        [Test]
        public void ValuesForEverythingGoToEveryPart()
        {
            Dictionary<string, string> saved = TakeOver("fbiksmoothingstrength", "6", "bodysmoothingprofile", Custom, "fbikmincutoff", "3", "fbikbeta", "1.5", "fbiksmoothpresethips_v2", Custom, "fbiksmoothstrengthhips", "4", "fbiksmoothmincutoffhips", "2", "fbiksmoothpresetchest_v2", Off, "fbikarmswivelsmoothtime", "0.2");
            Assert.That(saved["bodysmoothpresetleftlowerleg"], Is.EqualTo(Custom));
            Assert.That(saved["bodysmoothamountleftlowerleg"], Is.EqualTo("6"));
            Assert.That(saved["bodysmoothmincutoffleftlowerleg"], Is.EqualTo("3"));
            Assert.That(saved["bodysmoothbetaleftlowerleg"], Is.EqualTo("1.5"));
            Assert.That(saved["bodysmoothpresethips"], Is.EqualTo(Custom));
            Assert.That(saved["bodysmoothamounthips"], Is.EqualTo("4"));
            Assert.That(saved["bodysmoothmincutoffhips"], Is.EqualTo("2"));
            Assert.That(saved["bodysmoothpresetchest"], Is.EqualTo(Off));
            Assert.That(saved["fbikarmswivelsmoothtimeleft"], Is.EqualTo("0.2"));
            Assert.That(saved["fbikarmswivelsmoothtimeright"], Is.EqualTo("0.2"));
            saved = TakeOver("fbiksmoothingstrength", "6");
            Assert.That(saved["bodysmoothpresetrightfoot"], Is.EqualTo(Auto), "still goes by the kind of device");
            Assert.That(saved["bodysmoothamountrightfoot"], Is.EqualTo("6"));
            Assert.That(TakeOver("fbiksmoothpresethands_v2", Heavy)["bodysmoothpresetleftshoulder"], Is.EqualTo(Heavy), "the shoulders went with the hands");
        }
        private static BasisDeviceSmoothing Device(bool hand, BasisTrackingHardware hardware, string own, params string[] pairs)
        {
            Dictionary<string, string> saved = new Dictionary<string, string>();
            for (int Index = 0; Index < pairs.Length; Index += 2)
            {
                saved[pairs[Index]] = pairs[Index + 1];
            }
            return BasisSmoothingTakeover.ForDevice(saved.TryGetValue, hardware, hand, own);
        }
        [Test]
        public void ValuesForEverythingGoToEveryDevice()
        {
            const BasisTrackingHardware Lighthouse = BasisTrackingHardware.Lighthouse;
            Assert.That(Device(true, Lighthouse, null), Is.Null);
            Assert.That(Device(false, Lighthouse, null, "trackersmoothingamount", "6"), Is.Null, "the models were off");
            Assert.That(Device(false, Lighthouse, Light), Is.Null, "has its own already");
            Assert.That(Device(true, Lighthouse, null, "fbiksmoothpresethands_v2", Heavy).Preset, Is.EqualTo(Heavy));
            Assert.That(Device(true, Lighthouse, Light, "fbiksmoothpresethands_v2", Heavy, "trackersmoothingamount", "6").Preset, Is.EqualTo(Light));
            Assert.That(Device(true, Lighthouse, Light, "trackersmoothingamount", "6").Values.Amount, Is.EqualTo(6f));
            Assert.That(Device(false, BasisTrackingHardware.Inertial, null, "trackersmoothingpreset", Auto).Preset, Is.EqualTo(Inertial));
            BasisDeviceSmoothing shared = Device(true, Lighthouse, null, "fbiksmoothpresethands_v2", Standard, "fbikmincutoff", "4", "trackersmoothingamount", "3");
            Assert.That(shared.Preset, Is.EqualTo(Custom));
            Assert.That(shared.Values.MinCutoff, Is.EqualTo(4f));
            Assert.That(shared.Values.Amount, Is.EqualTo(3f));
            Assert.That(Device(true, Lighthouse, null, "fbiksmoothpresethands_v2", Heavy, "smoothingtakenover", "true"), Is.Null, "nothing comes back after a reset");
        }
        [TestCase(BasisTrackingHardware.Lighthouse, Light)]
        [TestCase(BasisTrackingHardware.InsideOut, Light)]
        [TestCase(BasisTrackingHardware.Optical, Optical)]
        [TestCase(BasisTrackingHardware.Estimated, Heavy)]
        [TestCase(BasisTrackingHardware.Inertial, Inertial)]
        [TestCase(BasisTrackingHardware.Simulated, Off)]
        [TestCase(BasisTrackingHardware.Unknown, Standard)]
        public void AutomaticGoesByTheKindOfDevice(BasisTrackingHardware hardware, string expected)
        {
            Assert.That(BasisSmoothingProfiles.Resolve(Auto, hardware), Is.EqualTo(expected));
            Assert.That(BasisSmoothingProfiles.Resolve(Custom, hardware), Is.EqualTo(Custom));
        }
        [TestCase("human://WAIST", "{htc}vr_tracker_vive_3_0", BasisTrackingHardware.Inertial)]
        [TestCase("LHR-00000000", "{standable}/rendermodels/hip", BasisTrackingHardware.Estimated)]
        [TestCase("LHR-00000000", "{htc}vr_tracker_vive_3_0", BasisTrackingHardware.Lighthouse)]
        [TestCase("HANDL", "arrow", BasisTrackingHardware.Optical)]
        [TestCase("VRLINKQ_Hand_Right", null, BasisTrackingHardware.Optical)]
        public void TheNameSaysWhatKindOfDeviceItIs(string serial, string model, BasisTrackingHardware expected)
        {
            Assert.That(BasisTrackingHardwareClassifier.Refine(BasisTrackingHardware.Lighthouse, model, serial, false), Is.EqualTo(expected));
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
